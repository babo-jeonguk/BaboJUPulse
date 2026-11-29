using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Tray;

public partial class TrayPopup : Window
{
    private bool _isExitRequested;
    private bool _wasActivated;

    public TrayPopup()
    {
        InitializeComponent();
        Activated += OnActivated;
        Deactivated += OnDeactivated;
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
        DpiChanged += OnDpiChanged;
    }

    public void ShowNearCursor()
    {
        if (IsVisible)
        {
            Activate();
            return;
        }

        PositionNearCursor();
        _wasActivated = false;
        Show();
        Activate();
        CloseButton.Focus();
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
        if (_isExitRequested || !_wasActivated)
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
            return;
        }

        e.Cancel = true;
        HidePopup();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => HidePopup();

    private void HidePopup()
    {
        Hide();
    }

    private void PositionNearCursor()
    {
        var position = TrayPopupPositioner.Calculate(Width, Height);
        Left = position.Left;
        Top = position.Top;
    }
}
