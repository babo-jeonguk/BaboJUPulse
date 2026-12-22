using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation;
using Microsoft.Win32;

namespace BaboJUPulse.Tray;

/// <summary>
/// In-window Claude Code setup steps. Choosing the helper only names its path. Copy writes
/// exactly the text on screen, only on an explicit click; clipboard denial leaves that text
/// selectable without rolling back the enrollment.
/// </summary>
internal sealed class AddAccountClaudeSetupView
{
    private const string HelperRejectedMessage =
        "Choose " + ClaudeCodeSetupGuide.HelperFileName + " in a local folder without $, `, or curly double quotes in its path.";

    private readonly AddAccountBody _body;
    private ClaudeCodeSetupGuide? _guide;

    internal AddAccountClaudeSetupView(AddAccountBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        _body = body;
        _body.BrowseSetupHelperButton.Click += OnBrowseHelperClick;
        _body.CopySetupCommandButton.Click += OnCopyClick;
        _body.NewStatusLineOption.Checked += OnStatusLineOptionChecked;
        _body.ExistingStatusLineOption.Checked += OnStatusLineOptionChecked;
    }

    internal void Render(ClaudeCodeSetupPresentation? setup)
    {
        var next = setup ?? ClaudeCodeSetupPresentation.Unavailable;
        if (_guide?.Setup == next)
        {
            // An availability refresh re-renders the same account; keep the user's progress.
            return;
        }

        Show(new ClaudeCodeSetupGuide(next));
        _body.NewStatusLineOption.IsChecked = true;
        _body.ClaudeSetupPanel.Visibility = Visibility.Visible;
        _body.SetupStepsPanel.Visibility = next.IsAvailable ? Visibility.Visible : Visibility.Collapsed;
        _body.SetupUnavailableText.Visibility = next.IsAvailable ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void Clear()
    {
        _guide = null;
        _body.ClaudeSetupPanel.DataContext = null;
        _body.ClaudeSetupPanel.Visibility = Visibility.Collapsed;
        _body.CopySetupCommandButton.IsEnabled = false;
        ClearFeedback();
    }

    private void Show(ClaudeCodeSetupGuide guide)
    {
        _guide = guide;
        _body.ClaudeSetupPanel.DataContext = guide;
        _body.CopySetupCommandButton.IsEnabled = guide.CanCopy;
        Emphasize(_body.BrowseSetupHelperButton, guide.HelperStep);
        Emphasize(_body.CopySetupCommandButton, guide.CopyStep);
        ClearFeedback();
    }

    // Only the current step's button is primary, so color alone shows what to do next.
    private static void Emphasize(Button button, ClaudeCodeSetupStepState step) =>
        button.SetResourceReference(
            FrameworkElement.StyleProperty,
            step == ClaudeCodeSetupStepState.Current ? "SettingsPrimaryButton" : "SettingsStandardButton");

    private void ClearFeedback()
    {
        SetFeedback(_body.SetupHelperFeedbackText, null);
        SetFeedback(_body.CopyFeedbackText, null);
    }

    private static void SetFeedback(TextBlock target, string? message)
    {
        target.Text = message ?? string.Empty;
        target.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        SettingsDialogAnnouncer.Announce(target, message);
    }

    private void OnStatusLineOptionChecked(object sender, RoutedEventArgs e)
    {
        if (_guide is { } guide)
        {
            Show(guide.SelectExistingStatusLine(_body.ExistingStatusLineOption.IsChecked == true));
        }
    }

    private void OnBrowseHelperClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose the status line helper",
            CheckFileExists = true,
            CheckPathExists = true,
            Filter = $"{ClaudeCodeSetupGuide.HelperFileName}|{ClaudeCodeSetupGuide.HelperFileName}",
            Multiselect = false,
        };

        // The setup can close while the picker is open, so read the guide afterwards.
        if (dialog.ShowDialog(Window.GetWindow(_body)) != true || _guide is not { } guide)
        {
            return;
        }

        if (guide.SelectHelper(dialog.FileName) is { } selected)
        {
            Show(selected);
            _ = _body.CopySetupCommandButton.Focus();
            return;
        }

        SetFeedback(_body.SetupHelperFeedbackText, HelperRejectedMessage);
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if (_guide is not { CanCopy: true } guide)
        {
            return;
        }

        try
        {
            Clipboard.SetText(guide.CopyText);
        }
        catch (Exception exception) when (
            exception is ExternalException or InvalidOperationException)
        {
            SetFeedback(_body.CopyFeedbackText, "Couldn't copy. Select the text and copy it.");
            return;
        }

        Show(guide.MarkCopied());
        SetFeedback(_body.CopyFeedbackText, "Copied");
    }
}
