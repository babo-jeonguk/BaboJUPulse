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
/// read-only watch checks the account capture and, until data arrives, classifies only the
/// saved statusLine.
/// </summary>
internal sealed class AddAccountClaudeSetupView
{
    private readonly AddAccountBody _body;
    private readonly ClaudeCodeSetupReceiptReader _receipts = new(TimeProvider.System);
    private readonly ClaudeCodeSetupWatch _watch = new();
    private ClaudeCodeSetupGuide? _guide;
    private long _session;

    internal AddAccountClaudeSetupView(AddAccountBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        _body = body;
        _body.CopySetupCommandButton.Click += OnCopyClick;
        _body.OpenSettingsButton.Click += OnOpenSettingsClick;
    }

    internal void Render(ClaudeCodeSetupPresentation? setup)
    {
        var next = setup ?? ClaudeCodeSetupPresentation.Unavailable;
        if (_guide?.Setup == next)
        {
            // An availability refresh re-renders the same account; keep the user's progress.
            return;
        }

        var session = ++_session;
        _watch.Stop();
        ClearFeedback();
        Show(new ClaudeCodeSetupGuide(next));
        _body.ClaudeSetupPanel.Visibility = Visibility.Visible;
        _body.SetupStepsPanel.Visibility = next.IsAvailable ? Visibility.Visible : Visibility.Collapsed;
        _body.SetupUnavailableText.Visibility = next.IsAvailable ? Visibility.Collapsed : Visibility.Visible;
        if (next.IsAvailable)
        {
            Watch(next, session);
        }
    }

    internal void Clear()
    {
        _watch.Stop();
        _session++;
        _guide = null;
        _body.ClaudeSetupPanel.DataContext = null;
        _body.ClaudeSetupPanel.Visibility = Visibility.Collapsed;
        _body.CopySetupCommandButton.IsEnabled = false;
        _body.OpenSettingsButton.IsEnabled = false;
        ClearFeedback();
    }

    private void Show(ClaudeCodeSetupGuide guide)
    {
        var previous = _guide;
        var textChanged = previous?.ReceiptText != guide.ReceiptText;
        var feedbackStale = previous is not null &&
            (previous.SettingsState != guide.SettingsState ||
             !string.Equals(previous.CopyText, guide.CopyText, StringComparison.Ordinal) ||
             previous.Receipt != guide.Receipt);
        _guide = guide;
        _body.ClaudeSetupPanel.DataContext = guide;
        _body.CopySetupCommandButton.IsEnabled = guide.Setup.IsAvailable && guide.CanCopy;
        _body.CopySetupCommandButton.Visibility =
            guide.SettingsState == ClaudeCodeSettingsState.CurrentCommand
                ? Visibility.Collapsed
                : Visibility.Visible;
        _body.OpenSettingsButton.IsEnabled = guide.Setup.HasSettingsFolder;
        Emphasize(
            _body.CopySetupCommandButton,
            guide.CopyStep == ClaudeCodeSetupStepState.Current &&
            guide.CanCopy &&
            guide.SettingsState != ClaudeCodeSettingsState.Unreadable);
        Emphasize(
            _body.OpenSettingsButton,
            guide.Setup.HasSettingsFolder &&
            (guide.SettingsState is ClaudeCodeSettingsState.Invalid or ClaudeCodeSettingsState.Unreadable ||
             (guide.PasteStep == ClaudeCodeSetupStepState.Current && !guide.IsOpened)));
        if (feedbackStale)
        {
            ClearFeedback();
        }

        if (textChanged)
        {
            SettingsDialogAnnouncer.Announce(_body.SetupReceiptText, guide.ReceiptText);
        }
    }

    // Only the next button is primary, so color alone shows what to do next.
    private static void Emphasize(Button button, bool isNext) =>
        button.SetResourceReference(
            FrameworkElement.StyleProperty,
            isNext ? "SettingsPrimaryButton" : "SettingsStandardButton");

    private void Watch(ClaudeCodeSetupPresentation setup, long session)
    {
        Func<ClaudeCodeSettingsState>? inspect = setup.HasSettingsFolder
            ? () => ClaudeCodeSettingsInspector.Inspect(setup.SettingsPath, setup.Command)
            : null;
        _ = _watch.StartAsync(
            () => _receipts.Read(setup.CaptureGeneration, setup.CaptureContext),
            inspect,
            sample => _ = _body.Dispatcher.InvokeAsync(() => ShowSample(setup, session, sample)),
            TimeProvider.System);
    }

    private void ShowSample(
        ClaudeCodeSetupPresentation setup,
        long session,
        ClaudeCodeSetupSample sample)
    {
        // A queued report can arrive after the setup closed, rendered again, or switched.
        if (session == _session &&
            _guide is { } guide &&
            ReferenceEquals(guide.Setup, setup))
        {
            Show(guide.WithSample(sample));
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

    private async void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if (_guide is not { Setup.IsAvailable: true, CanCopy: true } guide)
        {
            return;
        }

        var setup = guide.Setup;
        var session = _session;
        var state = setup.HasSettingsFolder ? await InspectAsync(setup) : (ClaudeCodeSettingsState?)null;
        if (session != _session ||
            _guide is not { } current ||
            !ReferenceEquals(current.Setup, setup))
        {
            return;
        }

        var updated = state is { } inspected
            ? current.WithSettingsState(inspected)
            : current;
        var outcome = ClaudeCodeSetupGuide.ClassifyReinspection(current, updated);
        if (outcome == ClaudeCodeSetupReinspectionOutcome.TextChanged)
        {
            Show(updated);
            SetFeedback(_body.OpenFeedbackText, null);
            SetFeedback(_body.CopyFeedbackText, "The file changed. Copy the new text.");
            return;
        }

        if (outcome == ClaudeCodeSetupReinspectionOutcome.ShowUpdatedState)
        {
            Show(updated);
            return;
        }

        Show(updated);
        SetFeedback(_body.OpenFeedbackText, null);
        try
        {
            Clipboard.SetText(updated.CopyText);
        }
        catch (Exception exception) when (
            exception is ExternalException or InvalidOperationException)
        {
            SetFeedback(_body.CopyFeedbackText, "Couldn't copy. Select the text and copy it.");
            return;
        }

        Show(updated.MarkCopied());
        SetFeedback(_body.CopyFeedbackText, "Copied");
    }

    private async void OnOpenSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_guide is not { Setup.HasSettingsFolder: true } guide)
        {
            return;
        }

        var setup = guide.Setup;
        var session = _session;
        var state = await InspectAsync(setup);
        if (session != _session ||
            _guide is not { } current ||
            !ReferenceEquals(current.Setup, setup))
        {
            return;
        }

        var updated = current.WithSettingsState(state);
        var outcome = ClaudeCodeSetupGuide.ClassifyReinspection(current, updated);
        Show(updated);
        if (outcome == ClaudeCodeSetupReinspectionOutcome.TextChanged)
        {
            // The user may have copied the old text by hand, so this does not depend on Copy.
            SetFeedback(_body.CopyFeedbackText, null);
            SetFeedback(_body.OpenFeedbackText, "The file changed. Copy the new text.");
            return;
        }

        if (!ClaudeSettingsEditor.TryOpen(setup.SettingsPath))
        {
            SetFeedback(_body.OpenFeedbackText, "Couldn't open it. Open this path in your editor.");
            return;
        }

        SetFeedback(_body.OpenFeedbackText, null);
        Show(updated.MarkOpened());
    }

    private static Task<ClaudeCodeSettingsState> InspectAsync(ClaudeCodeSetupPresentation setup)
    {
        return Task.Run(() => ClaudeCodeSettingsInspector.Inspect(setup.SettingsPath, setup.Command));
    }
}
