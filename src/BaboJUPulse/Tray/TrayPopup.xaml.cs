using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Tray;

public partial class TrayPopup : Window
{
    private const double DesiredWidth = 380;
    private const double DesiredHeight = 680;

    private bool _isExitRequested;
    private bool _wasActivated;
    private bool _canDismissOnDeactivate;
    private DispatcherTimer? _activationTimer;

    internal WindowThemeHelper? ThemeHelper { get; set; }

    public TrayPopup()
    {
        InitializeComponent();
        Activated += OnActivated;
        Deactivated += OnDeactivated;
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
        DpiChanged += OnDpiChanged;
    }

    public event EventHandler? AddAccountRequested;

    public event EventHandler? SettingsRequested;

    public event EventHandler? StartupRequested;

    public event EventHandler? NotificationSettingsRequested;

    public event EventHandler? RefreshQuotaRequested;

    public event EventHandler? DisableAccountRequested;

    public event EventHandler? EnableAccountRequested;

    public event EventHandler? RebindAccountRequested;

    public event EventHandler? ReplaceKeyRequested;

    public event EventHandler? RenameAccountRequested;

    public event EventHandler? RemoveAccountRequested;

    public void ShowNearCursor()
    {
        if (IsVisible)
        {
            Activate();
            return;
        }

        PositionNearCursor();
        _wasActivated = false;
        _canDismissOnDeactivate = false;
        Show();
        Activate();
        CloseButton.Focus();
        StartActivationGuard();
    }

    public void CloseForExit()
    {
        _isExitRequested = true;
        Close();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        var currentStyle = IntPtr.Size == 8
            ? NativeMethods.GetWindowLongPtr(handle, NativeMethods.WindowLongExtendedStyle).ToInt64()
            : NativeMethods.GetWindowLong32(handle, NativeMethods.WindowLongExtendedStyle);

        var toolWindowStyle = currentStyle | NativeMethods.WindowStyleExtendedToolWindow;
        if (IntPtr.Size == 8)
        {
            _ = NativeMethods.SetWindowLongPtr(
                handle,
                NativeMethods.WindowLongExtendedStyle,
                new IntPtr(toolWindowStyle));
        }
        else
        {
            _ = NativeMethods.SetWindowLong32(
                handle,
                NativeMethods.WindowLongExtendedStyle,
                (int)toolWindowStyle);
        }

        ThemeHelper?.Attach(this, isFlyout: true);
    }

    private void OnDpiChanged(object sender, System.Windows.DpiChangedEventArgs e)
    {
        if (IsVisible)
        {
            PositionNearCursor();
        }
    }

    private void OnActivated(object? sender, EventArgs e) => _wasActivated = true;

    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (_isExitRequested || !_wasActivated || !_canDismissOnDeactivate)
        {
            return;
        }

        _wasActivated = false;
        HidePopup();
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HidePopup();
            e.Handled = true;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_isExitRequested)
        {
            _activationTimer?.Stop();
            return;
        }

        e.Cancel = true;
        HidePopup();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => HidePopup();

    private void OnAddAccountClick(object sender, RoutedEventArgs e) =>
        AddAccountRequested?.Invoke(this, EventArgs.Empty);

    private void OnSettingsClick(object sender, RoutedEventArgs e) =>
        SettingsRequested?.Invoke(this, EventArgs.Empty);

    private void OnStartupClick(object sender, RoutedEventArgs e) =>
        StartupRequested?.Invoke(this, EventArgs.Empty);

    private void OnNotificationsClick(object sender, RoutedEventArgs e) =>
        NotificationSettingsRequested?.Invoke(this, EventArgs.Empty);

    private void OnRefreshQuotaClick(object sender, RoutedEventArgs e) =>
        RefreshQuotaRequested?.Invoke(this, EventArgs.Empty);

    private void OnDisableAccountClick(object sender, RoutedEventArgs e) =>
        DisableAccountRequested?.Invoke(this, EventArgs.Empty);

    private void OnEnableAccountClick(object sender, RoutedEventArgs e) =>
        EnableAccountRequested?.Invoke(this, EventArgs.Empty);

    private void OnRebindAccountClick(object sender, RoutedEventArgs e) =>
        RebindAccountRequested?.Invoke(this, EventArgs.Empty);

    private void OnReplaceKeyClick(object sender, RoutedEventArgs e) =>
        ReplaceKeyRequested?.Invoke(this, EventArgs.Empty);

    private void OnRenameAccountClick(object sender, RoutedEventArgs e) =>
        RenameAccountRequested?.Invoke(this, EventArgs.Empty);

    private void OnRemoveAccountClick(object sender, RoutedEventArgs e) =>
        RemoveAccountRequested?.Invoke(this, EventArgs.Empty);

    private void HidePopup()
    {
        _wasActivated = false;
        _canDismissOnDeactivate = false;
        _activationTimer?.Stop();
        Hide();
    }

    private void StartActivationGuard()
    {
        if (_activationTimer is null)
        {
            _activationTimer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(400),
            };
            _activationTimer.Tick += OnActivationGuardTick;
        }

        _activationTimer.Stop();
        _activationTimer.Start();
    }

    private void OnActivationGuardTick(object? sender, EventArgs e)
    {
        _activationTimer?.Stop();
        _canDismissOnDeactivate = true;
        if (IsVisible)
        {
            Activate();
        }
    }

    private void PositionNearCursor()
    {
        var bounds = TrayPopupPositioner.Calculate(DesiredWidth, DesiredHeight);
        Width = bounds.Width;
        Height = bounds.Height;
        Left = bounds.Left;
        Top = bounds.Top;
    }
}
