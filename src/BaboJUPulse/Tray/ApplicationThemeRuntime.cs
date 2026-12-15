using System.Windows;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns the application-lifetime system theme monitor and window DWM theme helper. The
/// tray surface and dialog hosts receive their theme attachment explicitly from this owner.
/// </summary>
internal sealed class ApplicationThemeRuntime : IDisposable
{
    private readonly SystemThemeMonitor _monitor;
    private readonly WindowThemeHelper _themeHelper;
    private bool _disposed;

    internal ApplicationThemeRuntime()
    {
        _monitor = new SystemThemeMonitor();
        _themeHelper = new WindowThemeHelper(_monitor);
    }

    internal void Initialize() => _monitor.Initialize();

    internal void AttachPopup(TrayPopup popup)
    {
        ArgumentNullException.ThrowIfNull(popup);
        popup.ThemeHelper = _themeHelper;
    }

    internal void AttachDialog(Window window) => _themeHelper.AttachDialog(window);

    internal void NotifySystemThemeChanged() => _monitor.NotifySystemThemeChanged();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _themeHelper.Dispose();
        _monitor.Dispose();
        GC.SuppressFinalize(this);
    }
}
