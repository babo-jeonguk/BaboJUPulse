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
    private ClaudeCodeSetupSession? _session;
    private bool _watchStarted;
    private bool _syncingLayoutChoice;

    internal AddAccountClaudeSetupView(AddAccountBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        _body = body;
        _body.CopySetupCommandButton.Click += OnCopyClick;
        _body.OpenSettingsButton.Click += OnOpenSettingsClick;
        _body.SetupLayoutEmptyFileRadio.Checked += OnLayoutChoiceChecked;
        _body.SetupLayoutHasSettingsRadio.Checked += OnLayoutChoiceChecked;
        _body.SetupLayoutHasStatusLineRadio.Checked += OnLayoutChoiceChecked;
    }

    internal void Render(ClaudeCodeSetupPresentation? setup, bool watchNow = true)
    {
        var next = setup ?? ClaudeCodeSetupPresentation.Unavailable;
        if (_guide?.Setup == next)
        {
            // An availability refresh re-renders the same account; keep the user's progress.
            return;
        }

        _watch.Stop();
        CloseSession();
        ClearFeedback();
        var session = new ClaudeCodeSetupSession(next);
        _session = session;
        _watchStarted = false;
        Show(session.Guide);
        _body.ClaudeSetupPanel.Visibility = Visibility.Visible;
        _body.SetupStepsPanel.Visibility = next.IsAvailable ? Visibility.Visible : Visibility.Collapsed;
        _body.SetupUnavailableText.Visibility = next.IsAvailable ? Visibility.Collapsed : Visibility.Visible;
        if (next.IsAvailable && watchNow)
        {
            StartWatch();
        }
    }

    internal void StartWatch()
    {
        if (_watchStarted ||
            _session is not { } session ||
            !session.Guide.Setup.IsAvailable)
        {
            return;
        }

        _watchStarted = true;
        Watch(session.Guide.Setup, session);
    }

    internal void Clear()
    {
        _watch.Stop();
        CloseSession();
        _watchStarted = false;
        _guide = null;
        _body.ClaudeSetupPanel.DataContext = null;
        _body.ClaudeSetupPanel.Visibility = Visibility.Collapsed;
        _body.CopySetupCommandButton.IsEnabled = false;
        _body.OpenSettingsButton.IsEnabled = false;
        ClearFeedback();
    }

    private void CloseSession()
    {
        _session?.Close();
        _session = null;
    }

    private void Show(ClaudeCodeSetupGuide guide)
    {
        var previous = _guide;
        var textChanged = previous?.ReceiptText != guide.ReceiptText;
        var feedbackStale = previous is not null &&
            (previous.SettingsState != guide.SettingsState ||
             previous.LayoutChoice != guide.LayoutChoice ||
             !string.Equals(previous.CopyText, guide.CopyText, StringComparison.Ordinal) ||
             previous.Receipt != guide.Receipt);
        _guide = guide;
        _body.ClaudeSetupPanel.DataContext = guide;
        _syncingLayoutChoice = true;
        try
        {
            _body.SetupLayoutEmptyFileRadio.IsChecked =
                guide.LayoutChoice == ClaudeCodeSetupLayout.EmptyFile;
            _body.SetupLayoutHasSettingsRadio.IsChecked =
                guide.LayoutChoice == ClaudeCodeSetupLayout.HasSettings;
            _body.SetupLayoutHasStatusLineRadio.IsChecked =
                guide.LayoutChoice == ClaudeCodeSetupLayout.HasStatusLine;
        }
        finally
        {
            _syncingLayoutChoice = false;
        }

        _body.CopySetupCommandButton.IsEnabled = guide.Setup.IsAvailable && guide.CanCopy;
        _body.CopySetupCommandButton.Visibility =
            guide.SettingsState == ClaudeCodeSettingsState.CurrentCommand
                ? Visibility.Collapsed
                : Visibility.Visible;
        _body.OpenSettingsButton.IsEnabled = guide.Setup.HasSettingsFolder;
        var copyIsNext = guide.CopyStep == ClaudeCodeSetupStepState.Current;
        Emphasize(_body.CopySetupCommandButton, copyIsNext);
        Emphasize(
            _body.OpenSettingsButton,
            !copyIsNext &&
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

    private void OnLayoutChoiceChecked(object sender, RoutedEventArgs e)
    {
        if (_syncingLayoutChoice || _session is not { } session)
        {
            return;
        }

        var choice = ReferenceEquals(sender, _body.SetupLayoutEmptyFileRadio)
            ? ClaudeCodeSetupLayout.EmptyFile
            : ReferenceEquals(sender, _body.SetupLayoutHasSettingsRadio)
                ? ClaudeCodeSetupLayout.HasSettings
                : ClaudeCodeSetupLayout.HasStatusLine;
        Show(session.ChooseLayout(choice));
    }

    // Only the next button is primary, so color alone shows what to do next.
    private static void Emphasize(Button button, bool isNext) =>
        button.SetResourceReference(
            FrameworkElement.StyleProperty,
            isNext ? "SettingsPrimaryButton" : "SettingsStandardButton");

    private void Watch(ClaudeCodeSetupPresentation setup, ClaudeCodeSetupSession session)
    {
        Func<ClaudeCodeSettingsState>? inspect = setup.HasSettingsFolder
            ? () => ClaudeCodeSettingsInspector.Inspect(setup.SettingsPath, setup.Command)
            : null;
        var watch = _watch.StartAsync(
            session,
            () => _receipts.Read(setup.CaptureGeneration, setup.CaptureContext),
            inspect,
            OwnerDelivery(session),
            TimeProvider.System);
        _ = ObserveWatchAsync(watch);
    }

    private Func<Action, Task> OwnerDelivery(ClaudeCodeSetupSession session) =>
        action => _body.Dispatcher.InvokeAsync(() =>
        {
            // A queued report can arrive after the setup closed, rendered again, or switched.
            if (!ReferenceEquals(session, _session))
            {
                return;
            }

            var before = session.Guide;
            action();
            var after = session.Guide;
            if (!Equals(before, after))
            {
                Show(after);
            }
        }).Task;

    private static async Task ObserveWatchAsync(Task watch)
    {
        try
        {
            await watch.ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The watch task is observed; no exception text is shown or logged.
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
        if (_guide is not { Setup.IsAvailable: true, CanCopy: true } clickGuide ||
            _session is not { } session)
        {
            return;
        }

        var click = session.BeginClick(ClaudeCodeSetupButton.Copy);
        if (click is null)
        {
            return;
        }

        ClaudeCodeSettingsState? state = null;
        if (clickGuide.Setup.HasSettingsFolder)
        {
            state = await InspectAsync(clickGuide.Setup, session);
            if (state is null || !ReferenceEquals(session, _session))
            {
                return;
            }
        }

        var effect = state is { } settingsState
            ? session.FinishClick(click, settingsState)
            : session.FinishManualClick(click);
        if (!ReferenceEquals(session, _session))
        {
            return;
        }

        RenderChanged(session);
        ApplyCopyEffect(session, effect);
    }

    private async void OnOpenSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_guide is not { Setup.HasSettingsFolder: true } clickGuide ||
            _session is not { } session)
        {
            return;
        }

        var click = session.BeginClick(ClaudeCodeSetupButton.OpenFile);
        if (click is null)
        {
            return;
        }

        var state = await InspectAsync(clickGuide.Setup, session);
        if (state is not { } settingsState || !ReferenceEquals(session, _session))
        {
            return;
        }

        var effect = session.FinishClick(click, settingsState);
        if (!ReferenceEquals(session, _session))
        {
            return;
        }

        RenderChanged(session);
        ApplyOpenEffect(session, effect);
    }

    private void RenderChanged(ClaudeCodeSetupSession session)
    {
        var guide = session.Guide;
        if (!Equals(_guide, guide))
        {
            Show(guide);
        }
    }

    private void ApplyCopyEffect(
        ClaudeCodeSetupSession session,
        ClaudeCodeSetupEffect effect)
    {
        switch (effect)
        {
            case ClaudeCodeSetupEffect.ShowChangedText:
                SetFeedback(_body.OpenFeedbackText, null);
                SetFeedback(_body.CopyFeedbackText, "The file changed. Copy the new text.");
                return;
            case ClaudeCodeSetupEffect.CopyShownText:
                SetFeedback(_body.OpenFeedbackText, null);
                try
                {
                    Clipboard.SetText(session.Guide.CopyText);
                }
                catch (Exception exception) when (
                    exception is ExternalException or InvalidOperationException)
                {
                    if (ReferenceEquals(session, _session))
                    {
                        SetFeedback(
                            _body.CopyFeedbackText,
                            "Couldn't copy. Select the text and copy it.");
                    }

                    return;
                }

                if (!ReferenceEquals(session, _session))
                {
                    return;
                }

                Show(session.MarkCopied());
                SetFeedback(_body.CopyFeedbackText, "Copied");
                return;
            default:
                return;
        }
    }

    private void ApplyOpenEffect(
        ClaudeCodeSetupSession session,
        ClaudeCodeSetupEffect effect)
    {
        switch (effect)
        {
            case ClaudeCodeSetupEffect.ShowChangedText:
                // The user may have copied the old text by hand, so this does not depend on Copy.
                SetFeedback(_body.CopyFeedbackText, null);
                SetFeedback(_body.OpenFeedbackText, "The file changed. Copy the new text.");
                return;
            case ClaudeCodeSetupEffect.OpenDeclaredFile:
                if (!ClaudeSettingsEditor.TryOpen(session.Guide.Setup.SettingsPath))
                {
                    if (ReferenceEquals(session, _session))
                    {
                        SetFeedback(
                            _body.OpenFeedbackText,
                            "Couldn't open it. Open this path in your editor.");
                    }

                    return;
                }

                if (!ReferenceEquals(session, _session))
                {
                    return;
                }

                SetFeedback(_body.OpenFeedbackText, null);
                Show(session.MarkOpened());
                return;
            default:
                return;
        }
    }

    private static Task<ClaudeCodeSettingsState?> InspectAsync(
        ClaudeCodeSetupPresentation setup,
        ClaudeCodeSetupSession session)
    {
        return Task.Run(() => session.IsClosed
            ? (ClaudeCodeSettingsState?)null
            : ClaudeCodeSettingsInspector.Inspect(setup.SettingsPath, setup.Command));
    }
}
