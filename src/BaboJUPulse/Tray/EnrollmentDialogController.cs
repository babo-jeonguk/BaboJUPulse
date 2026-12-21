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
    private readonly Window _window;
    private readonly EnrollmentDialogChrome _chrome;
    private readonly bool _isRebind;
    private readonly bool _allowBack;
    private readonly Func<bool> _hasRequiredFields;
    private EnrollmentDiscoveryView? _discovery;
    private readonly List<TextBox> _textBoxes = [];
    private readonly List<PasswordBox> _passwordBoxes = [];
    private readonly List<CheckBox> _consentBoxes = [];
    private EnrollmentExit _exit = EnrollmentExit.Cancel;
    private bool _hasError;
    private bool _detached;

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
        _window = controls.Window;
        _isRebind = isRebind;
        _allowBack = allowBack;
        _hasRequiredFields = hasRequiredFields;
        _controls.BackButton.Visibility = allowBack ? Visibility.Visible : Visibility.Collapsed;
        _window.Closed += OnWindowClosed;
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

    internal void AttachCodexDiscovery(
        Window window,
        TextBox targetTextBox,
        FrameworkElement candidatePanel,
        ComboBox candidateComboBox,
        CheckBox consentCheckBox,
        bool enableDiscovery) =>
        _discovery = EnrollmentDiscoveryView.ForCodex(
            window,
            targetTextBox,
            candidatePanel,
            candidateComboBox,
            consentCheckBox,
            enableDiscovery);

    internal void AttachClaudeCodeDiscovery(
        Window window,
        TextBox targetTextBox,
        FrameworkElement candidatePanel,
        ComboBox candidateComboBox,
        CheckBox consentCheckBox,
        bool enableDiscovery) =>
        _discovery = EnrollmentDiscoveryView.ForClaudeCode(
            window,
            targetTextBox,
            candidatePanel,
            candidateComboBox,
            consentCheckBox,
            enableDiscovery);

    internal void AttachAntigravityDiscovery(
        Window window,
        TextBox targetTextBox,
        FrameworkElement candidatePanel,
        ComboBox candidateComboBox,
        CheckBox consentCheckBox,
        bool enableDiscovery) =>
        _discovery = EnrollmentDiscoveryView.ForAntigravity(
            window,
            targetTextBox,
            candidatePanel,
            candidateComboBox,
            consentCheckBox,
            enableDiscovery);

    internal void SetDiscoveryTargetFromBrowse(string? path) =>
        _discovery?.SetTargetFromBrowse(path);

    internal void TrackCodexHomeConsentChange(TextBox homeTextBox) =>
        _discovery?.TrackOptionalConsentField(homeTextBox);

    internal void PrepareForShow()
    {
        _exit = EnrollmentExit.Cancel;
        ClearError();
        UpdateFooterState();
        _discovery?.PrepareForShow();
    }

    internal void AttachText(TextBox textBox)
    {
        ArgumentNullException.ThrowIfNull(textBox);
        if (_detached || _textBoxes.Contains(textBox))
        {
            return;
        }

        _textBoxes.Add(textBox);
        textBox.TextChanged += OnTextChanged;
    }

    internal void AttachPassword(PasswordBox passwordBox)
    {
        ArgumentNullException.ThrowIfNull(passwordBox);
        if (_detached || _passwordBoxes.Contains(passwordBox))
        {
            return;
        }

        _passwordBoxes.Add(passwordBox);
        passwordBox.PasswordChanged += OnPasswordChanged;
    }

    internal void AttachConsent(CheckBox checkBox)
    {
        ArgumentNullException.ThrowIfNull(checkBox);
        if (_detached || _consentBoxes.Contains(checkBox))
        {
            return;
        }

        _consentBoxes.Add(checkBox);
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
        _discovery?.CancelDiscovery();
        _exit = EnrollmentExit.Confirm;
        _controls.Window.DialogResult = true;
    }

    internal void Back()
    {
        if (!_allowBack)
        {
            return;
        }

        _discovery?.CancelDiscovery();
        ClearError();
        UpdateFooterState();
        _exit = EnrollmentExit.Back;
        _controls.Window.Hide();
    }

    internal void Cancel()
    {
        _discovery?.CancelDiscovery();
        _exit = EnrollmentExit.Cancel;
        if (_controls.Window.IsVisible)
        {
            _controls.Window.DialogResult = false;
        }
    }

    internal void Detach()
    {
        if (_detached)
        {
            return;
        }

        _detached = true;
        foreach (var textBox in _textBoxes)
        {
            textBox.TextChanged -= OnTextChanged;
        }

        foreach (var passwordBox in _passwordBoxes)
        {
            passwordBox.PasswordChanged -= OnPasswordChanged;
        }

        foreach (var checkBox in _consentBoxes)
        {
            checkBox.Checked -= OnConsentChanged;
            checkBox.Unchecked -= OnConsentChanged;
        }

        _textBoxes.Clear();
        _passwordBoxes.Clear();
        _consentBoxes.Clear();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        _discovery?.CancelDiscovery();
        _discovery = null;
        _window.Closed -= OnWindowClosed;
        Detach();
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
