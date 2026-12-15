using System.Windows;
using BaboJUPulse.Core.Startup;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns the small secondary Startup surface for the tray tree. The surface reads the
/// current registry state when it opens and forwards explicit Enable, Disable, Repair, or
/// Remove actions to the Core session. A result that finishes after teardown is not
/// published, and this host retains the operation completion for the application owner.
/// </summary>
internal sealed class TrayStartupRegistrationHost : IDisposable
{
    private static readonly TimeSpan ShutdownGrace = TimeSpan.FromSeconds(2);

    private readonly TrayPopup _popup;
    private readonly StartupRegistrationOperationHost _operations;
    private readonly StartupRegistrationSession _session;
    private readonly string? _currentExecutableFailureMessage;
    private readonly Action<Window> _attachDialogTheme;
    private int _stopRequested;
    private bool _disposed;

    internal TrayStartupRegistrationHost(TrayPopup popup, Action<Window> attachDialogTheme)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(attachDialogTheme);

        _popup = popup;
        _attachDialogTheme = attachDialogTheme;
        var currentCommand = StartupRegistrationCommand.Create(Environment.ProcessPath);
        _currentExecutableFailureMessage = currentCommand.Command is null
            ? StartupRegistrationMessages.DescribeCommandFailure(currentCommand.Failure)
            : null;
        _operations = new StartupRegistrationOperationHost(
            new StartupRegistrationStore(
                new WindowsStartupRegistrationRegistry(),
                WindowsStartupRegistrationRegistry.ValueName),
            currentCommand);
        _session = new StartupRegistrationSession(_operations);
        _popup.StartupRequested += OnStartupRequested;
    }

    internal Task<bool> StopAsync()
    {
        if (Interlocked.Exchange(ref _stopRequested, 1) == 0)
        {
            _popup.StartupRequested -= OnStartupRequested;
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
        _popup.StartupRequested -= OnStartupRequested;
        _session.Stop();
        _operations.Dispose();
    }

    private async void OnStartupRequested(object? sender, EventArgs e)
    {
        try
        {
            await OpenSettingsAsync().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task OpenSettingsAsync()
    {
        if (!_session.TryBeginSettings())
        {
            return;
        }

        try
        {
            var state = await _session
                .ReadAsync(_operations.LifetimeToken)
                .ConfigureAwait(true);
            if (!_session.IsAccepting)
            {
                return;
            }

            var dialog = new StartupRegistrationDialog(
                state,
                _currentExecutableFailureMessage,
                ExecuteAsync)
            {
                Owner = _popup,
            };
            _attachDialogTheme(dialog);
            _ = dialog.ShowDialog();
        }
        finally
        {
            _session.EndSettings();
        }
    }

    private async Task<StartupRegistrationOperationResult> ExecuteAsync(
        StartupRegistrationOperation operation,
        StartupRegistrationSnapshot expectedState,
        CancellationToken cancellationToken)
    {
        var result = operation switch
        {
            StartupRegistrationOperation.Enable => await _session
                .EnableAsync(expectedState, cancellationToken)
                .ConfigureAwait(true),
            StartupRegistrationOperation.Disable => await _session
                .DisableAsync(expectedState, cancellationToken)
                .ConfigureAwait(true),
            StartupRegistrationOperation.Repair => await _session
                .RepairAsync(expectedState, cancellationToken)
                .ConfigureAwait(true),
            StartupRegistrationOperation.RemoveStale => await _session
                .RemoveStaleAsync(expectedState, cancellationToken)
                .ConfigureAwait(true),
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };

        if (!_session.IsAccepting)
        {
            throw new OperationCanceledException(
                "The startup settings surface closed before the result could be shown.");
        }

        return result;
    }
}
