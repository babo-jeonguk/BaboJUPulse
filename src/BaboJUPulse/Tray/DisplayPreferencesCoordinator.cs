using System.IO;
using System.Windows;
using BaboJUPulse.Core.Preferences;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Supplies the account snapshot and settings dialog for the Core preference session. A
/// draft is applied only after a successful durable reset or save; a failure leaves both
/// the previous file and the applied UI unchanged. No UI is published after the session
/// stops accepting work.
/// </summary>
internal sealed class DisplayPreferencesCoordinator
{
    private readonly DisplayPreferencesSessionController _session;
    private readonly TrayPopup _popup;
    private readonly TrayPopupViewModel _viewModel;
    private readonly Func<CancellationToken, Task<AccountOrderSnapshot>> _loadAccountSnapshot;
    private readonly Action<string> _showMessage;
    private readonly Action<Window> _attachDialogTheme;

    internal DisplayPreferencesCoordinator(
        TrayPopup popup,
        TrayPopupViewModel viewModel,
        Func<CancellationToken, Task<AccountOrderSnapshot>> loadAccountSnapshot,
        Action<string> showMessage,
        DisplayPreferencesSessionController session,
        Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(loadAccountSnapshot);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _popup = popup;
        _viewModel = viewModel;
        _loadAccountSnapshot = loadAccountSnapshot;
        _showMessage = showMessage;
        _session = session;
        _attachDialogTheme = attachDialogTheme;
    }

    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        DisplayPreferencesLoadResult load;
        try
        {
            load = await _session.LoadAsync(cancellationToken).ConfigureAwait(true);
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

        if (!_session.IsAccepting)
        {
            return;
        }

        Apply(load.Preferences, useLegacyTooltipOrder: load.Preferences.HasDefaultMetricPresentation);
        _viewModel.AccountList.ApplyAccountOrder(load.Preferences.AccountOrder);
        _viewModel.ShowPreferencesNotice(load.RecoveryMessage);
    }

    internal async Task OpenSettingsAsync(CancellationToken cancellationToken)
    {
        if (!await _session.TryBeginSettingsAsync(cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            await OpenSettingsCoreAsync(cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _session.EndSettings();
        }
    }

    private async Task OpenSettingsCoreAsync(CancellationToken cancellationToken)
    {
        var snapshot = await LoadSnapshotAsync(cancellationToken).ConfigureAwait(true);
        if (snapshot is null || !_session.IsAccepting)
        {
            return;
        }

        var draft = new DisplayPreferencesDraft(_session.Applied, snapshot.Accounts);
        while (true)
        {
            if (!_session.IsAccepting)
            {
                return;
            }

            var dialog = new DisplayPreferencesDialog(draft, snapshot, _viewModel.PreferencesNotice)
            {
                Owner = _popup,
            };
            _attachDialogTheme(dialog);
            if (dialog.ShowDialog() != true)
            {
                return;
            }

            if (!_session.IsAccepting)
            {
                return;
            }

            var current = await LoadSnapshotAsync(cancellationToken).ConfigureAwait(true);
            if (current is null)
            {
                return;
            }

            snapshot = current;
            var commit = await _session
                .CommitAsync(draft, snapshot, cancellationToken)
                .ConfigureAwait(true);
            if (commit.Outcome == DisplayPreferencesCommitOutcome.Canceled || !_session.IsAccepting)
            {
                return;
            }

            if (commit.Outcome == DisplayPreferencesCommitOutcome.Retry)
            {
                ShowSaveFailure();
                continue;
            }

            Apply(commit.Preferences, useLegacyTooltipOrder: commit.Preferences.HasDefaultMetricPresentation);
            _viewModel.AccountList.ApplyAccountOrder(commit.AccountOrder);
            _viewModel.ShowPreferencesNotice(null);
            return;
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
            if (_session.IsAccepting)
            {
                _showMessage("Configured accounts could not be read for the settings order list.");
            }

            return null;
        }
    }

    private void Apply(DisplayPreferences preferences, bool useLegacyTooltipOrder) =>
        _viewModel.ApplyDisplayPreferences(preferences, useLegacyTooltipOrder);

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
