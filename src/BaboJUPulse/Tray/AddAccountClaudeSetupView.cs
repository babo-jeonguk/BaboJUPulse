using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.ClaudeCode;

namespace BaboJUPulse.Tray;

/// <summary>
/// In-window Claude Code setup steps. Copy writes exactly the text on screen and Open file
/// starts an editor, each only on an explicit click. While the steps are visible, a local
/// read-only check shows when the first status line data arrives.
/// </summary>
internal sealed class AddAccountClaudeSetupView
{
    private readonly AddAccountBody _body;
    private readonly ClaudeCodeSetupReceiptReader _receipts = new(TimeProvider.System);
    private readonly ClaudeCodeSetupWatch _watch = new();
    private ClaudeCodeSetupGuide? _guide;

    internal AddAccountClaudeSetupView(AddAccountBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        _body = body;
        _body.CopySetupCommandButton.Click += OnCopyClick;
        _body.OpenSettingsButton.Click += OnOpenSettingsClick;
        _body.HasStatusLineCheckBox.Click += OnHasStatusLineClick;
    }

    internal void Render(ClaudeCodeSetupPresentation? setup)
    {
        var next = setup ?? ClaudeCodeSetupPresentation.Unavailable;
        if (_guide?.Setup == next)
        {
            // An availability refresh re-renders the same account; keep the user's progress.
            return;
        }

        _watch.Stop();
        ClearFeedback();
        _body.HasStatusLineCheckBox.IsChecked = false;
        Show(new ClaudeCodeSetupGuide(next, HasNothingToKeep(next)));
        _body.ClaudeSetupPanel.Visibility = Visibility.Visible;
        _body.SetupStepsPanel.Visibility = next.IsAvailable ? Visibility.Visible : Visibility.Collapsed;
        _body.SetupUnavailableText.Visibility = next.IsAvailable ? Visibility.Collapsed : Visibility.Visible;
        if (next.IsAvailable)
        {
            Watch(next);
        }
    }

    internal void Clear()
    {
        _watch.Stop();
        _guide = null;
        _body.ClaudeSetupPanel.DataContext = null;
        _body.ClaudeSetupPanel.Visibility = Visibility.Collapsed;
        _body.CopySetupCommandButton.IsEnabled = false;
        _body.OpenSettingsButton.IsEnabled = false;
        ClearFeedback();
    }

    private void Show(ClaudeCodeSetupGuide guide)
    {
        var receiptChanged = _guide?.Receipt != guide.Receipt;
        _guide = guide;
        _body.ClaudeSetupPanel.DataContext = guide;
        _body.CopySetupCommandButton.IsEnabled = guide.Setup.IsAvailable;
        _body.OpenSettingsButton.IsEnabled = guide.Setup.HasSettingsFolder;
        Emphasize(_body.CopySetupCommandButton, guide.CopyStep == ClaudeCodeSetupStepState.Current);
        Emphasize(
            _body.OpenSettingsButton,
            guide.PasteStep == ClaudeCodeSetupStepState.Current && !guide.IsOpened);
        if (receiptChanged)
        {
            SettingsDialogAnnouncer.Announce(_body.SetupReceiptText, guide.ReceiptText);
        }
    }

    private static bool HasNothingToKeep(ClaudeCodeSetupPresentation setup) =>
        setup.HasSettingsFolder &&
        ClaudeCodeSettingsInspector.Inspect(setup.SettingsPath, setup.Command) is
            ClaudeCodeSettingsState.NoFile or ClaudeCodeSettingsState.EmptyObject;

    // Only the next button is primary, so color alone shows what to do next.
    private static void Emphasize(Button button, bool isNext) =>
        button.SetResourceReference(
            FrameworkElement.StyleProperty,
            isNext ? "SettingsPrimaryButton" : "SettingsStandardButton");

    private void Watch(ClaudeCodeSetupPresentation setup) =>
        _ = _watch.StartAsync(
            () => _receipts.Read(setup.CaptureGeneration, setup.CaptureContext),
            receipt => _ = _body.Dispatcher.InvokeAsync(() => ShowReceipt(setup, receipt)),
            TimeProvider.System);

    private void ShowReceipt(ClaudeCodeSetupPresentation setup, PassiveReceiptStatus receipt)
    {
        // A queued report can arrive after the setup closed or moved to another account.
        if (_guide is { } guide && ReferenceEquals(guide.Setup, setup) && guide.Receipt != receipt)
        {
            Show(guide.WithReceipt(receipt));
        }
    }

    private void ClearFeedback()
    {
        SetFeedback(_body.CopyFeedbackText, null);
        SetFeedback(_body.OpenFeedbackText, null);
    }

    private static void SetFeedback(TextBlock target, string? message)
    {
        target.Text = message ?? string.Empty;
        target.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
        SettingsDialogAnnouncer.Announce(target, message);
    }

    private void OnHasStatusLineClick(object sender, RoutedEventArgs e)
    {
        if (_guide is { } guide)
        {
            ClearFeedback();
            Show(guide.WithStatusLine(_body.HasStatusLineCheckBox.IsChecked == true));
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if (_guide is not { Setup.IsAvailable: true } guide)
        {
            return;
        }

        // The file can change while the steps are open, so the text is chosen again here.
        guide = guide.WithSettingsFile(HasNothingToKeep(guide.Setup));
        Show(guide);
        SetFeedback(_body.OpenFeedbackText, null);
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

    private void OnOpenSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_guide is not { Setup.HasSettingsFolder: true } guide)
        {
            return;
        }

        // After the first opening, a longer file is most likely the user's own paste.
        var current = guide.IsOpened ? guide : guide.WithSettingsFile(HasNothingToKeep(guide.Setup));
        if (current.CopyText != guide.CopyText)
        {
            // The user may have copied the old text by hand, so this does not depend on Copy.
            Show(current);
            SetFeedback(_body.CopyFeedbackText, null);
            SetFeedback(_body.OpenFeedbackText, "The file changed. Copy the new text.");
            return;
        }

        if (!ClaudeSettingsEditor.TryOpen(guide.Setup.SettingsPath))
        {
            SetFeedback(_body.OpenFeedbackText, "Couldn't open it. Open this path in your editor.");
            return;
        }

        SetFeedback(_body.OpenFeedbackText, null);
        Show(current.MarkOpened());
    }
}
