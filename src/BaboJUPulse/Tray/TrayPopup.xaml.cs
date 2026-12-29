using System.Windows;
using System.Windows.Input;
using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;
using BaboJUPulse.Tray.SharedUi;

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
        var maxBounds = WindowPositioner.Calculate(DesiredWidth, MaximumHeight);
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
                WindowPositioner.ClampPopupHeight(DesiredSize.Height, maxBounds.Height);
        }

        effectiveHeight = WindowPositioner.ClampPopupHeight(effectiveHeight, maxBounds.Height);
        var bounds = WindowPositioner.Calculate(maxBounds.Width, effectiveHeight);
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
