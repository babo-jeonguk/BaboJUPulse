using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// In-window Claude Code setup presentation. Copy copies only this account's exact
/// forwarding command template on explicit action; clipboard denial leaves the
/// selectable text in place and reports manual-copy guidance without rolling back.
/// </summary>
internal sealed class AddAccountClaudeSetupView
{
    private readonly StackPanel _panel;
    private readonly StackPanel _commandPanel;
    private readonly TextBlock _contextNotice;
    private readonly TextBlock _unavailableText;
    private readonly TextBlock _templateLabel;
    private readonly TextBox _commandTextBox;
    private readonly Button _copyButton;
    private readonly TextBlock _placeholderExplanation;
    private readonly TextBlock _instructions;
    private readonly TextBlock _copyFeedback;
    private ClaudeCodeSetupPresentation? _current;

    internal AddAccountClaudeSetupView(
        StackPanel panel,
        StackPanel commandPanel,
        TextBlock contextNotice,
        TextBlock unavailableText,
        TextBlock templateLabel,
        TextBox commandTextBox,
        Button copyButton,
        TextBlock placeholderExplanation,
        TextBlock instructions,
        TextBlock copyFeedback)
    {
        ArgumentNullException.ThrowIfNull(panel);
        ArgumentNullException.ThrowIfNull(commandPanel);
        ArgumentNullException.ThrowIfNull(contextNotice);
        ArgumentNullException.ThrowIfNull(unavailableText);
        ArgumentNullException.ThrowIfNull(templateLabel);
        ArgumentNullException.ThrowIfNull(commandTextBox);
        ArgumentNullException.ThrowIfNull(copyButton);
        ArgumentNullException.ThrowIfNull(placeholderExplanation);
        ArgumentNullException.ThrowIfNull(instructions);
        ArgumentNullException.ThrowIfNull(copyFeedback);
        _panel = panel;
        _commandPanel = commandPanel;
        _contextNotice = contextNotice;
        _unavailableText = unavailableText;
        _templateLabel = templateLabel;
        _commandTextBox = commandTextBox;
        _copyButton = copyButton;
        _placeholderExplanation = placeholderExplanation;
        _instructions = instructions;
        _copyFeedback = copyFeedback;
        _copyButton.Click += OnCopyClick;
    }

    internal void Render(ClaudeCodeSetupPresentation? setup)
    {
        _current = setup ?? ClaudeCodeSetupPresentation.Unavailable;
        _panel.Visibility = Visibility.Visible;
        _contextNotice.Text = _current.ContextNotice;
        _commandPanel.Visibility = Visibility.Visible;
        if (_current.IsAvailable)
        {
            _unavailableText.Visibility = Visibility.Collapsed;
            _unavailableText.Text = string.Empty;
            _templateLabel.Visibility = Visibility.Visible;
            _commandTextBox.Visibility = Visibility.Visible;
            _commandTextBox.Text = _current.CommandTemplate;
            _copyButton.IsEnabled = true;
            _placeholderExplanation.Visibility = Visibility.Visible;
            _placeholderExplanation.Text = _current.PlaceholderExplanation;
            _instructions.Visibility = Visibility.Visible;
            _instructions.Text = _current.InstallInstructions;
            _copyFeedback.Text = string.Empty;
            _copyFeedback.Visibility = Visibility.Collapsed;
            return;
        }

        _unavailableText.Text = _current.UnavailableMessage;
        _unavailableText.Visibility = Visibility.Visible;
        _templateLabel.Visibility = Visibility.Collapsed;
        _commandTextBox.Visibility = Visibility.Collapsed;
        _commandTextBox.Text = string.Empty;
        _copyButton.IsEnabled = false;
        _placeholderExplanation.Text = string.Empty;
        _placeholderExplanation.Visibility = Visibility.Collapsed;
        _instructions.Text = string.Empty;
        _instructions.Visibility = Visibility.Collapsed;
        _copyFeedback.Text = string.Empty;
        _copyFeedback.Visibility = Visibility.Collapsed;
    }

    internal void Clear()
    {
        _current = null;
        _panel.Visibility = Visibility.Collapsed;
        _commandPanel.Visibility = Visibility.Visible;
        _contextNotice.Text = string.Empty;
        _unavailableText.Text = string.Empty;
        _unavailableText.Visibility = Visibility.Collapsed;
        _templateLabel.Visibility = Visibility.Visible;
        _commandTextBox.Visibility = Visibility.Visible;
        _commandTextBox.Text = string.Empty;
        _copyButton.IsEnabled = false;
        _placeholderExplanation.Text = string.Empty;
        _placeholderExplanation.Visibility = Visibility.Visible;
        _instructions.Text = string.Empty;
        _instructions.Visibility = Visibility.Visible;
        _copyFeedback.Text = string.Empty;
        _copyFeedback.Visibility = Visibility.Collapsed;
    }

    private void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (_current is not { IsAvailable: true, CommandTemplate.Length: > 0 } setup)
        {
            return;
        }

        try
        {
            Clipboard.SetText(setup.CommandTemplate);
            _copyFeedback.Text = "Copied forwarding command.";
        }
        catch (Exception exception) when (
            exception is ExternalException or InvalidOperationException)
        {
            _copyFeedback.Text = "Couldn't copy. Select and copy the command manually.";
        }

        _copyFeedback.Visibility = Visibility.Visible;
        SettingsDialogAnnouncer.Announce(_copyFeedback, _copyFeedback.Text);
    }
}
