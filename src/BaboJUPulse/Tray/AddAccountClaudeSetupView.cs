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
    private readonly StackPanel _availableBeforeCopy;
    private readonly StackPanel _availableAfterCopy;
    private readonly TextBlock _unavailableText;
    private readonly Button _copyButton;
    private readonly TextBlock _copyFeedback;
    private ClaudeCodeSetupPresentation? _current;

    internal AddAccountClaudeSetupView(
        StackPanel panel,
        StackPanel availableBeforeCopy,
        StackPanel availableAfterCopy,
        TextBlock unavailableText,
        Button copyButton,
        TextBlock copyFeedback)
    {
        ArgumentNullException.ThrowIfNull(panel);
        ArgumentNullException.ThrowIfNull(availableBeforeCopy);
        ArgumentNullException.ThrowIfNull(availableAfterCopy);
        ArgumentNullException.ThrowIfNull(unavailableText);
        ArgumentNullException.ThrowIfNull(copyButton);
        ArgumentNullException.ThrowIfNull(copyFeedback);
        _panel = panel;
        _availableBeforeCopy = availableBeforeCopy;
        _availableAfterCopy = availableAfterCopy;
        _unavailableText = unavailableText;
        _copyButton = copyButton;
        _copyFeedback = copyFeedback;
        _copyButton.Click += OnCopyClick;
    }

    internal void Render(ClaudeCodeSetupPresentation? setup)
    {
        _current = setup ?? ClaudeCodeSetupPresentation.Unavailable;
        _panel.DataContext = _current;
        _panel.Visibility = Visibility.Visible;
        _copyFeedback.Text = string.Empty;
        _copyFeedback.Visibility = Visibility.Collapsed;
        if (_current.IsAvailable)
        {
            _unavailableText.Visibility = Visibility.Collapsed;
            _availableBeforeCopy.Visibility = Visibility.Visible;
            _availableAfterCopy.Visibility = Visibility.Visible;
            _copyButton.IsEnabled = true;
            return;
        }

        _unavailableText.Visibility = Visibility.Visible;
        _availableBeforeCopy.Visibility = Visibility.Collapsed;
        _availableAfterCopy.Visibility = Visibility.Collapsed;
        _copyButton.IsEnabled = false;
    }

    internal void Clear()
    {
        _current = null;
        _panel.DataContext = null;
        _panel.Visibility = Visibility.Collapsed;
        _unavailableText.Visibility = Visibility.Collapsed;
        _availableBeforeCopy.Visibility = Visibility.Visible;
        _availableAfterCopy.Visibility = Visibility.Visible;
        _copyButton.IsEnabled = false;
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
            _copyFeedback.Text = "Copied this Account's command template.";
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
