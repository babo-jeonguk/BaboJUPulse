using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Tray;

/// <summary>
/// Owns the notification-area icon, its callback window, and its menu. The icon is
/// registered with the documented Shell_NotifyIcon API and re-added on the shell's
/// TaskbarCreated broadcast, which restores a single icon after an Explorer restart.
/// Registration failure is explicit so startup can close instead of leaving an
/// inaccessible background process.
/// </summary>
internal sealed class TrayIconHost : IDisposable
{
    private readonly HwndSource _source;
    private readonly ContextMenu _menu;
    private readonly Action _open;
    private readonly Action _exit;
    private readonly Action? _onThemeChanged;
    private readonly uint _taskbarCreatedMessage;
    private readonly IconHandle _largeIcon;
    private readonly IconHandle _smallIcon;
    private string _tip = "BaboJUPulse";
    private bool _iconAdded;
    private bool _callbackVersion4;
    private DispatcherTimer? _recoveryTimer;
    private int _recoveryAttempts;
    private bool _disposed;

    public TrayIconHost(Action open, Action exit, Action? onThemeChanged = null)
    {
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(exit);

        _open = open;
        _exit = exit;
        _onThemeChanged = onThemeChanged;
        _taskbarCreatedMessage = NativeMethods.RegisterWindowMessage("TaskbarCreated");
        _source = CreateCallbackWindow();
        _source.AddHook(WindowProcedure);
        _menu = CreateMenu();
        (_largeIcon, _smallIcon) = LoadIconHandles();

        if (!EnsureIcon())
        {
            var error = Marshal.GetLastWin32Error();
            Dispose();
            throw new InvalidOperationException(
                "The notification-area icon could not be created.",
                new System.ComponentModel.Win32Exception(error));
        }
    }

    public void UpdateTooltip(string text)
    {
        if (_disposed)
        {
            return;
        }

        var tip = text.Length > 127 ? text[..127] : text;
        if (string.Equals(_tip, tip, StringComparison.Ordinal))
        {
            return;
        }

        _tip = tip;
        var data = CreateData(NativeMethods.NotifyIconTip | NativeMethods.NotifyIconShowTip);
        _ = NativeMethods.ShellNotifyIcon(NativeMethods.NotifyIconModify, ref data);
    }

    /// <summary>
    /// Creates the alert delivery whose balloons this icon shows. The caller stops it before
    /// disposing the icon.
    /// </summary>
    internal NotificationDelivery CreateNotificationDelivery(TimeProvider timeProvider) =>
        new(new TrayIconNotificationSink(this), timeProvider);

    /// <summary>
    /// Submits one bounded local notification through the documented notification-area
    /// info balloon. <c>NIF_REALTIME</c> discards the balloon when the shell cannot display
    /// it immediately instead of presenting a time-sensitive observation later, while
    /// <c>NIIF_RESPECT_QUIET_TIME</c> keeps Windows quiet time and notification settings in
    /// control. A true result only means the shell accepted the request; it is not a claim
    /// that the user saw it.
    /// </summary>
    public bool TryShowNotification(NotificationMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (_disposed || !_iconAdded)
        {
            return false;
        }

        var data = CreateData(NativeMethods.NotifyIconFlagInfo | NativeMethods.NotifyIconFlagRealtime);
        unsafe
        {
            WriteText(data.InfoTitle, NotificationMessage.MaximumTitleLength + 1, message.Title);
            WriteText(data.Info, NotificationMessage.MaximumBodyLength + 1, message.Body);
        }

        data.InfoFlags = (message.Severity == NotificationSeverity.Warning
            ? NativeMethods.NotifyIconInfoFlagWarning
            : NativeMethods.NotifyIconInfoFlagInfo) | NativeMethods.NotifyIconInfoFlagRespectQuietTime;

        return NativeMethods.ShellNotifyIcon(NativeMethods.NotifyIconModify, ref data);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopIconRecovery();
        if (_recoveryTimer is not null)
        {
            _recoveryTimer.Tick -= OnRecoveryTick;
        }

        if (_iconAdded)
        {
            var data = CreateData(0);
            _ = NativeMethods.ShellNotifyIcon(NativeMethods.NotifyIconDelete, ref data);
            _iconAdded = false;
        }

        _menu.Items.Clear();
        _source.RemoveHook(WindowProcedure);
        _source.Dispose();
        _largeIcon.Dispose();
        _smallIcon.Dispose();
    }

    private static HwndSource CreateCallbackWindow()
    {
        var parameters = new HwndSourceParameters("BaboJUPulseTray")
        {
            WindowStyle = NativeMethods.WindowStylePopup,
            ExtendedWindowStyle = unchecked((int)NativeMethods.WindowStyleExtendedToolWindow),
            PositionX = -32000,
            PositionY = -32000,
            Width = 1,
            Height = 1,
        };

        return new HwndSource(parameters);
    }

    private ContextMenu CreateMenu()
    {
        var resources = Application.Current?.Resources;
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        ApplyStyle(menu, resources, "PulseContextMenu");
        var openItem = new MenuItem { Header = "Open BaboJUPulse" };
        ApplyStyle(openItem, resources, "PulseMenuItem");
        openItem.Click += (_, _) => _open();
        var separator = new Separator();
        ApplyStyle(separator, resources, "PulseSeparator");
        var exitItem = new MenuItem { Header = "Exit" };
        ApplyStyle(exitItem, resources, "PulseMenuItem");
        exitItem.Click += (_, _) => _exit();
        menu.Items.Add(openItem);
        menu.Items.Add(separator);
        menu.Items.Add(exitItem);
        return menu;
    }

    private static void ApplyStyle(FrameworkElement element, ResourceDictionary? resources, string key)
    {
        if (resources is not null && resources.Contains(key) && resources[key] is Style style)
        {
            element.Style = style;
        }
    }

    private static (IconHandle Large, IconHandle Small) LoadIconHandles()
    {
        var processPath = Environment.ProcessPath ??
            throw new InvalidOperationException("The process path is unavailable for tray icon loading.");

        var count = NativeMethods.ExtractIconEx(processPath, 0, out var large, out var small, 1);
        if (count == 0 || (large == IntPtr.Zero && small == IntPtr.Zero))
        {
            throw new InvalidOperationException("The application icon could not be loaded for the tray icon.");
        }

        return (new IconHandle(large), new IconHandle(small));
    }

    private bool EnsureIcon()
    {
        var data = CreateData(
            NativeMethods.NotifyIconMessage |
            NativeMethods.NotifyIconIcon |
            NativeMethods.NotifyIconTip |
            NativeMethods.NotifyIconShowTip);

        if (NativeMethods.ShellNotifyIcon(NativeMethods.NotifyIconModify, ref data))
        {
            _iconAdded = true;
            return true;
        }

        if (!NativeMethods.ShellNotifyIcon(NativeMethods.NotifyIconAdd, ref data))
        {
            return false;
        }

        data.TimeoutOrVersion = NativeMethods.NotifyIconVersion;
        _callbackVersion4 = NativeMethods.ShellNotifyIcon(NativeMethods.NotifyIconSetVersion, ref data);
        _iconAdded = true;
        return true;
    }

    private NativeMethods.NotifyIconData CreateData(uint flags)
    {
        var data = new NativeMethods.NotifyIconData
        {
            Size = (uint)Marshal.SizeOf<NativeMethods.NotifyIconData>(),
            Window = _source.Handle,
            Id = 1,
            Flags = flags,
            CallbackMessage = NativeMethods.TrayCallbackMessage,
            Icon = _smallIcon.IsInvalid ? _largeIcon.DangerousGetHandle() : _smallIcon.DangerousGetHandle(),
        };

        unsafe
        {
            WriteText(data.Tip, 128, _tip);
        }

        return data;
    }

    private static unsafe void WriteText(char* destination, int capacity, string value)
    {
        var length = Math.Min(value.Length, capacity - 1);
        for (var index = 0; index < length; index++)
        {
            destination[index] = value[index];
        }

        destination[length] = '\0';
    }

    private void ShowMenu()
    {
        _menu.Placement = PlacementMode.MousePoint;
        _menu.IsOpen = true;
    }

    private void ScheduleIconRecovery()
    {
        if (_disposed)
        {
            return;
        }

        if (_recoveryTimer is null)
        {
            _recoveryTimer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromSeconds(2),
            };
            _recoveryTimer.Tick += OnRecoveryTick;
        }

        _recoveryAttempts = 0;
        _recoveryTimer.Start();
    }

    private void OnRecoveryTick(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            StopIconRecovery();
            return;
        }

        if (EnsureIcon())
        {
            StopIconRecovery();
            return;
        }

        _recoveryAttempts++;
        if (_recoveryAttempts < 10)
        {
            return;
        }

        StopIconRecovery();
        _exit();
    }

    private void StopIconRecovery() => _recoveryTimer?.Stop();

    private IntPtr WindowProcedure(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message is NativeMethods.WindowMessageSettingChange or NativeMethods.WindowMessageThemeChanged)
        {
            _onThemeChanged?.Invoke();
            return IntPtr.Zero;
        }

        if (_taskbarCreatedMessage != 0 && message == (int)_taskbarCreatedMessage)
        {
            _iconAdded = false;
            if (!EnsureIcon())
            {
                ScheduleIconRecovery();
            }

            handled = true;
            return IntPtr.Zero;
        }

        if (message != NativeMethods.TrayCallbackMessage)
        {
            return IntPtr.Zero;
        }

        // NOTIFYICON_VERSION_4 packs the event in LOWORD and the icon id in HIWORD.
        // Legacy callbacks pass the event directly, which still fits the low word.
        var rawMouseMessage = lParam.ToInt64();
        var mouseMessage = (int)(_callbackVersion4 ? rawMouseMessage & 0xFFFF : rawMouseMessage);
        switch (mouseMessage)
        {
            case NativeMethods.NotifyIconSelect:
            case NativeMethods.NotifyIconKeySelect:
            case NativeMethods.NotifyIconBalloonUserClick:
            case NativeMethods.WindowMessageLeftButtonUp:
                _open();
                break;
            case NativeMethods.WindowMessageContextMenu:
            case NativeMethods.WindowMessageRightButtonUp:
                ShowMenu();
                break;
        }

        handled = true;
        return IntPtr.Zero;
    }
}
