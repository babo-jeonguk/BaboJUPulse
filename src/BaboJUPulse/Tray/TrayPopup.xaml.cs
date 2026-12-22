using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

    private bool _isExitRequested;
    private bool _wasActivated;
    private bool _canDismissOnDeactivate;
    private DispatcherTimer? _activationTimer;
    private TrayPopupViewModel? _viewModel;

    internal WindowThemeHelper? ThemeHelper { get; set; }

    public TrayPopup()
    {
        InitializeComponent();
        Activated += OnActivated;
        Deactivated += OnDeactivated;
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnClosing;
        Closed += OnClosed;
        DpiChanged += OnDpiChanged;
        SizeChanged += OnSizeChanged;
        DataContextChanged += OnDataContextChanged;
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
        _wasActivated = false;
        _canDismissOnDeactivate = false;
        Show();
        UpdateLayout();
        PositionNearCursor();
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
        TrayPopupWindowStyle.ApplyToolWindow(this);
        ThemeHelper?.Attach(this, isFlyout: true);
    }

    private void OnDpiChanged(object sender, EventArgs e)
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
            return;
        }

        if (!e.IsRepeat)
        {
            TrayPopupWindowStyle.ClearFocusedRowPin(_viewModel);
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

    private void OnClosed(object? sender, EventArgs e)
    {
        TrayPopupWindowStyle.ClearRowPins(_viewModel);
        DetachViewModel();
        DataContextChanged -= OnDataContextChanged;
        SizeChanged -= OnSizeChanged;
        Closed -= OnClosed;
        _activationTimer?.Stop();
        if (_activationTimer is not null)
        {
            _activationTimer.Tick -= OnActivationGuardTick;
            _activationTimer = null;
        }
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        DetachViewModel();
        if (e.NewValue is TrayPopupViewModel viewModel)
        {
            AttachViewModel(viewModel);
        }
    }

    private void AttachViewModel(TrayPopupViewModel viewModel) => _viewModel = viewModel;

    private void DetachViewModel() => _viewModel = null;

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

        var args = new AccountActionEventArgs(row.AccountId);
        RaiseAccountAction(sender, RefreshQuotaRequested, args);
        if (args.Admitted)
        {
            TrayPopupWindowStyle.PinRow(_viewModel, row, sender);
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

    private void HidePopup()
    {
        TrayPopupWindowStyle.ClearRowPins(_viewModel);
        _wasActivated = false;
        _canDismissOnDeactivate = false;
        _activationTimer?.Stop();
        Hide();
    }

    private void StartActivationGuard()
    {
        if (_activationTimer is null)
        {
            _activationTimer = new DispatcherTimer()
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

internal static class TrayPopupWindowStyle
{
    internal static void PinRow(
        TrayPopupViewModel? viewModel,
        AccountListItemViewModel row,
        object sender)
    {
        if (viewModel is null)
        {
            return;
        }

        var owner = sender is DependencyObject source ? FindAncestor<ListBoxItem>(source) : null;
        viewModel.AccountList.PinOutcome(row.AccountId);
        _ = owner?.Focus();
    }

    internal static void ClearRowPins(TrayPopupViewModel? viewModel)
    {
        viewModel?.AccountList.ClearOutcomePins();
    }

    internal static void ClearFocusedRowPin(TrayPopupViewModel? viewModel)
    {
        if (viewModel is null ||
            Keyboard.FocusedElement is not DependencyObject focused ||
            FindAncestor<ListBoxItem>(focused)?.DataContext is not AccountListItemViewModel row ||
            !row.IsOutcomePinned)
        {
            return;
        }

        viewModel.AccountList.ClearOutcomePin(row.AccountId);
    }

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
}
