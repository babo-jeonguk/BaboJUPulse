using System.Windows;
using System.Windows.Interop;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Tray;

internal sealed class WindowThemeHelper : IDisposable
{
    private const int MinimumDwmBuild = 22000;
    private const uint LightHairlineColorRef = 0x00E1D5CB;
    private const uint DarkHairlineColorRef = 0x00695547;

    private readonly SystemThemeMonitor _themeMonitor;
    private readonly List<WindowSubscription> _subscriptions = [];
    private bool _disposed;

    internal WindowThemeHelper(SystemThemeMonitor themeMonitor)
    {
        ArgumentNullException.ThrowIfNull(themeMonitor);
        _themeMonitor = themeMonitor;
        _themeMonitor.ThemeChanged += OnThemeChanged;
    }

    internal void AttachDialog(Window window) => Attach(window, isFlyout: false);

    internal void Attach(Window window, bool isFlyout)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (_disposed)
        {
            return;
        }

        RemoveClosedSubscriptions();
        foreach (var subscription in _subscriptions)
        {
            if (subscription.Target.TryGetTarget(out var existing) && ReferenceEquals(existing, window))
            {
                subscription.IsFlyout |= isFlyout;
                EnsureSourceInitializedSubscription(window, subscription);
                ApplyWindowTheme(existing, _themeMonitor.CurrentTheme, subscription.IsFlyout);
                return;
            }
        }

        var target = new WeakReference<Window>(window);
        var created = new WindowSubscription(target, isFlyout);
        _subscriptions.Add(created);
        window.Closed += OnWindowClosed;
        EnsureSourceInitializedSubscription(window, created);
        ApplyWindowTheme(window, _themeMonitor.CurrentTheme, isFlyout);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _themeMonitor.ThemeChanged -= OnThemeChanged;
        foreach (var subscription in _subscriptions)
        {
            if (subscription.Target.TryGetTarget(out var window))
            {
                window.Closed -= OnWindowClosed;
                window.SourceInitialized -= OnWindowSourceInitialized;
            }
        }

        _subscriptions.Clear();
        GC.SuppressFinalize(this);
    }

    private static void ApplyWindowTheme(Window window, AppVisualTheme theme, bool isFlyout)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, MinimumDwmBuild))
        {
            return;
        }

        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var immersiveDarkMode = theme == AppVisualTheme.Dark ? 1u : 0u;
        _ = TrySetDwmAttribute(handle, NativeMethods.DwmAttributeUseImmersiveDarkMode, immersiveDarkMode);
        if (!isFlyout)
        {
            return;
        }

        if (theme == AppVisualTheme.HighContrast)
        {
            _ = TrySetDwmAttribute(
                handle,
                NativeMethods.DwmAttributeWindowCornerPreference,
                NativeMethods.DwmWindowCornerDefault);
            _ = TrySetDwmAttribute(
                handle,
                NativeMethods.DwmAttributeBorderColor,
                NativeMethods.DwmColorDefault);
            return;
        }

        var borderColor = theme == AppVisualTheme.Dark ? DarkHairlineColorRef : LightHairlineColorRef;
        _ = TrySetDwmAttribute(
            handle,
            NativeMethods.DwmAttributeWindowCornerPreference,
            NativeMethods.DwmWindowCornerRound);
        _ = TrySetDwmAttribute(handle, NativeMethods.DwmAttributeBorderColor, borderColor);
    }

    private static bool TrySetDwmAttribute(nint handle, uint attribute, uint value)
    {
        try
        {
            var result = NativeMethods.DwmSetWindowAttribute(handle, attribute, in value, sizeof(uint));
            return result >= 0;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    private void EnsureSourceInitializedSubscription(Window window, WindowSubscription subscription)
    {
        if (subscription.AwaitsSourceInitialized)
        {
            return;
        }

        if (new WindowInteropHelper(window).Handle != IntPtr.Zero)
        {
            return;
        }

        subscription.AwaitsSourceInitialized = true;
        window.SourceInitialized += OnWindowSourceInitialized;
    }

    private void OnWindowSourceInitialized(object? sender, EventArgs e)
    {
        if (sender is not Window window || _disposed)
        {
            return;
        }

        window.SourceInitialized -= OnWindowSourceInitialized;
        foreach (var subscription in _subscriptions)
        {
            if (subscription.Target.TryGetTarget(out var target) && ReferenceEquals(target, window))
            {
                subscription.AwaitsSourceInitialized = false;
                ApplyWindowTheme(target, _themeMonitor.CurrentTheme, subscription.IsFlyout);
            }
        }
    }

    private void OnThemeChanged(object? sender, AppVisualTheme theme)
    {
        if (_disposed)
        {
            return;
        }

        RemoveClosedSubscriptions();
        foreach (var subscription in _subscriptions)
        {
            if (subscription.Target.TryGetTarget(out var window))
            {
                ApplyWindowTheme(window, theme, subscription.IsFlyout);
            }
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is not Window window)
        {
            return;
        }

        window.Closed -= OnWindowClosed;
        window.SourceInitialized -= OnWindowSourceInitialized;
        for (var index = _subscriptions.Count - 1; index >= 0; index--)
        {
            if (_subscriptions[index].Target.TryGetTarget(out var target)
                && ReferenceEquals(target, window))
            {
                _subscriptions.RemoveAt(index);
            }
        }
    }

    private void RemoveClosedSubscriptions()
    {
        for (var index = _subscriptions.Count - 1; index >= 0; index--)
        {
            if (!_subscriptions[index].Target.TryGetTarget(out _))
            {
                _subscriptions.RemoveAt(index);
            }
        }
    }

    private sealed class WindowSubscription
    {
        internal WindowSubscription(WeakReference<Window> target, bool isFlyout)
        {
            Target = target;
            IsFlyout = isFlyout;
        }

        internal WeakReference<Window> Target { get; }

        internal bool IsFlyout { get; set; }

        internal bool AwaitsSourceInitialized { get; set; }
    }
}
