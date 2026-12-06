using System.IO;
using System.Windows;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

internal enum DisplayPreferencesCommitOutcome
{
    Applied,
    Retry,
    Canceled,
}

/// <summary>
/// Owns the committed display preferences and the secondary settings surface. A draft is
/// applied only after a successful durable reset or save; a failure leaves both the
/// previous file and the applied UI unchanged. Initial load, settings sessions, and store
/// operations are admitted through the operation host so they cannot overlap, and no UI
/// is published after host shutdown starts.
/// </summary>
internal sealed class DisplayPreferencesCoordinator
{
    private readonly DisplayPreferencesOperationHost _operations;
    private readonly CancellationToken _lifetimeToken;
    private readonly TrayPopup _popup;
    private readonly TrayPopupViewModel _viewModel;
    private readonly Func<CancellationToken, Task<AccountOrderSnapshot>> _loadAccountSnapshot;
    private readonly Action<string> _showMessage;
    private readonly DisplayPreferencesSettingsAdmission _settingsAdmission = new();
    private readonly object _admissionGate = new();
    private DisplayPreferences _applied = DisplayPreferences.Default;
    private Task? _loadTask;
    private bool _accepting = true;

    internal DisplayPreferencesCoordinator(
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        Func<CancellationToken, Task<AccountOrderSnapshot>> loadAccountSnapshot,
        Action<string> showMessage,
        DisplayPreferencesOperationHost operations,
        CancellationToken lifetimeToken)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(loadAccountSnapshot);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(operations);

        _popup = popup;
        _viewModel = viewModel;
        _loadAccountSnapshot = loadAccountSnapshot;
        _showMessage = showMessage;
        _operations = operations;
        _lifetimeToken = lifetimeToken;
    }

    internal Task LoadAsync(CancellationToken cancellationToken)
    {
        lock (_admissionGate)
        {
            if (!_accepting)
            {
                throw new OperationCanceledException("Display preference operations have stopped.");
            }

            return _loadTask ??= LoadCoreAsync(cancellationToken);
        }
    }

    internal async Task OpenSettingsAsync(CancellationToken cancellationToken)
    {
        Task load;
        lock (_admissionGate)
        {
            if (!_accepting)
            {
                return;
            }

            load = _loadTask ??= LoadCoreAsync(cancellationToken);
        }

        try
        {
            await load.ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (!_settingsAdmission.TryBegin())
        {
            return;
        }

        try
        {
            await OpenSettingsCoreAsync(cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _settingsAdmission.End();
        }
    }

    internal void Stop()
    {
        lock (_admissionGate)
        {
            _accepting = false;
        }
    }

    private async Task LoadCoreAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _lifetimeToken);
        DisplayPreferencesLoadResult load;
        try
        {
            load = await _operations.LoadAsync(linked.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
            load = new DisplayPreferencesLoadResult(
                DisplayPreferences.Default,
                DisplayPreferencesLoadStatus.Invalid);
        }

        if (!IsAccepting())
        {
            return;
        }

        Apply(load.Preferences, useLegacyTooltipOrder: load.Preferences.HasDefaultMetricPresentation);
        _viewModel.ShowPreferencesNotice(load.RecoveryMessage);
    }

    private async Task OpenSettingsCoreAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _lifetimeToken);
        var token = linked.Token;
        var snapshot = await LoadSnapshotAsync(token).ConfigureAwait(true);
        if (snapshot is null || !IsAccepting())
        {
            return;
        }

        var draft = new DisplayPreferencesDraft(_applied, snapshot.Accounts);
        while (true)
        {
            if (!IsAccepting())
            {
                return;
            }

            var dialog = new DisplayPreferencesDialog(draft, snapshot, _viewModel.PreferencesNotice)
            {
                Owner = _popup,
            };
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            if (!IsAccepting())
            {
                return;
            }

            var (outcome, current) = await CommitAsync(draft, token).ConfigureAwait(true);
            if (outcome == DisplayPreferencesCommitOutcome.Canceled || !IsAccepting())
            {
                return;
            }

            if (current is not null)
            {
                snapshot = current;
            }

            if (outcome == DisplayPreferencesCommitOutcome.Applied)
            {
                return;
            }

            ShowSaveFailure();
        }
    }

    private async Task<AccountOrderSnapshot?> LoadSnapshotAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _loadAccountSnapshot(cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
            _showMessage("Configured accounts could not be read for the settings order list.");
            return null;
        }
    }

    private async Task<(DisplayPreferencesCommitOutcome Outcome, AccountOrderSnapshot? Snapshot)> CommitAsync(
        DisplayPreferencesDraft draft,
        CancellationToken cancellationToken)
    {
        var snapshot = await LoadSnapshotAsync(cancellationToken).ConfigureAwait(true);
        if (snapshot is null || !IsAccepting())
        {
            return (DisplayPreferencesCommitOutcome.Canceled, null);
        }

        var built = draft.Build(
            _applied.AccountOrder,
            snapshot.Accounts,
            snapshot.IsAuthoritative);
        DisplayPreferencesStoreResult result;
        try
        {
            result = draft.ResetRequested
                ? await _operations.ResetAsync(cancellationToken).ConfigureAwait(true)
                : await _operations.SaveAsync(built, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return (DisplayPreferencesCommitOutcome.Canceled, null);
        }

        // A durable commit that finished while shutdown began is not published to the
        // closing UI. The next load observes the committed file.
        if (!IsAccepting())
        {
            return (DisplayPreferencesCommitOutcome.Canceled, snapshot);
        }

        if (!result.IsSuccess)
        {
            return (DisplayPreferencesCommitOutcome.Retry, snapshot);
        }

        if (draft.ResetRequested)
        {
            var defaultOrder = AccountOrderReconciler.Reconcile(
                [],
                [],
                snapshot.Accounts.Select(account => account.AccountId).ToArray(),
                snapshot.IsAuthoritative);
            _applied = DisplayPreferences.Default;
            Apply(_applied, useLegacyTooltipOrder: true);
            _viewModel.AccountList.ApplyAccountOrder(defaultOrder);
        }
        else
        {
            _applied = built;
            Apply(built, useLegacyTooltipOrder: built.HasDefaultMetricPresentation);
        }

        _viewModel.ShowPreferencesNotice(null);
        return (DisplayPreferencesCommitOutcome.Applied, snapshot);
    }

    private void Apply(DisplayPreferences preferences, bool useLegacyTooltipOrder)
    {
        _viewModel.ApplyDisplayPreferences(preferences, useLegacyTooltipOrder);
        _viewModel.AccountList.ApplyAccountOrder(preferences.AccountOrder);
    }

    private bool IsAccepting()
    {
        lock (_admissionGate)
        {
            return _accepting;
        }
    }

    private void ShowSaveFailure() =>
        MessageBox.Show(
            _popup,
            "Display preferences could not be saved. The previous preferences and the current display are unchanged. Try again.",
            "BaboJUPulse",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

    private static bool IsExpectedStorageFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            NotSupportedException or
            System.Security.SecurityException;
}
