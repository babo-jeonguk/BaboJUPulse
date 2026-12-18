using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

internal sealed class EnrollmentDialogControls
{
    internal required Window Window { get; init; }

    internal required Border HeaderBar { get; init; }

    internal required Expander DetailsExpander { get; init; }

    internal required ScrollViewer DetailsScrollViewer { get; init; }

    internal required TextBlock DetailsOverflowHint { get; init; }

    internal required TextBlock ErrorTextBlock { get; init; }

    internal required TextBlock EnrollmentStatusText { get; init; }

    internal required Ellipse EnrollmentStatusDot { get; init; }

    internal required Button ConfirmButton { get; init; }

    internal required Button BackButton { get; init; }

    internal required Button CloseButton { get; init; }

    internal required CheckBox ConsentCheckBox { get; init; }

    internal ToolTip? ConfirmToolTip { get; init; }
}

/// <summary>
/// Shared view wiring for the four enrollment dialogs: chrome/Details lifetime, input
/// change handling, error callout visibility and announcement, footer readiness, and
/// Back/Cancel/Confirm transitions. Enrollment validation stays in each dialog.
/// </summary>
internal sealed class EnrollmentDialogController
{
    private readonly EnrollmentDialogControls _controls;
    private readonly EnrollmentDialogChrome _chrome;
    private readonly bool _isRebind;
    private readonly bool _allowBack;
    private readonly Func<bool> _hasRequiredFields;
    private EnrollmentExit _exit = EnrollmentExit.Cancel;
    private bool _hasError;

    internal EnrollmentDialogController(
        EnrollmentDialogControls controls,
        bool isRebind,
        bool allowBack,
        Action cancel,
        Func<FrameworkElement?> focusInitial,
        Func<bool> hasRequiredFields)
    {
        ArgumentNullException.ThrowIfNull(controls);
        ArgumentNullException.ThrowIfNull(cancel);
        ArgumentNullException.ThrowIfNull(focusInitial);
        ArgumentNullException.ThrowIfNull(hasRequiredFields);

        _controls = controls;
        _isRebind = isRebind;
        _allowBack = allowBack;
        _hasRequiredFields = hasRequiredFields;
        _controls.BackButton.Visibility = allowBack ? Visibility.Visible : Visibility.Collapsed;
        _chrome = new EnrollmentDialogChrome(
            controls.Window,
            controls.HeaderBar,
            controls.DetailsExpander,
            controls.DetailsScrollViewer,
            controls.DetailsOverflowHint,
            cancel,
            focusInitial);
    }

    internal EnrollmentExit Exit => _exit;

    internal void PrepareForShow()
    {
        _exit = EnrollmentExit.Cancel;
        ClearError();
        UpdateFooterState();
    }

    internal void AttachText(TextBox textBox)
    {
        ArgumentNullException.ThrowIfNull(textBox);
        textBox.TextChanged += OnTextChanged;
    }

    internal void AttachPassword(PasswordBox passwordBox)
    {
        ArgumentNullException.ThrowIfNull(passwordBox);
        passwordBox.PasswordChanged += OnPasswordChanged;
    }

    internal void AttachConsent(CheckBox checkBox)
    {
        ArgumentNullException.ThrowIfNull(checkBox);
        checkBox.Checked += OnConsentChanged;
        checkBox.Unchecked += OnConsentChanged;
    }

    internal void SetAccessibleNames(string windowName, string closeName, string confirmName)
    {
        AutomationProperties.SetName(_controls.Window, windowName);
        AutomationProperties.SetName(_controls.CloseButton, closeName);
        AutomationProperties.SetName(_controls.ConfirmButton, confirmName);
    }

    internal void SetConfirmContent(string content, string? toolTipContent)
    {
        _controls.ConfirmButton.Content = content;
        if (_controls.ConfirmToolTip is { } toolTip && toolTipContent is not null)
        {
            toolTip.Content = toolTipContent;
        }
    }

    internal void UpdateFooterState() =>
        EnrollmentStatusPresenter.ApplyReadiness(
            _controls.EnrollmentStatusText,
            _controls.EnrollmentStatusDot,
            _controls.ConfirmButton,
            _hasError,
            _hasRequiredFields(),
            _controls.ConsentCheckBox.IsChecked == true,
            _isRebind);

    internal void ShowError(string message, UIElement focusTarget)
    {
        ArgumentNullException.ThrowIfNull(focusTarget);
        _hasError = true;
        _controls.ErrorTextBlock.Text = message;
        _controls.ErrorTextBlock.Visibility = Visibility.Visible;
        UpdateFooterState();
        SettingsDialogAnnouncer.Announce(_controls.ErrorTextBlock, message);
        _ = focusTarget.Focus();
    }

    internal void ClearError()
    {
        if (!_hasError && _controls.ErrorTextBlock.Visibility != Visibility.Visible)
        {
            return;
        }

        _hasError = false;
        _controls.ErrorTextBlock.Text = string.Empty;
        _controls.ErrorTextBlock.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(_controls.ErrorTextBlock, string.Empty);
    }

    internal void Confirm()
    {
        _exit = EnrollmentExit.Confirm;
        _controls.Window.DialogResult = true;
    }

    internal void Back()
    {
        if (!_allowBack)
        {
            return;
        }

        ClearError();
        UpdateFooterState();
        _exit = EnrollmentExit.Back;
        _controls.Window.Hide();
    }

    internal void Cancel()
    {
        _exit = EnrollmentExit.Cancel;
        if (_controls.Window.IsVisible)
        {
            _controls.Window.DialogResult = false;
        }
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) => OnInputChanged();

    private void OnPasswordChanged(object sender, RoutedEventArgs e) => OnInputChanged();

    private void OnConsentChanged(object sender, RoutedEventArgs e) => OnInputChanged();

    private void OnInputChanged()
    {
        ClearError();
        UpdateFooterState();
    }
}
