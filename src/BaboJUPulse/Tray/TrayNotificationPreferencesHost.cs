using System.Windows;
using BaboJUPulse.Core.Notifications;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns the notification-preference operation host, session, and secondary dialog for the
/// tray surface. It exists only after the application-lifetime account-collection owner is
/// held. A committed change is published to the notification runtime immediately; a
/// failed save, a cancellation, or a commit that finishes after teardown leaves the
/// applied state unchanged and is not published to the closing UI.
/// </summary>
internal sealed class TrayNotificationPreferencesHost : IDisposable
{
    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly TrayPopup _popup;
    private readonly NotificationPreferencesOperationHost _operations;
    private readonly NotificationPreferencesSession _session;
    private readonly Action<NotificationPreferences> _onApplied;
    private readonly Action<string> _showMessage;
    private readonly Action<Window> _attachDialogTheme;
    private int _stopRequested;
    private bool _disposed;
    private string? _recoveryNotice;

    internal TrayNotificationPreferencesHost(
        TrayPopup popup,
        Action<NotificationPreferences> onApplied,
        Action<string> showMessage,
        Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(onApplied);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _popup = popup;
        _onApplied = onApplied;
        _showMessage = showMessage;
        _attachDialogTheme = attachDialogTheme;
        _operations = new NotificationPreferencesOperationHost();
        _session = new NotificationPreferencesSession(_operations);
        _popup.NotificationSettingsRequested += OnNotificationSettingsRequested;
    }

    internal NotificationPreferences Applied => _session.Applied;

    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        NotificationPreferencesLoadResult load;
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
            load = new NotificationPreferencesLoadResult(
                NotificationPreferences.Default,
                NotificationPreferencesLoadStatus.Invalid);
        }

        if (!_session.IsAccepting)
        {
            return;
        }

        _onApplied(load.Preferences);
        _recoveryNotice = load.RecoveryMessage;
        if (!string.IsNullOrWhiteSpace(load.RecoveryMessage))
        {
            _showMessage(load.RecoveryMessage);
        }
    }

    internal Task<bool> StopAsync()
    {
        if (Interlocked.Exchange(ref _stopRequested, 1) == 0)
        {
            _popup.NotificationSettingsRequested -= OnNotificationSettingsRequested;
            _session.Stop();
        }

        return _operations.StopAsync(ShutdownGrace);
    }

    internal Task Completion => _operations.Completion;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _popup.NotificationSettingsRequested -= OnNotificationSettingsRequested;
        _session.Stop();
        _operations.Dispose();
    }

    private async void OnNotificationSettingsRequested(object? sender, EventArgs e)
    {
        try
        {
            await OpenSettingsAsync(_operations.LifetimeToken).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task OpenSettingsAsync(CancellationToken cancellationToken)
    {
        if (!await _session.TryBeginSettingsAsync(cancellationToken).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            while (true)
            {
                if (!_session.IsAccepting)
                {
                    return;
                }

                var dialog = new NotificationPreferencesDialog(_session.Applied, _recoveryNotice)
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

                var preferences = dialog.SelectedPreferences ?? _session.Applied;
                var commit = await _session
                    .CommitAsync(preferences, dialog.ResetRequested, cancellationToken)
                    .ConfigureAwait(true);
                if (commit.Outcome == NotificationPreferencesCommitOutcome.Canceled ||
                    !_session.IsAccepting)
                {
                    return;
                }

                if (commit.Outcome == NotificationPreferencesCommitOutcome.Retry)
                {
                    ShowSaveFailure();
                    continue;
                }

                _onApplied(commit.Preferences);
                _recoveryNotice = null;
                return;
            }
        }
        finally
        {
            _session.EndSettings();
        }
    }

    private void ShowSaveFailure() =>
        MessageBox.Show(
            _popup,
            "Notification preferences could not be saved. The previous preferences and the current notification behavior are unchanged. Try again.",
            "BaboJUPulse",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

    private static bool IsExpectedStorageFailure(Exception exception) =>
        exception is System.IO.IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            NotSupportedException or
            System.Security.SecurityException;
}
