using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Tray;

public partial class TrayPopup : Window
{
    private const double DesiredWidth = 324;
    private const double MaximumHeight = 520;

    private readonly TrayPopupWindowController _windowController;
    private TrayPopupViewModel? _viewModel;

    internal WindowThemeHelper? ThemeHelper { get; set; }

    public TrayPopup()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
        Closed += OnClosed;
        DpiChanged += OnDpiChanged;
        SizeChanged += OnSizeChanged;
        DataContextChanged += OnDataContextChanged;
        _windowController = new TrayPopupWindowController(this, ShowAtCursor);
    }

    public event EventHandler? AddAccountRequested;

    public event EventHandler? SettingsRequested;

    public event EventHandler<AccountActionEventArgs>? RefreshQuotaRequested;

    public event EventHandler<AccountActionEventArgs>? FinishSetupRequested;

    public event EventHandler<AccountActionEventArgs>? DisableAccountRequested;

    public event EventHandler<AccountActionEventArgs>? EnableAccountRequested;

    public event EventHandler<AccountActionEventArgs>? RebindAccountRequested;

    public event EventHandler<AccountActionEventArgs>? ReplaceKeyRequested;

    public event EventHandler<AccountActionEventArgs>? RenameAccountRequested;

    public event EventHandler<AccountActionEventArgs>? RemoveAccountRequested;

    public void ShowNearCursor() => _windowController.Open();

    /// <summary>
    /// Hides the popup and ends its session when exit starts, so nothing can restore, activate,
    /// or reopen it while shutdown waits. <see cref="CloseForExit"/> still closes the window.
    /// </summary>
    public void BeginExit() => _windowController.BeginExit();

    public void CloseForExit() => _windowController.Exit();

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _windowController.WatchOwnDialogs();
        TrayPopupWindowController.ApplyToolWindow(this);
        ThemeHelper?.Attach(this, isFlyout: true);
    }

    private void ShowAtCursor()
    {
        PositionNearCursor();
        Show();
        UpdateLayout();
        PositionNearCursor();
    }

    private void OnDpiChanged(object sender, EventArgs e)
    {
        if (IsVisible)
        {
            PositionNearCursor();
        }
    }

    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            HidePopup();
            e.Handled = true;
            return;
        }

        if (!e.IsRepeat)
        {
            _windowController.ClearFocusedRowPin();
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _windowController.ClearRowPins();
        DetachViewModel();
        DataContextChanged -= OnDataContextChanged;
        SizeChanged -= OnSizeChanged;
        Closed -= OnClosed;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        DetachViewModel();
        if (e.NewValue is TrayPopupViewModel viewModel)
        {
            AttachViewModel(viewModel);
        }
    }

    private void AttachViewModel(TrayPopupViewModel viewModel)
    {
        _viewModel = viewModel;
        _windowController.AttachViewModel(viewModel);
    }

    private void DetachViewModel()
    {
        _viewModel = null;
        _windowController.AttachViewModel(null);
    }

    private void OnAccountRowMouseEnter(object sender, RoutedEventArgs e)
    {
        _windowController.ClearEnteredRowPin(sender);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => HidePopup();

    private void OnAddAccountClick(object sender, RoutedEventArgs e) =>
        AddAccountRequested?.Invoke(this, EventArgs.Empty);

    private void OnSettingsClick(object sender, RoutedEventArgs e) =>
        SettingsRequested?.Invoke(this, EventArgs.Empty);

    private void OnRefreshQuotaClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: AccountListItemViewModel row })
        {
            return;
        }

        var owner = TrayPopupWindowController.FindRowOwner(sender);
        var args = new AccountActionEventArgs(row.AccountId);
        RaiseAccountAction(sender, RefreshQuotaRequested, args);
        if (args.Admitted)
        {
            _windowController.PinRow(row, owner);
        }
    }

    private void OnFinishSetupClick(object sender, RoutedEventArgs e) =>
        RaiseAccountAction(sender, FinishSetupRequested);

    private void OnDisableAccountClick(object sender, RoutedEventArgs e) =>
        RaiseAccountAction(sender, DisableAccountRequested);

    private void OnEnableAccountClick(object sender, RoutedEventArgs e) =>
        RaiseAccountAction(sender, EnableAccountRequested);

    private void OnRebindAccountClick(object sender, RoutedEventArgs e) =>
        RaiseAccountAction(sender, RebindAccountRequested);

    private void OnReplaceKeyClick(object sender, RoutedEventArgs e) =>
        RaiseAccountAction(sender, ReplaceKeyRequested);

    private void OnRenameAccountClick(object sender, RoutedEventArgs e) =>
        RaiseAccountAction(sender, RenameAccountRequested);

    private void OnRemoveAccountClick(object sender, RoutedEventArgs e) =>
        RaiseAccountAction(sender, RemoveAccountRequested);

    private void OnDismissFeedbackNoticeClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string message })
        {
            _viewModel?.DismissFeedbackNotice(message);
        }
    }

    private void RaiseAccountAction(
        object sender,
        EventHandler<AccountActionEventArgs>? handler,
        AccountActionEventArgs? args = null)
    {
        if (sender is FrameworkElement { Tag: AccountListItemViewModel row })
        {
            if (_viewModel is not null)
            {
                _viewModel.AccountList.SelectedAccount = row;
            }

            handler?.Invoke(this, args ?? new AccountActionEventArgs(row.AccountId));
        }
    }

    internal void HidePopup()
    {
        _windowController.Dismiss();
    }

    private void OnSizeChanged(object sender, EventArgs e)
    {
        if (IsVisible)
        {
            PositionNearCursor();
        }
    }

    private void PositionNearCursor()
    {
        var maxBounds = TrayPopupPositioner.Calculate(DesiredWidth, MaximumHeight);
        Width = maxBounds.Width;
        MaxHeight = maxBounds.Height;

        double effectiveHeight;
        if (ActualHeight > 0)
        {
            effectiveHeight = ActualHeight;
        }
        else
        {
            UpdateLayout();
            Measure(new Size(maxBounds.Width, maxBounds.Height));
            effectiveHeight =
                TrayPopupPositioner.ClampPopupHeight(DesiredSize.Height, maxBounds.Height);
        }

        effectiveHeight = TrayPopupPositioner.ClampPopupHeight(effectiveHeight, maxBounds.Height);
        var bounds = TrayPopupPositioner.Calculate(maxBounds.Width, effectiveHeight);
        Left = bounds.Left;
        Top = bounds.Top;
    }
}

/// <summary>
/// Carries the local QuotaAccountId of the row whose quick action was invoked.
/// </summary>
public sealed class AccountActionEventArgs(QuotaAccountId accountId) : EventArgs
{
    public QuotaAccountId AccountId { get; } = accountId;

    public bool Admitted { get; internal set; }
}

internal sealed class TrayPopupWindowController : ITrayPopupWindow
{
    private readonly TrayPopup _popup;
    private readonly Action _showWindow;
    private readonly TrayPopupDismissal _dismissal;
    private readonly DispatcherTimer _guardTimer;
    private DispatcherOperation? _pendingSettle;
    private bool _closed;
    private TrayPopupViewModel? _viewModel;

    internal TrayPopupWindowController(TrayPopup popup, Action showWindow)
    {
        ArgumentNullException.ThrowIfNull(popup);
        ArgumentNullException.ThrowIfNull(showWindow);
        _popup = popup;
        _showWindow = showWindow;
        _dismissal = new TrayPopupDismissal(this);
        _guardTimer = new DispatcherTimer(DispatcherPriority.Normal, popup.Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(400),
        };
        _guardTimer.Tick += OnGuardTimerTick;
        popup.Deactivated += OnDeactivated;
        popup.Closing += OnClosing;
        popup.Closed += OnClosed;
        ComponentDispatcher.LeaveThreadModal += OnLeaveThreadModal;
    }

    public bool IsVisible => _popup.IsVisible;

    public bool IsActive => _popup.IsActive;

    /// <summary>
    /// Gets a value indicating whether an own dialog is open. WPF disables the popup, shows the
    /// dialog, and only then enters the modal loop, so the popup loses activation before
    /// <see cref="ComponentDispatcher.IsThreadModal"/> is set.
    /// </summary>
    public bool HasOwnDialog
    {
        get
        {
            var handle = new WindowInteropHelper(_popup).Handle;
            return ComponentDispatcher.IsThreadModal ||
                (handle != IntPtr.Zero && !NativeMethods.IsWindowEnabled(handle));
        }
    }

    public bool HasManualRead => _viewModel?.IsExplicitManualReadRunning == true;

    public void Show() => _showWindow();

    public void Activate() => _ = _popup.Activate();

    public void Hide()
    {
        ClearRowPins();
        _popup.Hide();
    }

    public void FocusCloseButton() => _ = _popup.CloseButton.Focus();

    public void FocusIfLost()
    {
        if (!_popup.IsKeyboardFocusWithin)
        {
            _ = _popup.Focus();
        }
    }

    public void StartOpeningGuard()
    {
        _guardTimer.Stop();
        _guardTimer.Start();
    }

    public void StopOpeningGuard() => _guardTimer.Stop();

    public void PostSettle() =>
        _pendingSettle ??= _popup.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(RunSettle));

    /// <summary>
    /// Windows tells the popup when a dialog disables it, also when the popup was already
    /// inactive, and when the last dialog is gone, also when that dialog closed before its modal
    /// loop started. No other event reports these two cases.
    /// </summary>
    internal void WatchOwnDialogs() =>
        HwndSource.FromHwnd(new WindowInteropHelper(_popup).Handle)?.AddHook(OnWindowMessage);

    internal void Open() => _dismissal.Open();

    internal void BeginExit() => _dismissal.BeginExit();

    internal void Exit()
    {
        _dismissal.BeginExit();
        if (!_closed)
        {
            _popup.Close();
        }
    }

    internal void Dismiss() => _dismissal.Dismiss();

    internal void AttachViewModel(TrayPopupViewModel? viewModel)
    {
        if (ReferenceEquals(_viewModel, viewModel))
        {
            return;
        }

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = viewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        _dismissal.RequestSettle();
    }

    internal static ListBoxItem? FindRowOwner(object sender) =>
        sender is DependencyObject source ? FindAncestor<ListBoxItem>(source) : null;

    internal void PinRow(AccountListItemViewModel row, ListBoxItem? owner)
    {
        if (_viewModel is null)
        {
            return;
        }

        _viewModel.AccountList.PinOutcome(row.AccountId);
        _ = owner?.Focus();
    }

    internal void ClearRowPins()
    {
        _viewModel?.AccountList.ClearOutcomePins();
    }

    internal void ClearFocusedRowPin()
    {
        if (_viewModel is null ||
            Keyboard.FocusedElement is not DependencyObject focused ||
            FindAncestor<ListBoxItem>(focused)?.DataContext is not AccountListItemViewModel row ||
            !row.IsOutcomePinned)
        {
            return;
        }

        _viewModel.AccountList.ClearOutcomePin(row.AccountId);
    }

    internal void ClearEnteredRowPin(object sender)
    {
        if (_viewModel is null ||
            sender is not FrameworkElement { DataContext: AccountListItemViewModel row } ||
            !row.IsOutcomePinned)
        {
            return;
        }

        _viewModel.AccountList.ClearOutcomePin(row.AccountId);
    }

    internal static void ApplyToolWindow(Window window)
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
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

    private static bool IsPointerButtonDown() =>
        IsKeyDown(NativeMethods.VirtualKeyLeftButton) ||
        IsKeyDown(NativeMethods.VirtualKeyRightButton) ||
        IsKeyDown(NativeMethods.VirtualKeyMiddleButton);

    private static bool IsKeyDown(int virtualKey) =>
        (NativeMethods.GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private static T? FindAncestor<T>(DependencyObject? source)
        where T : DependencyObject
    {
        var current = source;
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private void RunSettle()
    {
        _pendingSettle = null;
        _dismissal.Settle();
    }

    private void OnGuardTimerTick(object? sender, EventArgs e) => _dismissal.EndOpeningGuard();

    private void OnDeactivated(object? sender, EventArgs e) =>
        _dismissal.OnDeactivated(IsPointerButtonDown());

    private void OnLeaveThreadModal(object? sender, EventArgs e) => _dismissal.RequestSettle();

    private IntPtr OnWindowMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == NativeMethods.WindowMessageEnable)
        {
            _dismissal.RequestSettle();
        }

        return IntPtr.Zero;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_dismissal.IsExiting)
        {
            return;
        }

        e.Cancel = true;
        _dismissal.Dismiss();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _popup.Deactivated -= OnDeactivated;
        _popup.Closing -= OnClosing;
        _popup.Closed -= OnClosed;
        ComponentDispatcher.LeaveThreadModal -= OnLeaveThreadModal;
        _guardTimer.Stop();
        _guardTimer.Tick -= OnGuardTimerTick;
        _ = _pendingSettle?.Abort();
        _pendingSettle = null;
        AttachViewModel(null);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(
                e.PropertyName,
                nameof(TrayPopupViewModel.IsExplicitManualReadRunning),
                StringComparison.Ordinal))
        {
            _dismissal.RequestSettle();
        }
    }
}
