using System.IO;
using System.Windows;
using BaboJUPulse.Core.Startup;

namespace BaboJUPulse.Tray;

/// <summary>
/// The small secondary Startup surface. It presents the observed current-user
/// registration state and forwards only explicit user actions. Display preferences are not
/// part of this dialog, so startup changes are never committed or rolled back through
/// display Apply, Cancel, or Reset.
/// </summary>
public partial class StartupRegistrationDialog : Window
{
    private readonly Func<
        StartupRegistrationOperation,
        StartupRegistrationSnapshot,
        CancellationToken,
        Task<StartupRegistrationOperationResult>> _execute;
    private readonly string? _currentExecutableFailureMessage;
    private StartupRegistrationSnapshot _state;
    private bool _busy;

    internal StartupRegistrationDialog(
        StartupRegistrationSnapshot state,
        string? currentExecutableFailureMessage,
        Func<
            StartupRegistrationOperation,
            StartupRegistrationSnapshot,
            CancellationToken,
            Task<StartupRegistrationOperationResult>> execute)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(execute);

        _currentExecutableFailureMessage = currentExecutableFailureMessage;
        _execute = execute;
        _state = state;
        InitializeComponent();
        DialogWorkArea.Attach(this);
        ApplyState(state);
    }

    private async void OnEnableClick(object sender, RoutedEventArgs e) =>
        await RunAsync(StartupRegistrationOperation.Enable, confirmation: null);

    private async void OnDisableClick(object sender, RoutedEventArgs e) =>
        await RunAsync(StartupRegistrationOperation.Disable, confirmation: null);

    private async void OnRepairClick(object sender, RoutedEventArgs e) =>
        await RunAsync(
            StartupRegistrationOperation.Repair,
            "Repair will replace the app-owned BaboJUPulse startup entry with the current executable path. Windows may still delay or disable startup apps. Continue?");

    private async void OnRemoveClick(object sender, RoutedEventArgs e) =>
        await RunAsync(
            StartupRegistrationOperation.RemoveStale,
            "Remove will delete the app-owned BaboJUPulse startup entry that points to a different executable path. It will not remove another application's entry. Continue?");

    private async Task RunAsync(
        StartupRegistrationOperation operation,
        string? confirmation)
    {
        if (_busy)
        {
            return;
        }

        if (confirmation is not null &&
            MessageBox.Show(
                this,
                confirmation,
                "BaboJUPulse",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var result = await _execute(operation, _state, CancellationToken.None).ConfigureAwait(true);
            ApplyState(result.ObservedState);
            ShowResult(result.Message);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (IsExpectedFailure(exception))
        {
            ShowResult(
                "The startup registration operation could not be completed. Reopen this window to inspect the current state.");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void ApplyState(StartupRegistrationSnapshot state)
    {
        _state = state;
        StatusTextBlock.Text = DescribeStatus(state.Status);
        DetailTextBlock.Text = DescribeDetail(state);

        var canRegisterCurrentExecutable = _currentExecutableFailureMessage is null;
        EnableButton.Visibility = state.Status == StartupRegistrationStatus.Absent &&
            canRegisterCurrentExecutable
                ? Visibility.Visible
                : Visibility.Collapsed;
        DisableButton.Visibility = state.Status == StartupRegistrationStatus.Registered
            ? Visibility.Visible
            : Visibility.Collapsed;
        RepairButton.Visibility = state.Status == StartupRegistrationStatus.Stale &&
            canRegisterCurrentExecutable
                ? Visibility.Visible
                : Visibility.Collapsed;
        RemoveButton.Visibility = state.Status == StartupRegistrationStatus.Stale
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private string DescribeDetail(StartupRegistrationSnapshot state) => state.Status switch
    {
        StartupRegistrationStatus.Absent when _currentExecutableFailureMessage is not null =>
            _currentExecutableFailureMessage,
        StartupRegistrationStatus.Absent =>
            "BaboJUPulse does not start at Windows sign-in until you enable it.",
        StartupRegistrationStatus.Registered =>
            "This entry matches the running executable. A Windows or policy disable is not overridden by BaboJUPulse.",
        StartupRegistrationStatus.Stale =>
            "The app-owned entry points to a different BaboJUPulse executable path. Repair it to use this executable, or remove the entry. No other application's entry is changed.",
        StartupRegistrationStatus.Conflicting =>
            StartupRegistrationMessages.ConflictingEntry,
        StartupRegistrationStatus.Unavailable =>
            StartupRegistrationMessages.DescribeUnavailable(state.Failure),
        _ =>
            "The startup registration state is not available.",
    };

    private static string DescribeStatus(StartupRegistrationStatus status) => status switch
    {
        StartupRegistrationStatus.Absent => "Not registered",
        StartupRegistrationStatus.Registered => "Registered for this executable",
        StartupRegistrationStatus.Stale => "Registered for a different BaboJUPulse path",
        StartupRegistrationStatus.Conflicting => "Startup entry needs manual review",
        StartupRegistrationStatus.Unavailable => "Startup registration unavailable",
        _ => "Startup registration unavailable",
    };

    private void ShowResult(string message)
    {
        ResultTextBlock.Text = message;
        ResultTextBlock.Visibility = Visibility.Visible;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        EnableButton.IsEnabled = !busy;
        DisableButton.IsEnabled = !busy;
        RepairButton.IsEnabled = !busy;
        RemoveButton.IsEnabled = !busy;
    }

    private static bool IsExpectedFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            NotSupportedException or
            System.Security.SecurityException;
}
