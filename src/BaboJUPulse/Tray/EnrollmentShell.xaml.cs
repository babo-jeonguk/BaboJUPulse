using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace BaboJUPulse.Tray;

/// <summary>
/// Shared single-column shell for Add account and standalone enrollment windows. It
/// owns the tray-themed header, scrolling body, validation/feedback callouts, one
/// collapsed Details disclosure, compact footer status/actions, and window chrome.
/// </summary>
internal sealed partial class EnrollmentShell : UserControl, IEnrollmentFeedback
{
    private EnrollmentDialogChrome? _chrome;
    private bool _hasError;
    private string? _lastFeedback;

    public EnrollmentShell()
    {
        InitializeComponent();
    }

    internal event EventHandler? CloseRequested;

    internal event EventHandler? CancelRequested;

    internal event EventHandler? ConfirmRequested;

    internal event EventHandler? DoneRequested;

    internal bool HasError => _hasError;

    internal EnrollmentDialogChrome? Chrome => _chrome;

    internal void SetBody(object? content) => BodyHost.Content = content;

    internal void Attach(Window window, Func<FrameworkElement?> focusInitial)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(focusInitial);
        if (_chrome is not null)
        {
            return;
        }

        _chrome = new EnrollmentDialogChrome(
            window,
            HeaderBar,
            DetailsExpander,
            DetailsScrollViewer,
            DetailsOverflowHint,
            () => CancelRequested?.Invoke(this, EventArgs.Empty),
            focusInitial);
    }

    internal void ShowFeedback(string? message)
    {
        var next = string.IsNullOrWhiteSpace(message) ? null : message;
        if (string.Equals(_lastFeedback, next, StringComparison.Ordinal))
        {
            return;
        }

        _lastFeedback = next;
        if (next is null)
        {
            FeedbackTextBlock.Text = string.Empty;
            FeedbackCard.Visibility = Visibility.Collapsed;
            return;
        }

        FeedbackTextBlock.Text = next;
        FeedbackCard.Visibility = Visibility.Visible;
        SettingsDialogAnnouncer.Announce(FeedbackTextBlock, next);
    }

    public void ShowError(string message, UIElement focusTarget)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentNullException.ThrowIfNull(focusTarget);
        _hasError = true;
        ErrorTextBlock.Text = message;
        ErrorTextBlock.Visibility = Visibility.Visible;
        ErrorCallout.Visibility = Visibility.Visible;
        SettingsDialogAnnouncer.Announce(ErrorTextBlock, message);
        _ = focusTarget.Focus();
        if (focusTarget is FrameworkElement element)
        {
            element.BringIntoView();
        }
    }

    public void ClearError()
    {
        if (!_hasError && ErrorTextBlock.Visibility != Visibility.Visible)
        {
            return;
        }

        _hasError = false;
        ErrorTextBlock.Text = string.Empty;
        ErrorTextBlock.Visibility = Visibility.Collapsed;
        ErrorCallout.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(ErrorTextBlock, string.Empty);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);

    private void OnCancelClick(object sender, RoutedEventArgs e) =>
        CancelRequested?.Invoke(this, EventArgs.Empty);

    private void OnConfirmClick(object sender, RoutedEventArgs e) =>
        ConfirmRequested?.Invoke(this, EventArgs.Empty);

    private void OnDoneClick(object sender, RoutedEventArgs e) =>
        DoneRequested?.Invoke(this, EventArgs.Empty);
}
