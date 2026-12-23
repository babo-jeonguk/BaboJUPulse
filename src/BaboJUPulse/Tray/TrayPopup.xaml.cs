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
        _windowController.Open(() =>
        {
            PositionNearCursor();
            Show();
            UpdateLayout();
            PositionNearCursor();
        });
    }

    /// <summary>
    /// Hides the popup and ends its session when exit starts, so nothing can restore, activate,
    /// or reopen it while shutdown waits. <see cref="CloseForExit"/> still closes the window.
    /// </summary>
    public void BeginExit() => _windowController.BeginExit();

    public void CloseForExit() => _windowController.Exit();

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

internal sealed class TrayPopupWindowController
{
    private readonly TrayPopup _popup;
    private readonly TrayPopupDismissalSession _session = new();
    private readonly DispatcherTimer _guardTimer;
    private long _guardTicket;
    private DispatcherOperation? _pendingRestore;
    private long _pendingRestoreTicket;
    private TrayPopupViewModel? _viewModel;

    internal TrayPopupWindowController(TrayPopup popup)
    {
        ArgumentNullException.ThrowIfNull(popup);
        _popup = popup;
        _guardTimer = new DispatcherTimer(DispatcherPriority.Normal, popup.Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(400),
        };
        _guardTimer.Tick += OnGuardTimerTick;
        popup.Activated += OnActivated;
        popup.Deactivated += OnDeactivated;
        popup.Closing += OnClosing;
        popup.Closed += OnClosed;
        ComponentDispatcher.EnterThreadModal += OnEnterThreadModal;
        ComponentDispatcher.LeaveThreadModal += OnLeaveThreadModal;
    }

    internal void Open(Action showWindow)
    {
        ArgumentNullException.ThrowIfNull(showWindow);
        _ = Dispatch(PopupSignal.OpenRequested, showWindow: showWindow);
    }

    internal void BeginExit() => _ = Dispatch(PopupSignal.ExitStarted);

    internal void Exit() => _ = Dispatch(PopupSignal.ExitRequested);

    internal void Dismiss() => _ = Dispatch(PopupSignal.DismissRequested);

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

        _ = Dispatch(PopupSignal.ReadChanged);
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

    /// <summary>
    /// WPF disables the popup, shows the dialog, and only then enters the modal loop, so the
    /// popup loses activation before <see cref="ComponentDispatcher.IsThreadModal"/> is set.
    /// </summary>
    private bool IsOwnModalOpen()
    {
        var handle = new WindowInteropHelper(_popup).Handle;
        return ComponentDispatcher.IsThreadModal ||
            (handle != IntPtr.Zero && !NativeMethods.IsWindowEnabled(handle));
    }

    private PopupFacts CurrentFacts(bool pointerDown = false) =>
        new(
            _popup.IsActive,
            IsOwnModalOpen(),
            _viewModel?.IsExplicitManualReadRunning == true,
            pointerDown);

    private PopupEffect Dispatch(
        PopupSignal signal,
        long ticket = 0,
        bool pointerDown = false,
        Action? showWindow = null)
    {
        var effect = _session.Step(signal, CurrentFacts(pointerDown), ticket);
        ReconcileWork();
        PerformEffect(effect, showWindow);
        ReconcileWork();
        return effect;
    }

    private void PerformEffect(PopupEffect effect, Action? showWindow)
    {
        switch (effect.Kind)
        {
            case PopupEffectKind.None:
                return;
            case PopupEffectKind.Show:
                if (!_popup.IsVisible)
                {
                    if (showWindow is null)
                    {
                        return;
                    }

                    showWindow();
                }

                if (!_popup.IsVisible)
                {
                    return;
                }

                _ = Dispatch(PopupSignal.Shown, ticket: effect.Ticket);
                FocusCloseButtonIfActive();
                return;
            case PopupEffectKind.Hide:
                ClearRowPins();
                if (_popup.IsVisible)
                {
                    _popup.Hide();
                }

                _ = Dispatch(PopupSignal.Hidden);
                return;
            case PopupEffectKind.ActivateInitial:
            case PopupEffectKind.ActivateGuard:
            case PopupEffectKind.ActivateRestore:
            case PopupEffectKind.ActivateByUser:
                PerformActivation(effect.Ticket);
                return;
            case PopupEffectKind.CloseForExit:
                _popup.Close();
                return;
            default:
                return;
        }
    }

    private void PerformActivation(long ticket)
    {
        if (_popup.IsVisible && !_popup.IsActive)
        {
            _popup.Activate();
        }

        _ = Dispatch(PopupSignal.ActivationFinished, ticket: ticket);
    }

    private void FocusCloseButtonIfActive()
    {
        if (_popup.IsVisible &&
            _popup.IsActive &&
            !IsOwnModalOpen() &&
            !_session.IsExiting)
        {
            _ = _popup.CloseButton.Focus();
        }
    }

    private void ReconcileWork()
    {
        var work = _session.PendingWork;
        if (work.Kind == PopupWorkKind.OpeningGuard)
        {
            if (_guardTicket != work.Ticket || !_guardTimer.IsEnabled)
            {
                _guardTimer.Stop();
                _guardTicket = work.Ticket;
                _guardTimer.Start();
            }
        }
        else
        {
            if (_guardTimer.IsEnabled)
            {
                _guardTimer.Stop();
            }

            _guardTicket = 0;
        }

        if (work.Kind == PopupWorkKind.DeferredRestore)
        {
            if (_pendingRestoreTicket != work.Ticket || _pendingRestore is null)
            {
                AbortPendingRestore();
                _pendingRestoreTicket = work.Ticket;
                _pendingRestore = _popup.Dispatcher.BeginInvoke(
                    DispatcherPriority.Normal,
                    new Action(() => RunRestoreDue(work.Ticket)));
            }
        }
        else
        {
            AbortPendingRestore();
        }
    }

    private void AbortPendingRestore()
    {
        if (_pendingRestore is { } pending)
        {
            _pendingRestore = null;
            _ = pending.Abort();
        }

        _pendingRestoreTicket = 0;
    }

    private void RunRestoreDue(long ticket)
    {
        _pendingRestore = null;
        _pendingRestoreTicket = 0;
        var ownsRestore = _session.PendingWork is
        {
            Kind: PopupWorkKind.DeferredRestore,
        } work && work.Ticket == ticket;
        _ = Dispatch(PopupSignal.RestoreDue, ticket);
        if (ownsRestore)
        {
            RestoreFocusIfNeeded();
        }
    }

    private void RestoreFocusIfNeeded()
    {
        if (_popup.IsVisible &&
            _popup.IsActive &&
            !IsOwnModalOpen() &&
            !_session.IsExiting &&
            !_popup.IsKeyboardFocusWithin)
        {
            _ = _popup.Focus();
        }
    }

    private void OnGuardTimerTick(object? sender, EventArgs e)
    {
        _guardTimer.Stop();
        var ticket = _guardTicket;
        _guardTicket = 0;
        if (ticket != 0)
        {
            _ = Dispatch(PopupSignal.GuardElapsed, ticket);
        }
    }

    private void OnActivated(object? sender, EventArgs e) =>
        _ = Dispatch(PopupSignal.Activated);

    private void OnDeactivated(object? sender, EventArgs e) =>
        _ = Dispatch(PopupSignal.Deactivated, pointerDown: IsPointerButtonDown());

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_session.IsExiting)
        {
            return;
        }

        e.Cancel = true;
        _ = Dispatch(PopupSignal.DismissRequested);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _popup.Activated -= OnActivated;
        _popup.Deactivated -= OnDeactivated;
        _popup.Closing -= OnClosing;
        _popup.Closed -= OnClosed;
        ComponentDispatcher.EnterThreadModal -= OnEnterThreadModal;
        ComponentDispatcher.LeaveThreadModal -= OnLeaveThreadModal;
        _guardTimer.Stop();
        _guardTimer.Tick -= OnGuardTimerTick;
        _guardTicket = 0;
        AbortPendingRestore();
        _ = Dispatch(PopupSignal.Closed);
        AttachViewModel(null);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(
                e.PropertyName,
                nameof(TrayPopupViewModel.IsExplicitManualReadRunning),
                StringComparison.Ordinal))
        {
            _ = Dispatch(PopupSignal.ReadChanged);
        }
    }

    private void OnEnterThreadModal(object? sender, EventArgs e) =>
        _ = Dispatch(PopupSignal.ModalEntered);

    private void OnLeaveThreadModal(object? sender, EventArgs e) =>
        _ = Dispatch(PopupSignal.ModalLeft);
}
