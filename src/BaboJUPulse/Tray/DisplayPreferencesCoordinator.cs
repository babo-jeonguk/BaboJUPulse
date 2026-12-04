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
/// previous file and the applied UI unchanged.
/// </summary>
internal sealed class DisplayPreferencesCoordinator
{
    private readonly DisplayPreferencesStore _store;
    private readonly TrayPopup _popup;
    private readonly TrayPopupViewModel _viewModel;
    private readonly Func<CancellationToken, Task<AccountOrderSnapshot>> _loadAccountSnapshot;
    private readonly Action<string> _showMessage;
    private DisplayPreferences _applied = DisplayPreferences.Default;

    internal DisplayPreferencesCoordinator(
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        Func<CancellationToken, Task<AccountOrderSnapshot>> loadAccountSnapshot,
        Action<string> showMessage)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(loadAccountSnapshot);
        ArgumentNullException.ThrowIfNull(showMessage);

        _popup = popup;
        _viewModel = viewModel;
        _loadAccountSnapshot = loadAccountSnapshot;
        _showMessage = showMessage;
        _store = new DisplayPreferencesStore();
    }

    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        DisplayPreferencesLoadResult load;
        try
        {
            load = await _store.LoadAsync(cancellationToken).ConfigureAwait(true);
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

        Apply(load.Preferences, useLegacyTooltipOrder: load.Preferences.HasDefaultMetricPresentation);
        _viewModel.ShowPreferencesNotice(load.RecoveryMessage);
    }

    internal async Task OpenSettingsAsync(CancellationToken cancellationToken)
    {
        var snapshot = await LoadSnapshotAsync(cancellationToken).ConfigureAwait(true);
        if (snapshot is null)
        {
            return;
        }

        var draft = new DisplayPreferencesDraft(_applied, snapshot.Accounts);
        while (true)
        {
            var dialog = new DisplayPreferencesDialog(draft, snapshot, _viewModel.PreferencesNotice)
            {
                Owner = _popup,
            };
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            var (outcome, current) = await CommitAsync(draft, cancellationToken).ConfigureAwait(true);
            if (outcome == DisplayPreferencesCommitOutcome.Canceled)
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
        if (snapshot is null)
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
                ? await _store.ResetAsync(cancellationToken).ConfigureAwait(true)
                : await _store.SaveAsync(built, cancellationToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return (DisplayPreferencesCommitOutcome.Canceled, null);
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
