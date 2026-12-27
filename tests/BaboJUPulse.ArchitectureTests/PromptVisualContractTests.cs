using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class PromptVisualContractTests
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void PulsePromptDialogUsesThemeScrollerAccessibleNamesAndSafeButtonRoles()
    {
        var xaml = ReadDialogXaml("PulsePromptDialog");
        var document = XDocument.Parse(xaml);
        var window = Assert.IsType<XElement>(document.Root);
        AssertPromptWindow(window, xaml);
        var elements = document.Descendants().ToList();
        AssertPromptHeader(elements);
        AssertPromptScroller(elements);
        AssertPromptFooter(elements);
    }

    [Fact]
    public void PulsePromptDialogOnlyExplicitAffirmativeClickConsentsAndUsesSemanticTones()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/PulsePromptDialog.xaml.cs");
        Assert.Contains("DialogWorkArea.AttachCentered(this);", source, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogWorkArea.Attach(this);", source, StringComparison.Ordinal);
        Assert.Contains("SettingsFocusCues.Attach(this);", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Clipboard", source, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", source, StringComparison.Ordinal);
        PulsePromptContractSyntax.AssertOnlyAffirmativeClickSetsTrueDecision(source);

        var onConfirm = SettingsContractSyntax.MethodText(source, "OnConfirmClick");
        AssertOrdered(onConfirm, "if (!_isDecision)", "DialogResult = true;");
        Assert.DoesNotContain("DialogResult = true", SettingsContractSyntax.MethodText(source, "OnOkClick"), StringComparison.Ordinal);
        Assert.DoesNotContain("DialogResult = true", SettingsContractSyntax.MethodText(source, "Decline"), StringComparison.Ordinal);
        Assert.DoesNotContain("DialogResult = true", SettingsContractSyntax.MethodText(source, "OnLoaded"), StringComparison.Ordinal);

        var decline = SettingsContractSyntax.MethodText(source, "Decline");
        AssertOrdered(decline, "if (_isDecision)", "DialogResult = false;");
        AssertOrdered(decline, "DialogResult = false;", "Close();");
        var onOk = SettingsContractSyntax.MethodText(source, "OnOkClick");
        Assert.Contains("if (_isDecision)", onOk, StringComparison.Ordinal);
        Assert.Contains("Close();", onOk, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogResult", onOk, StringComparison.Ordinal);

        var applyMessage = SettingsContractSyntax.MethodText(source, "ApplyMessage");
        Assert.Contains("ConfirmButton.Content = affirmativeText;", applyMessage, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(ConfirmButton, affirmativeText);", applyMessage, StringComparison.Ordinal);
        Assert.Contains("CancelButton.Content = negativeText;", applyMessage, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(CancelButton, negativeText);", applyMessage, StringComparison.Ordinal);
        Assert.Contains("CancelButton.IsDefault = true;", applyMessage, StringComparison.Ordinal);
        Assert.Contains("CancelButton.IsCancel = true;", applyMessage, StringComparison.Ordinal);
        Assert.Contains("OkButton.IsDefault = true;", applyMessage, StringComparison.Ordinal);
        Assert.Contains("OkButton.IsCancel = true;", applyMessage, StringComparison.Ordinal);
        Assert.Contains(
            "if ((affirmativeText is null) != (negativeText is null))",
            source,
            StringComparison.Ordinal);

        var escape = SettingsContractSyntax.MethodText(source, "OnPreviewKeyDown");
        Assert.Contains("if (e.Key != Key.Escape)", escape, StringComparison.Ordinal);
        AssertOrdered(escape, "e.Handled = true;", "if (e.IsRepeat)");
        AssertOrdered(escape, "if (e.IsRepeat)", "Decline();");

        var loaded = SettingsContractSyntax.MethodText(source, "OnLoaded");
        AssertOrdered(
            loaded,
            "SettingsFocusCues.SuppressForProgrammaticFocus(this);",
            "_ = FocusDefaultAction();");
        Assert.Contains(
            "_isDecision ? CancelButton.Focus() : OkButton.Focus()",
            SettingsContractSyntax.MethodText(source, "FocusDefaultAction"),
            StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(this, message.Heading);", source, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(ConfirmButton, affirmativeText);", source, StringComparison.Ordinal);
        Assert.Contains("ConfigureCloseButton(\"Close prompt without continuing\");", source, StringComparison.Ordinal);
        Assert.Contains("ConfigureCloseButton(\"Close message\");", source, StringComparison.Ordinal);

        AssertPromptVisuals();
    }

    [Fact]
    public void PulsePromptHostSerializesPromptsWithoutBlockingModalDispatchOrReopeningHiddenOwners()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/PulsePromptHost.cs");
        Assert.Contains("internal sealed class PulsePromptHost", source, StringComparison.Ordinal);
        Assert.Contains(
            "_ = ShowPrompt(owner, message, affirmativeText, negativeText, out var result);",
            source,
            StringComparison.Ordinal);
        Assert.Contains("return result == true;", source, StringComparison.Ordinal);
        Assert.Contains(
            "Confirm(owner, message, affirmativeText, \"Cancel\");",
            source,
            StringComparison.Ordinal);
        Assert.Contains(
            "EnqueuePendingNoticeLocked(owner, message);",
            source,
            StringComparison.Ordinal);
        Assert.Contains(
            "private readonly List<PendingNotice> _pendingNotices = [];",
            source,
            StringComparison.Ordinal);
        Assert.Contains(
            "_pendingNotices.Add(new PendingNotice(owner, message));",
            source,
            StringComparison.Ordinal);
        Assert.Contains("MaximumPendingNotices = 32;", source, StringComparison.Ordinal);
        Assert.Contains(
            "_ = presentation.ReportFallbackOnce(() => ReportUnpresentedNotice(message));",
            source,
            StringComparison.Ordinal);
        Assert.Contains("_stopping = true;", source, StringComparison.Ordinal);
        Assert.Contains("_pendingNotices.Clear();", source, StringComparison.Ordinal);
        Assert.Contains("DismissWithoutConsent();", source, StringComparison.Ordinal);
        Assert.Contains("owner.Closing += OnActiveOwnerClosing;", source, StringComparison.Ordinal);
        Assert.Contains("owner.Closed += OnActiveOwnerClosed;", source, StringComparison.Ordinal);
        Assert.Contains("owner.Closing -= OnActiveOwnerClosing;", source, StringComparison.Ordinal);
        Assert.Contains("owner.Closed -= OnActiveOwnerClosed;", source, StringComparison.Ordinal);
        Assert.Contains("exception is ArgumentException or", source, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException or", source, StringComparison.Ordinal);
        Assert.Contains("IOException or", source, StringComparison.Ordinal);
        Assert.Contains("ExternalException or", source, StringComparison.Ordinal);
        Assert.Contains("XamlParseException or", source, StringComparison.Ordinal);
        Assert.Contains("ResourceReferenceKeyNotFoundException", source, StringComparison.Ordinal);
        Assert.DoesNotContain("private PendingNotice? _pendingNotice;", source, StringComparison.Ordinal);

        PulsePromptContractSyntax.AssertNoLockContainsInvocation(
            source,
            "ShowDialog",
            "DismissPrompt",
            "CloseWithoutConsent");
        PulsePromptContractSyntax.AssertShowDialogRunsOutsideLocks(source);

        var showPrompt = SettingsContractSyntax.MethodText(source, "ShowPrompt");
        AssertOrdered(
            showPrompt,
            "prompt = new PulsePromptDialog(message, affirmativeText, negativeText);",
            "prompt.Owner = owner;");
        AssertOrdered(
            showPrompt,
            "prompt.Owner = owner;",
            "prompt.ContentRendered += OnContentRendered;");
        AssertOrdered(
            showPrompt,
            "prompt.ContentRendered += OnContentRendered;",
            "_attachDialogTheme(prompt);");
        AssertOrdered(showPrompt, "_attachDialogTheme(prompt);", "var result = prompt.ShowDialog();");
        AssertOrdered(
            showPrompt,
            "var result = prompt.ShowDialog();",
            "presentation.MarkCompletedNormally();");
        AssertOrdered(
            showPrompt,
            "presentation.MarkCompletedNormally();",
            "if (IsStopping() || OwnerWasLost(prompt) || !CanUseOwner(owner))");
        AssertOrdered(
            showPrompt,
            "if (IsStopping() || OwnerWasLost(prompt) || !CanUseOwner(owner))",
            "dialogResult = result;");
        Assert.Contains("return presentation;", showPrompt, StringComparison.Ordinal);
        Assert.Contains("prompt.ContentRendered -= OnContentRendered;", showPrompt, StringComparison.Ordinal);
        Assert.Contains(
            "void OnContentRendered(object? sender, EventArgs e) => presentation.MarkContentRendered();",
            showPrompt,
            StringComparison.Ordinal);
        Assert.DoesNotContain("prompt.Loaded", showPrompt, StringComparison.Ordinal);
        Assert.Contains("_activePrompt is not null", showPrompt, StringComparison.Ordinal);

        var finallyText = PulsePromptContractSyntax.GetShowPromptFinally(source);
        Assert.Contains("prompt.ContentRendered -= OnContentRendered;", finallyText, StringComparison.Ordinal);
        Assert.Contains("_activePrompt = null;", finallyText, StringComparison.Ordinal);
        Assert.Contains("CloseWithoutConsent(prompt);", finallyText, StringComparison.Ordinal);
        Assert.Contains("SchedulePendingNoticeDrain();", finallyText, StringComparison.Ordinal);
        Assert.DoesNotContain("DrainPendingNotice();", finallyText, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(showPrompt, "presentation.MarkCompletedNormally();"));

        var ownerless = SettingsContractSyntax.MethodText(source, "ShowOwnerlessNotice");
        AssertOrdered(
            ownerless,
            "prompt.ContentRendered += OnContentRendered;",
            "_attachDialogTheme(prompt);");
        AssertOrdered(ownerless, "_attachDialogTheme(prompt);", "_ = prompt.ShowDialog();");
        AssertOrdered(ownerless, "_ = prompt.ShowDialog();", "presentation.MarkCompletedNormally();");
        Assert.Equal(1, CountOccurrences(ownerless, "presentation.MarkCompletedNormally();"));
        Assert.Contains("return presentation;", ownerless, StringComparison.Ordinal);
        Assert.Contains(
            "void OnContentRendered(object? sender, EventArgs e) => presentation.MarkContentRendered();",
            ownerless,
            StringComparison.Ordinal);
        Assert.Contains("prompt.ContentRendered -= OnContentRendered;", ownerless, StringComparison.Ordinal);
        AssertOrdered(ownerless, "prompt.ContentRendered -= OnContentRendered;", "CloseWithoutConsent(prompt);");
        Assert.DoesNotContain("prompt.Loaded", ownerless, StringComparison.Ordinal);
        Assert.DoesNotContain("OnPresented", source, StringComparison.Ordinal);
        Assert.DoesNotContain("prompt.IsVisible", ownerless, StringComparison.Ordinal);
        Assert.DoesNotContain("prompt.IsLoaded", ownerless, StringComparison.Ordinal);
        Assert.DoesNotContain("prompt.Owner", ownerless, StringComparison.Ordinal);
        Assert.Contains("DrainPendingNotice", source, StringComparison.Ordinal);
        Assert.Contains("_pendingNotices.RemoveAt(0);", source, StringComparison.Ordinal);
        Assert.Contains("_drainingNotices", source, StringComparison.Ordinal);
        Assert.Contains("ReferenceEquals(notice.Owner, owner) &&", source, StringComparison.Ordinal);
        Assert.Contains("notice.Message.Tone == PulsePromptTone.Information", source, StringComparison.Ordinal);

        var canUseOwner = SettingsContractSyntax.MethodText(source, "CanUseOwner");
        Assert.Contains("_dispatcher.CheckAccess()", canUseOwner, StringComparison.Ordinal);
        Assert.Contains("ReferenceEquals(owner.Dispatcher, _dispatcher)", canUseOwner, StringComparison.Ordinal);
        Assert.Contains("_dispatcher.HasShutdownStarted", canUseOwner, StringComparison.Ordinal);
        Assert.Contains("_dispatcher.HasShutdownFinished", canUseOwner, StringComparison.Ordinal);
        Assert.Contains("owner.Dispatcher.HasShutdownStarted", canUseOwner, StringComparison.Ordinal);
        Assert.Contains("owner.Dispatcher.HasShutdownFinished", canUseOwner, StringComparison.Ordinal);
        Assert.Contains("owner.IsLoaded", canUseOwner, StringComparison.Ordinal);
        Assert.Contains("new WindowInteropHelper(owner).Handle != IntPtr.Zero", canUseOwner, StringComparison.Ordinal);
        Assert.DoesNotContain("IsVisible", canUseOwner, StringComparison.Ordinal);
        Assert.Contains(
            "!owner.IsVisible",
            SettingsContractSyntax.MethodText(source, "RestoreOwnerFocus"),
            StringComparison.Ordinal);

        var ownerLost = SettingsContractSyntax.MethodText(source, "OnActiveOwnerLost");
        Assert.Contains("_activeOwnerLost = true;", ownerLost, StringComparison.Ordinal);
        Assert.Contains("DismissPrompt(prompt);", ownerLost, StringComparison.Ordinal);
        var closeWithoutConsent = SettingsContractSyntax.MethodText(source, "CloseWithoutConsent");
        Assert.Contains("prompt.Close();", closeWithoutConsent, StringComparison.Ordinal);
        Assert.Contains("catch (InvalidOperationException)", closeWithoutConsent, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogResult = true", source, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogResult = false", source, StringComparison.Ordinal);
        AssertDoesNotContainGlobalPromptStateOrReopen(source);
    }

    [Fact]
    public void DestructiveAccountConfirmationsUseSharedPromptAndPreserveOriginalEffects()
    {
        AssertRemovalPrompt();
        AssertReplacementPrompt();
        AssertRemovalActionRetainsDecisionBeforeOriginalTarget();
        AssertReplacementActionRetainsDecisionBeforeRemoval();
    }

    private static void AssertPromptWindow(XElement window, string xaml)
    {
        Assert.Equal("Window", window.Name.LocalName);
        Assert.Equal("BaboJUPulse", Attr(window, "Title"));
        Assert.Equal("460", Attr(window, "Width"));
        Assert.Equal("Height", Attr(window, "SizeToContent"));
        Assert.Equal("NoResize", Attr(window, "ResizeMode"));
        Assert.Equal("None", Attr(window, "WindowStyle"));
        Assert.Equal("False", Attr(window, "ShowInTaskbar"));
        Assert.Equal("CenterOwner", Attr(window, "WindowStartupLocation"));
        Assert.Equal("{StaticResource PulseWindow}", Attr(window, "Style"));
        Assert.Null(window.Attribute("MinWidth"));
        Assert.Null(window.Attribute("MinHeight"));
        Assert.Contains(
            "Source=\"/BaboJUPulse;component/Tray/SettingsStyles.xaml\"",
            xaml,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Clipboard", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("WebBrowser", xaml, StringComparison.Ordinal);
    }

    private static void AssertPromptHeader(List<XElement> elements)
    {
        foreach (var name in new[] { "HeaderBar", "ToneIcon", "ToneText", "HeadingText", "CloseButton" })
        {
            Assert.Contains(elements, element => Named(element) == name);
        }

        var close = elements.Single(element => Named(element) == "CloseButton");
        Assert.Equal("Button", close.Name.LocalName);
        Assert.Equal("{StaticResource SettingsIconButton}", Attr(close, "Style"));
        Assert.Equal("OnCloseClick", Attr(close, "Click"));
        Assert.False(string.IsNullOrWhiteSpace(Attr(close, "AutomationProperties.Name")));
        Assert.False(string.IsNullOrWhiteSpace(Attr(close, "AutomationProperties.HelpText")));
    }

    private static void AssertPromptScroller(List<XElement> elements)
    {
        var scroll = elements.Single(element => Named(element) == "BodyScrollViewer");
        Assert.Equal("ScrollViewer", scroll.Name.LocalName);
        Assert.Equal("{StaticResource PulseScrollViewer}", Attr(scroll, "Style"));
        Assert.Equal("1", Attr(scroll, "Grid.Row"));
        Assert.Equal("Auto", Attr(scroll, "VerticalScrollBarVisibility"));
        Assert.Equal("Disabled", Attr(scroll, "HorizontalScrollBarVisibility"));
        Assert.Equal("320", Attr(scroll, "MaxHeight"));
        Assert.Equal("True", Attr(scroll, "Focusable"));
        Assert.Equal("True", Attr(scroll, "IsTabStop"));
        Assert.False(string.IsNullOrWhiteSpace(Attr(scroll, "AutomationProperties.Name")));

        var body = elements.Single(element => Named(element) == "BodyText");
        Assert.Equal("TextBlock", body.Name.LocalName);
        Assert.Contains(
            body.Descendants(),
            element => element.Name.LocalName == "Style" &&
                Attr(element, "BasedOn") == "{StaticResource PulseBodyText}");
        Assert.Equal("Wrap", Attr(body, "TextWrapping"));
        Assert.Contains(body, scroll.Descendants());
        var effects = elements.Single(element => Named(element) == "EffectsList");
        Assert.Contains(effects, scroll.Descendants());
        Assert.Equal("{StaticResource PromptEffectTemplate}", Attr(effects, "ItemTemplate"));
    }

    private static void AssertPromptFooter(List<XElement> elements)
    {
        var footer = elements.Single(element =>
            element.Name.LocalName == "Border"
            && Attr(element, "Grid.Row") == "2"
            && Attr(element, "Height") == "56");
        var buttons = footer.Descendants().Where(element => element.Name.LocalName == "Button").ToArray();
        Assert.Equal(3, buttons.Length);
        AssertPromptCancelButton(elements);
        AssertPromptConfirmButton(elements);
        AssertPromptOkButton(elements);
    }

    private static void AssertPromptCancelButton(List<XElement> elements)
    {
        var cancel = elements.Single(element => Named(element) == "CancelButton");
        Assert.Equal("Button", cancel.Name.LocalName);
        Assert.Equal("{StaticResource SettingsPrimaryButton}", Attr(cancel, "Style"));
        Assert.Equal("Cancel", Attr(cancel, "Content"));
        Assert.Equal("True", Attr(cancel, "IsDefault"));
        Assert.Equal("True", Attr(cancel, "IsCancel"));
        Assert.Equal("OnCancelClick", Attr(cancel, "Click"));
        Assert.Equal("Cancel", Attr(cancel, "AutomationProperties.Name"));
    }

    private static void AssertPromptConfirmButton(List<XElement> elements)
    {
        var confirm = elements.Single(element => Named(element) == "ConfirmButton");
        Assert.Equal("Button", confirm.Name.LocalName);
        Assert.Equal("{StaticResource SettingsDangerButton}", Attr(confirm, "Style"));
        Assert.Equal("Confirm", Attr(confirm, "Content"));
        Assert.Equal("OnConfirmClick", Attr(confirm, "Click"));
        Assert.Null(confirm.Attribute("IsDefault"));
        Assert.Null(confirm.Attribute("IsCancel"));
        Assert.Equal("Confirm", Attr(confirm, "AutomationProperties.Name"));
        Assert.Equal("Collapsed", Attr(confirm, "Visibility"));
    }

    private static void AssertPromptOkButton(List<XElement> elements)
    {
        var ok = elements.Single(element => Named(element) == "OkButton");
        Assert.Equal("Button", ok.Name.LocalName);
        Assert.Equal("{StaticResource SettingsPrimaryButton}", Attr(ok, "Style"));
        Assert.Equal("OK", Attr(ok, "Content"));
        Assert.Equal("True", Attr(ok, "IsDefault"));
        Assert.Equal("True", Attr(ok, "IsCancel"));
        Assert.Equal("OnOkClick", Attr(ok, "Click"));
        Assert.Equal("OK", Attr(ok, "AutomationProperties.Name"));
        Assert.Equal("Collapsed", Attr(ok, "Visibility"));
    }

    private static void AssertPromptVisuals()
    {
        var visuals = TrackedFiles.ReadText("src/BaboJUPulse/Tray/PulsePromptVisuals.cs");
        foreach (var expected in new[]
                 {
                     "\"Information\", \"Icon.Info\", \"Brush.Text.Accent\", \"Brush.Text.Accent\"",
                     "\"Caution\", \"Icon.Warning\", \"Brush.Status.Caution.Fill\", \"Brush.Status.Caution.Foreground\"",
                     "\"Error\", \"Icon.Error\", \"Brush.Status.Critical.Fill\", \"Brush.Status.Critical.Foreground\"",
                     "toneIcon.SetResourceReference(Shape.StrokeProperty, strokeBrush);",
                     "toneText.SetResourceReference(TextBlock.ForegroundProperty, labelBrush);",
                     "Style = (Style)resourceOwner.FindResource(\"SettingsToolTip\")",
                     "AutomationProperties.SetName(closeButton, accessibleName);",
                     "AutomationProperties.SetHelpText(closeButton, accessibleName + \".\");",
                 })
        {
            Assert.Contains(expected, visuals, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Brushes.", visuals, StringComparison.Ordinal);
        Assert.DoesNotContain("SystemColors.", visuals, StringComparison.Ordinal);
        Assert.DoesNotContain("StaticResource Brush.", visuals, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", visuals, StringComparison.Ordinal);
    }

    private static void AssertDoesNotContainGlobalPromptStateOrReopen(string source)
    {
        Assert.DoesNotContain("DialogResult = true", source, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogResult = false", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Application.Current", source, StringComparison.Ordinal);
        Assert.DoesNotContain("owner.Show", source, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowNearCursor", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Queue<", source, StringComparison.Ordinal);
        Assert.Contains("MaximumPendingNotices", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Clipboard", source, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", source, StringComparison.Ordinal);
    }

    private static void AssertRemovalPrompt()
    {
        var removal = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountRemovalPrompt.cs");
        Assert.DoesNotContain("MessageBox", removal, StringComparison.Ordinal);
        Assert.Contains("promptHost.Confirm(", removal, StringComparison.Ordinal);
        Assert.Contains("owner,", removal, StringComparison.Ordinal);
        Assert.Contains("PulsePromptTone.Caution", removal, StringComparison.Ordinal);
        Assert.Contains("\"Remove account\"", removal, StringComparison.Ordinal);
        Assert.Contains("AccountRemovalPresentation.Describe(configuration, providers)", removal, StringComparison.Ordinal);
        Assert.Contains("new PulsePromptEffect(\"Deleted\", removal.DeletedText, IsDestructive: true)", removal, StringComparison.Ordinal);
        Assert.Contains("new PulsePromptEffect(\"Kept\", removal.KeptText, IsDestructive: false)", removal, StringComparison.Ordinal);
    }

    private static void AssertReplacementPrompt()
    {
        var replacement = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogMessages.cs");
        Assert.DoesNotContain("MessageBox", replacement, StringComparison.Ordinal);
        Assert.Contains("promptHost.Confirm(", replacement, StringComparison.Ordinal);
        Assert.Contains("owner,", replacement, StringComparison.Ordinal);
        Assert.Contains("PulsePromptTone.Caution", replacement, StringComparison.Ordinal);
        Assert.Contains("\"Replace key\"", replacement, StringComparison.Ordinal);
        foreach (var expected in new[]
                 {
                     "Replace this key?",
                     "removes the current account, its protected key, and its saved observations, then asks for a new key and creates a new local account.",
                     "To revoke the old provider-side key, delete or revoke it in OpenCode Console;",
                     "BaboJUPulse never performs that action.",
                 })
        {
            Assert.Contains(expected, replacement, StringComparison.Ordinal);
        }
    }

    private static void AssertRemovalActionRetainsDecisionBeforeOriginalTarget()
    {
        var accountUi = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountUiController.cs");
        Assert.DoesNotContain("MessageBox", accountUi, StringComparison.Ordinal);
        Assert.Contains("_promptHost = secondarySettings.PromptHost;", accountUi, StringComparison.Ordinal);
        var settingsHost = TrackedFiles.ReadText("src/BaboJUPulse/Tray/TraySecondarySettingsHost.cs");
        Assert.Contains("_promptHost = CreatePromptHost(popup, viewModel, attachDialogTheme);", settingsHost, StringComparison.Ordinal);
        Assert.Contains("() => viewModel.ShowFeedbackNotice(message, severity)", settingsHost, StringComparison.Ordinal);
        Assert.Contains("internal PulsePromptHost PromptHost => _promptHost;", settingsHost, StringComparison.Ordinal);
        Assert.Contains("_promptHost.Stop();", settingsHost, StringComparison.Ordinal);
        var stop = SettingsContractSyntax.MethodText(accountUi, "StopAsync");
        AssertOrdered(stop, "_promptHost.Stop();", "var secondarySettings = _secondarySettings.StopAsync();");
        var dispose = SettingsContractSyntax.MethodText(accountUi, "Dispose");
        AssertOrdered(dispose, "_promptHost.Stop();", "lock (_lifetimeGate)");
        var remove = SettingsContractSyntax.MethodText(accountUi, "RemoveAsync");
        // An account that no longer resolves is explained, never confirmed or removed.
        AssertOrdered(
            remove,
            "if (_accountManager.GetConfiguration(accountId) is not { } configuration)",
            "_showMessage(\"This account is no longer available.\");");
        AssertOrdered(
            remove,
            "_showMessage(\"This account is no longer available.\");",
            "return;");
        AssertOrdered(
            remove,
            "return;",
            "if (!AccountRemovalPrompt.Confirm(_promptHost, _popup, configuration, _accountManager.Providers))");
        AssertOrdered(
            remove,
            "if (!AccountRemovalPrompt.Confirm(_promptHost, _popup, configuration, _accountManager.Providers))",
            "if (cancellationToken.IsCancellationRequested)");
        AssertOrdered(
            remove,
            "if (cancellationToken.IsCancellationRequested)",
            "_feedback.RunAsync(");
        AssertOrdered(
            remove,
            "_feedback.RunAsync(",
            "_accountManager.RemoveAsync(accountId, cancellationToken)");
        Assert.Contains("return;", remove, StringComparison.Ordinal);
    }

    private static void AssertReplacementActionRetainsDecisionBeforeRemoval()
    {
        var flow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ProviderEnrollmentFlow.cs");
        Assert.DoesNotContain("MessageBox", flow, StringComparison.Ordinal);
        Assert.Contains("_promptHost = promptHost;", flow, StringComparison.Ordinal);
        var replaceKey = SettingsContractSyntax.MethodText(flow, "ReplaceKeyAsync");
        AssertOrdered(
            replaceKey,
            "if (!EnrollmentDialogMessages.ConfirmReplaceKey(_promptHost, _owner))",
            "if (cancellationToken.IsCancellationRequested)");
        AssertOrdered(
            replaceKey,
            "if (cancellationToken.IsCancellationRequested)",
            "_accountManager.RemoveAsync(accountId, cancellationToken)");
        AssertOrdered(
            replaceKey,
            "if (!removed.IsSuccess)",
            "EnrollReplacementKeyAsync(");
        Assert.Contains("return;", replaceKey, StringComparison.Ordinal);
        Assert.DoesNotContain("Password", replaceKey, StringComparison.Ordinal);
        Assert.DoesNotContain("OpenCodeGoAccountDialog", replaceKey, StringComparison.Ordinal);
    }

    private static string ReadDialogXaml(string dialogName) =>
        TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml");

    private static string? Named(XElement element) =>
        element.Attribute(XName.Get("Name", XamlNamespace))?.Value;

    private static string? Attr(XElement element, string name) =>
        element.Attribute(name)?.Value;

    private static void AssertOrdered(string scope, string first, string second)
    {
        var firstIndex = scope.IndexOf(first, StringComparison.Ordinal);
        var secondIndex = scope.IndexOf(second, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0, $"Expected source to contain '{first}'.");
        Assert.True(secondIndex > firstIndex, $"Expected '{second}' to follow '{first}'.");
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = text.IndexOf(value, StringComparison.Ordinal);
        while (index >= 0)
        {
            count++;
            index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal);
        }

        return count;
    }
}
