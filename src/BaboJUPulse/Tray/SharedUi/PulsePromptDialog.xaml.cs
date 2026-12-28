using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace BaboJUPulse.Tray.SharedUi;

/// <summary>
/// One owned, tray-themed confirmation or notice. Confirmations default to and focus
/// their negative action; only the explicit affirmative click sets DialogResult true.
/// Notices use a focused/default OK and never produce a decision result.
/// </summary>
public partial class PulsePromptDialog : Window
{
    private readonly bool _isDecision;

    internal PulsePromptDialog(
        PulsePromptMessage message,
        string? affirmativeText,
        string? negativeText)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (affirmativeText is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(affirmativeText);
        }

        if (negativeText is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(negativeText);
        }

        if ((affirmativeText is null) != (negativeText is null))
        {
            throw new ArgumentException("Prompt decision actions must be supplied together.");
        }

        InitializeComponent();
        _isDecision = affirmativeText is not null;
        DialogWorkArea.AttachCentered(this);
        DialogFocusCues.Attach(this);
        ApplyMessage(message, affirmativeText, negativeText);
        Loaded += OnLoaded;
        PreviewKeyDown += OnPreviewKeyDown;
        HeaderBar.MouseLeftButtonDown += OnHeaderBarMouseLeftButtonDown;
    }

    internal bool FocusDefaultAction() =>
        _isDecision ? CancelButton.Focus() : OkButton.Focus();

    private void ApplyMessage(
        PulsePromptMessage message,
        string? affirmativeText,
        string? negativeText)
    {
        AutomationProperties.SetName(this, message.Heading);
        HeadingText.Text = message.Heading;
        BodyText.Text = message.Body;
        PulsePromptVisuals.ApplyEffects(this, message, BodyText, CaptionText, EffectsList);
        PulsePromptVisuals.ApplyTone(this, ToneText, ToneIcon, message.Tone);

        if (affirmativeText is not null && negativeText is not null)
        {
            ConfirmButton.Content = affirmativeText;
            AutomationProperties.SetName(ConfirmButton, affirmativeText);
            CancelButton.Content = negativeText;
            AutomationProperties.SetName(CancelButton, negativeText);
            ConfirmButton.Visibility = Visibility.Visible;
            CancelButton.Visibility = Visibility.Visible;
            OkButton.Visibility = Visibility.Collapsed;
            OkButton.IsDefault = false;
            OkButton.IsCancel = false;
            CancelButton.IsDefault = true;
            CancelButton.IsCancel = true;
            ConfigureCloseButton("Close prompt without continuing");
            return;
        }

        ConfirmButton.Visibility = Visibility.Collapsed;
        CancelButton.Visibility = Visibility.Collapsed;
        OkButton.Visibility = Visibility.Visible;
        CancelButton.IsDefault = false;
        CancelButton.IsCancel = false;
        OkButton.IsDefault = true;
        OkButton.IsCancel = true;
        ConfigureCloseButton("Close message");
    }

    private void ConfigureCloseButton(string accessibleName) =>
        PulsePromptVisuals.ConfigureCloseButton(this, CloseButton, accessibleName);

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        DialogFocusCues.SuppressForProgrammaticFocus(this);
        _ = FocusDefaultAction();
    }

    private void OnHeaderBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ClickCount != 1)
        {
            return;
        }

        if (DialogVisualTree.FindAncestor<Button>(e.OriginalSource as DependencyObject) is not null)
        {
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
        {
            return;
        }

        e.Handled = true;
        if (e.IsRepeat)
        {
            return;
        }

        Decline();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Decline();

    private void OnCancelClick(object sender, RoutedEventArgs e) => Decline();

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        if (_isDecision)
        {
            return;
        }

        Close();
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        if (!_isDecision)
        {
            return;
        }

        DialogResult = true;
    }

    private void Decline()
    {
        if (_isDecision)
        {
            DialogResult = false;
            return;
        }

        Close();
    }
}
