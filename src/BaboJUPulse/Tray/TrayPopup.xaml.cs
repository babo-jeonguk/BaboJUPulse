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
        _windowController = new TrayPopupWindowController(this);
    }

    public event EventHandler? AddAccountRequested;

    public event EventHandler? SettingsRequested;

    public event EventHandler<AccountActionEventArgs>? RefreshQuotaRequested;

    public event EventHandler<AccountActionEventArgs>? DisableAccountRequested;

    public event EventHandler<AccountActionEventArgs>? EnableAccountRequested;

    public event EventHandler<AccountActionEventArgs>? RebindAccountRequested;

    public event EventHandler<AccountActionEventArgs>? ReplaceKeyRequested;

    public event EventHandler<AccountActionEventArgs>? RenameAccountRequested;

    public event EventHandler<AccountActionEventArgs>? RemoveAccountRequested;

    public void ShowNearCursor()
    {
        if (IsVisible)
        {
            Activate();
            return;
        }

        PositionNearCursor();
        _windowController.BeginShow();
        Show();
        UpdateLayout();
        PositionNearCursor();
        Activate();
        CloseButton.Focus();
        _windowController.StartActivationGuard();
    }

    public void CloseForExit()
    {
        _windowController.MarkExitRequested();
        Close();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        TrayPopupWindowController.ApplyToolWindow(this);
        ThemeHelper?.Attach(this, isFlyout: true);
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
        _windowController.PrepareHide();
        Hide();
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

    public QuotaAccountState? ExplicitAdmission { get; internal set; }
}

internal sealed class TrayPopupWindowController
{
    private readonly TrayPopup _popup;
    private bool _isExitRequested;
    private bool _wasActivated;
    private bool _canDismissOnDeactivate;
    private bool _heldForManualRead;
    private DispatcherTimer? _activationTimer;
    private DispatcherOperation? _pendingModalRestore;
    private TrayPopupViewModel? _viewModel;

    internal TrayPopupWindowController(TrayPopup popup)
    {
        ArgumentNullException.ThrowIfNull(popup);
        _popup = popup;
        popup.Activated += OnActivated;
        popup.Deactivated += OnDeactivated;
        popup.Closing += OnClosing;
        popup.Closed += OnClosed;
        ComponentDispatcher.EnterThreadModal += OnEnterThreadModal;
        ComponentDispatcher.LeaveThreadModal += OnLeaveThreadModal;
    }

    internal void BeginShow()
    {
        _wasActivated = false;
        _canDismissOnDeactivate = false;
        _heldForManualRead = false;
    }

    internal void MarkExitRequested()
    {
        _isExitRequested = true;
        _activationTimer?.Stop();
        CancelPendingModalRestore();
    }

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

    internal void StartActivationGuard()
    {
        if (_activationTimer is null)
        {
            _activationTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(400),
            };
            _activationTimer.Tick += OnActivationGuardTick;
        }

        _activationTimer.Stop();
        _activationTimer.Start();
    }

    internal void PrepareHide()
    {
        ClearRowPins();
        _wasActivated = false;
        _canDismissOnDeactivate = false;
        _heldForManualRead = false;
        _activationTimer?.Stop();
        CancelPendingModalRestore();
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

    private void OnActivated(object? sender, EventArgs e)
    {
        _wasActivated = true;
        _heldForManualRead = false;
    }

    private void OnDeactivated(object? sender, EventArgs e)
    {
        var action = TrayPopupDismissalPolicy.DecideDeactivation(new TrayPopupDeactivationInput(
            _isExitRequested,
            _popup.IsVisible,
            _wasActivated,
            _canDismissOnDeactivate,
            ComponentDispatcher.IsThreadModal,
            _viewModel?.IsExplicitManualReadRunning == true,
            IsPointerButtonDown()));
        if (action == TrayPopupDeactivationAction.Hide)
        {
            _popup.HidePopup();
        }
        else if (action == TrayPopupDeactivationAction.HoldForManualRead)
        {
            _heldForManualRead = true;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_isExitRequested)
        {
            _activationTimer?.Stop();
            CancelPendingModalRestore();
            return;
        }

        e.Cancel = true;
        _popup.HidePopup();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _popup.Activated -= OnActivated;
        _popup.Deactivated -= OnDeactivated;
        _popup.Closing -= OnClosing;
        _popup.Closed -= OnClosed;
        ComponentDispatcher.EnterThreadModal -= OnEnterThreadModal;
        ComponentDispatcher.LeaveThreadModal -= OnLeaveThreadModal;
        CancelPendingModalRestore();
        if (_activationTimer is not null)
        {
            _activationTimer.Stop();
            _activationTimer.Tick -= OnActivationGuardTick;
            _activationTimer = null;
        }

        AttachViewModel(null);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!string.Equals(
                e.PropertyName,
                nameof(TrayPopupViewModel.IsExplicitManualReadRunning),
                StringComparison.Ordinal) ||
            _viewModel is null ||
            _viewModel.IsExplicitManualReadRunning)
        {
            return;
        }

        if (TrayPopupDismissalPolicy.ShouldHideAfterManualRead(
                _heldForManualRead,
                _isExitRequested,
                _popup.IsVisible,
                _popup.IsActive,
                ComponentDispatcher.IsThreadModal))
        {
            _popup.HidePopup();
        }
    }

    private void OnEnterThreadModal(object? sender, EventArgs e) => CancelPendingModalRestore();

    private void OnLeaveThreadModal(object? sender, EventArgs e)
    {
        if (!TrayPopupDismissalPolicy.ShouldScheduleModalRestore(_isExitRequested, _popup.IsVisible))
        {
            CancelPendingModalRestore();
            return;
        }

        CancelPendingModalRestore();
        _pendingModalRestore = _popup.Dispatcher.BeginInvoke(
            DispatcherPriority.Normal,
            new Action(RestoreAfterModalClose));
    }

    private void RestoreAfterModalClose()
    {
        _pendingModalRestore = null;
        if (!TrayPopupDismissalPolicy.ShouldRestoreAfterModalClose(
                _isExitRequested,
                _popup.IsVisible,
                ComponentDispatcher.IsThreadModal))
        {
            return;
        }

        if (!_popup.IsActive)
        {
            _popup.Activate();
        }

        if (TrayPopupDismissalPolicy.ShouldHideAfterFailedModalRestore(
                _isExitRequested,
                _popup.IsVisible,
                _popup.IsActive,
                ComponentDispatcher.IsThreadModal))
        {
            _popup.HidePopup();
        }
    }

    private void CancelPendingModalRestore()
    {
        if (_pendingModalRestore is { } pending)
        {
            _pendingModalRestore = null;
            _ = pending.Abort();
        }
    }

    private void OnActivationGuardTick(object? sender, EventArgs e)
    {
        _activationTimer?.Stop();
        _canDismissOnDeactivate = true;
        if (!TrayPopupDismissalPolicy.ShouldActivateOnGuardTick(
                _popup.IsVisible,
                _popup.IsActive,
                _isExitRequested,
                ComponentDispatcher.IsThreadModal,
                _pendingModalRestore is not null,
                _heldForManualRead))
        {
            return;
        }

        _popup.Activate();
        var outcome = TrayPopupDismissalPolicy.DecideAfterGuardActivationAttempt(
            _popup.IsVisible,
            _popup.IsActive,
            _isExitRequested,
            ComponentDispatcher.IsThreadModal,
            _viewModel?.IsExplicitManualReadRunning == true);
        if (outcome == TrayPopupDeactivationAction.Hide)
        {
            _popup.HidePopup();
        }
        else if (outcome == TrayPopupDeactivationAction.HoldForManualRead)
        {
            _heldForManualRead = true;
        }
    }
}
