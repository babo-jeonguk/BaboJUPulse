using System.ComponentModel;
using BaboJUPulse.TaskbarNativeHostPoc.Core;

namespace BaboJUPulse.TaskbarNativeHostPoc;

/// <summary>
/// Owns the native host window and its taskbar attachment. Keeping creation,
/// reparenting, retry, and placement here keeps the controller focused on
/// metrics, occupancy, and lifecycle decisions.
/// </summary>
internal sealed class TaskbarHostManager : IDisposable
{
    private const int MaxAttachAttempts = 10;

    private readonly PocLog _log;
    private readonly HostStyle _hostStyle;
    private readonly ReadoutRenderer _renderer;
    private readonly Func<nint> _ownerProvider;
    private NativeHost? _host;
    private PixelRect? _lastSlot;
    private int _attachFailures;
    private bool _simulateAttachFailurePending;
    private bool _isDisposed;

    public TaskbarHostManager(PocLog log, PocOptions options, Func<nint> ownerProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(ownerProvider);
        _log = log;
        _hostStyle = options.HostStyle;
        _renderer = options.Renderer;
        _ownerProvider = ownerProvider;
        _simulateAttachFailurePending = options.SimulateAttachFailure;
    }

    public bool HasLivePlacement =>
        _host is { IsAlive: true } && _lastSlot is not null;

    public NativeHost? EnsureAttached(TaskbarSnapshot taskbar, PixelRect slot)
    {
        if (_isDisposed)
        {
            return null;
        }

        if (_simulateAttachFailurePending)
        {
            _simulateAttachFailurePending = false;
            _log.Write("host:attach-simulated-failure");
            return null;
        }

        if (_host is not null && !_host.IsAlive)
        {
            _log.Write("host:lost");
            DisposeHost();
        }

        if (_attachFailures >= MaxAttachAttempts)
        {
            _log.Write($"attach:retry-exhausted attempts={_attachFailures}");
            return null;
        }

        if (_host is null && !TryCreateHost(taskbar, slot))
        {
            return null;
        }

        var host = _host;
        if (host is null)
        {
            return null;
        }

        if (WindowDiagnostics.IsHostedBy(host.Handle, taskbar.Handle))
        {
            _attachFailures = 0;
            return host;
        }

        if (!host.TryReparent(taskbar.Handle, out var error))
        {
            _attachFailures++;
            _log.Write(
                $"host:setparent-failed error={error} attempt={_attachFailures} "
                + WindowDiagnostics.Describe(host.Handle, taskbar.Handle));
            LogExhausted();
            return null;
        }

        _log.Write($"host:after-attach {WindowDiagnostics.Describe(host.Handle, taskbar.Handle)}");
        if (!WindowDiagnostics.IsHostedBy(host.Handle, taskbar.Handle))
        {
            _attachFailures++;
            _log.Write(
                $"host:hierarchy-mismatch attempt={_attachFailures} "
                + WindowDiagnostics.Describe(host.Handle, taskbar.Handle));
            LogExhausted();
            return null;
        }

        _attachFailures = 0;
        return host;
    }

    public bool PlaceIfNeeded(NativeHost host, PixelRect slot, nint taskbar)
    {
        if (_lastSlot == slot && host.IsVisible)
        {
            return true;
        }

        if (!host.Place(slot, taskbar))
        {
            return false;
        }

        _lastSlot = slot;
        return true;
    }

    public void Hide()
    {
        _host?.Hide();
        _lastSlot = null;
    }

    public void SetMetrics(int cpuPercent, int ramPercent)
    {
        _host?.SetMetrics(cpuPercent, ramPercent);
    }

    public void OnShellChanged()
    {
        DisposeHost();
        _attachFailures = 0;
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        DisposeHost();
        GC.SuppressFinalize(this);
    }

    private bool TryCreateHost(TaskbarSnapshot taskbar, PixelRect slot)
    {
        try
        {
            _host = NativeHost.Create(
                _log,
                _hostStyle,
                _renderer,
                _ownerProvider(),
                Math.Max(1, slot.Width),
                Math.Max(1, slot.Height));
        }
        catch (Win32Exception exception)
        {
            LogCreateFailure(exception);
            return false;
        }
        catch (InvalidOperationException exception)
        {
            LogCreateFailure(exception);
            return false;
        }
        catch (ArgumentException exception)
        {
            LogCreateFailure(exception);
            return false;
        }
        catch (NotSupportedException exception)
        {
            LogCreateFailure(exception);
            return false;
        }

        _log.Write($"host:before-attach {WindowDiagnostics.Describe(_host.Handle, taskbar.Handle)}");
        if (!_host.HasPassiveStyles() || !_host.IsContentReady)
        {
            _attachFailures++;
            _log.Write(
                $"host:content-not-ready passive={_host.HasPassiveStyles()} "
                + $"renderer={_renderer} attempt={_attachFailures}");
            DisposeHost();
            return false;
        }

        return true;
    }

    private void LogCreateFailure(Exception exception)
    {
        _attachFailures++;
        _log.Write(
            $"host:create-failed type={exception.GetType().Name} message={exception.Message} "
            + $"attempt={_attachFailures}");
        DisposeHost();
        LogExhausted();
    }

    private void LogExhausted()
    {
        if (_attachFailures >= MaxAttachAttempts)
        {
            _log.Write($"attach:retry-exhausted attempts={_attachFailures}");
        }
    }

    private void DisposeHost()
    {
        _host?.Dispose();
        _host = null;
        _lastSlot = null;
    }
}
