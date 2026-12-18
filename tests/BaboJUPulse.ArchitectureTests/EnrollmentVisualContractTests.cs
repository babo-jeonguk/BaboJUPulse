using System.Xml.Linq;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class EnrollmentVisualContractTests
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] EnrollmentDialogNames =
    [
        "CodexAccountDialog",
        "ClaudeCodeAccountDialog",
        "OpenCodeGoAccountDialog",
        "AntigravityAccountDialog",
    ];

    [Fact]
    public void EnrollmentDialogsShareSettingsAlignedChromeDetailsAndFooter()
    {
        var specs = new (string Dialog, string Title, string[] Labels, string[] Hints, string[] Chips)[]
        {
            (
                "CodexAccountDialog",
                "Add Codex account",
                ["Codex executable", "Codex home", "Account alias"],
                ["Select a Windows-native .exe.", "Required for additional accounts.", "Choose a recognizable label."],
                ["Required", "Optional"]),
            (
                "ClaudeCodeAccountDialog",
                "Add Claude Code account",
                ["Claude Code configuration directory", "Account alias"],
                ["Choose your CLAUDE_CONFIG_DIR directory.", "Label, not subscription identity."],
                ["Required"]),
            (
                "OpenCodeGoAccountDialog",
                "Add OpenCode Go account",
                ["Account alias", "OpenCode Go API key"],
                ["Label, not workspace identity.", "Prefer restricted Usage: Read."],
                ["Required"]),
            (
                "AntigravityAccountDialog",
                "Add Antigravity account",
                ["Account alias", "Antigravity CLI executable"],
                ["Choose a recognizable label.", "Browse for the signed executable."],
                ["Required", "Read-only"]),
        };

        foreach (var spec in specs)
        {
            AssertEnrollmentDialog(spec);
        }
    }

    [Fact]
    public void EnrollmentStylesReuseSettingsAndProvideNeutralChrome()
    {
        var styles = XDocument.Parse(ReadDialogResource("EnrollmentStyles.xaml"));
        var stylesText = ReadDialogResource("EnrollmentStyles.xaml");
        Assert.Contains(
            "Source=\"/BaboJUPulse;component/Tray/SettingsStyles.xaml\"",
            stylesText,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Status.Caution", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("Icon.Warning", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("StaticResource Brush.", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("SystemColors.", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("#", stylesText, StringComparison.Ordinal);
        AssertStylesHaveKeys(styles);
        foreach (var key in RequiredStyleKeys)
        {
            Assert.Contains(
                styles.Descendants(),
                element => element.Attribute(XName.Get("Key", XamlNamespace))?.Value == key);
        }

        AssertStyleTokens(styles);
        AssertDetailsExpanderStyle(styles);
    }

    [Fact]
    public void EnrollmentPresentationIconKeysResolveInThemeDictionaries()
    {
        var styles = XDocument.Parse(ReadDialogResource("EnrollmentStyles.xaml"));
        var icons = XDocument.Parse(
            TrackedFiles.ReadText("src/BaboJUPulse/Themes/Icons.xaml"));
        var geometryKeys = GeometryKeys(styles)
            .Concat(GeometryKeys(icons))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var id in new[] { "codex", "claude-code", "opencode-go", "antigravity" })
        {
            var presentation = EnrollmentPresentation.Describe(new ProviderId(id), id, id);
            Assert.Contains(presentation.ProviderIconKey, geometryKeys);
            foreach (var fact in presentation.Facts)
            {
                Assert.Contains(fact.IconKey, geometryKeys);
            }
        }
    }

    [Fact]
    public void EnrollmentDialogChromePreservesTransitionsFocusAndStatus()
    {
        var controller = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogController.cs");
        var back = SettingsContractSyntax.MethodBody(controller, "Back");
        Assert.Contains("_controls.Window.Hide();", back, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogResult", back, StringComparison.Ordinal);
        Assert.Contains("DialogResult = true;", SettingsContractSyntax.MethodBody(controller, "Confirm"), StringComparison.Ordinal);
        Assert.Contains("DialogResult = false;", SettingsContractSyntax.MethodBody(controller, "Cancel"), StringComparison.Ordinal);
        Assert.Contains("EnrollmentStatusPresenter.ApplyReadiness(", controller, StringComparison.Ordinal);
        var showError = SettingsContractSyntax.MethodBody(controller, "ShowError");
        Assert.Contains("SettingsDialogAnnouncer.Announce(", showError, StringComparison.Ordinal);
        Assert.Contains("focusTarget.Focus();", showError, StringComparison.Ordinal);
        var inputChanged = SettingsContractSyntax.MethodBody(controller, "OnInputChanged");
        Assert.Contains("ClearError();", inputChanged, StringComparison.Ordinal);
        Assert.Contains("UpdateFooterState();", inputChanged, StringComparison.Ordinal);
        Assert.DoesNotContain("Details", SettingsContractSyntax.MethodBody(controller, "PrepareForShow"), StringComparison.Ordinal);

        var presenter = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentStatusPresenter.cs");
        Assert.Contains("Brush.Status.Critical.Fill", presenter, StringComparison.Ordinal);
        Assert.Contains("Brush.Text.Accent", presenter, StringComparison.Ordinal);
        Assert.Contains("Brush.Status.Healthy.Fill", presenter, StringComparison.Ordinal);
        Assert.DoesNotContain("Caution", presenter, StringComparison.Ordinal);

        var chrome = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogChrome.cs");
        Assert.Contains("e.Handled = true;", chrome, StringComparison.Ordinal);
        Assert.Contains("if (e.IsRepeat)", chrome, StringComparison.Ordinal);
        Assert.Contains("Key.Escape", chrome, StringComparison.Ordinal);
        Assert.Contains("DragMove()", chrome, StringComparison.Ordinal);
        Assert.Contains("FindAncestor<Button>", chrome, StringComparison.Ordinal);
        Assert.Contains("SettingsFocusCues.SuppressForProgrammaticFocus(_window);", chrome, StringComparison.Ordinal);
    }

    [Fact]
    public void OpenCodeGoKeyBoundaryUsesSecurePasswordForReadinessAndClearsBuffer()
    {
        var input = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogInput.cs");
        var hasKey = SettingsContractSyntax.MethodBody(input, "HasOpenCodeKey");
        Assert.Contains("using var secret = keyBox.SecurePassword;", hasKey, StringComparison.Ordinal);
        Assert.Contains("return secret.Length > 0;", hasKey, StringComparison.Ordinal);
        Assert.DoesNotContain(".Password", hasKey, StringComparison.Ordinal);
        var copyKey = SettingsContractSyntax.MethodBody(input, "TryCopyOpenCodeKey");
        Assert.Contains("key = Encoding.UTF8.GetBytes(password);", copyKey, StringComparison.Ordinal);
        Assert.Contains("keyBox.Password = string.Empty;", copyKey, StringComparison.Ordinal);

        var openCode = TrackedFiles.ReadText("src/BaboJUPulse/Tray/OpenCodeGoAccountDialog.xaml.cs");
        var fields = SettingsContractSyntax.MethodText(openCode, "HasRequiredFields");
        Assert.Contains("EnrollmentDialogInput.HasOpenCodeKey(KeyPasswordBox)", fields, StringComparison.Ordinal);
        Assert.DoesNotContain(".Password", fields, StringComparison.Ordinal);
        Assert.Contains(
            "EnrollmentDialogInput.TryCopyOpenCodeKey(KeyPasswordBox, out key);",
            openCode,
            StringComparison.Ordinal);
    }

    [Fact]
    public void EnrollmentDialogsDelegateTransitionsAndPreserveStandaloneRebind()
    {
        foreach (var dialogName in EnrollmentDialogNames)
        {
            var source = TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml.cs");
            Assert.Contains("SettingsFocusCues.Attach(this);", source, StringComparison.Ordinal);
            Assert.Contains("new EnrollmentDialogController(", source, StringComparison.Ordinal);
            Assert.Contains("EnrollmentDialogInput.Validate", source, StringComparison.Ordinal);
            Assert.DoesNotContain("DialogResult", source, StringComparison.Ordinal);
            var confirm = SettingsContractSyntax.MethodBody(source, "OnConfirmClick");
            Assert.True(
                confirm.IndexOf("if (!ValidateInput())", StringComparison.Ordinal) <
                confirm.IndexOf("_controller.Confirm();", StringComparison.Ordinal));
            Assert.Contains("_controller.Back();", source, StringComparison.Ordinal);
        }

        var codex = TrackedFiles.ReadText("src/BaboJUPulse/Tray/CodexAccountDialog.xaml.cs");
        Assert.Contains(
            "I consent to start the selected Codex app server again and re-read quota for this account.",
            codex,
            StringComparison.Ordinal);
        Assert.Contains(
            "DetailsConsentText.Text = isRebind ? RebindConsent : presentation.FullConsent;",
            codex,
            StringComparison.Ordinal);
        Assert.Contains("ExecutablePathTextBox.IsReadOnly = isRebind;", codex, StringComparison.Ordinal);
        Assert.Contains("allowBack && !isRebind", codex, StringComparison.Ordinal);

        var flow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ProviderEnrollmentFlow.cs");
        Assert.Equal(4, CountOccurrences(flow, "allowBack: true"));
        Assert.DoesNotContain("MessageBox.Show", flow, StringComparison.Ordinal);
        Assert.Contains("EnrollmentDialogMessages.ConfirmReplaceKey(_owner)", flow, StringComparison.Ordinal);
        Assert.Contains(
            "await EnrollAsync(new ProviderId(configuration.ProviderId), cancellationToken)",
            flow,
            StringComparison.Ordinal);
        var messages = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogMessages.cs");
        Assert.Contains(
            "Replace this key? BaboJUPulse removes the current account, its protected key, and its saved observations, then asks for a new key and creates a new local account.",
            messages,
            StringComparison.Ordinal);
        Assert.Contains("BaboJUPulse never performs that action.", messages, StringComparison.Ordinal);
    }

    [Fact]
    public void AddAccountSessionPreservesDraftStateAndClosesHiddenWindows()
    {
        var flow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ProviderEnrollmentFlow.cs");
        AssertChooserFlowMethods(flow);

        var addFlow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountAddFlow.cs");
        Assert.Contains("using var session = new AddAccountSession(owner);", addFlow, StringComparison.Ordinal);
        Assert.Contains("while (session.IsChoosing)", addFlow, StringComparison.Ordinal);
        Assert.Contains("session.Continue(provider.ProviderId)", addFlow, StringComparison.Ordinal);
        Assert.Contains("EnrollFromChooserAsync(", addFlow, StringComparison.Ordinal);
        Assert.Contains("session.Back()", addFlow, StringComparison.Ordinal);
        Assert.Contains("session.Complete()", addFlow, StringComparison.Ordinal);
        Assert.Contains("session.Cancel()", addFlow, StringComparison.Ordinal);
        Assert.Contains("cancellationToken.IsCancellationRequested", addFlow, StringComparison.Ordinal);
        Assert.DoesNotContain("accountManager.EnrollAsync", addFlow, StringComparison.Ordinal);
        Assert.DoesNotContain("Password", addFlow, StringComparison.Ordinal);

        var session = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountSession.cs");
        Assert.Contains("internal sealed class AddAccountSession : IDisposable", session, StringComparison.Ordinal);
        Assert.Contains("Dictionary<string, TrackedWindow>", session, StringComparison.Ordinal);
        Assert.Contains("_state.Back()", session, StringComparison.Ordinal);
        Assert.Contains("_state.Complete()", session, StringComparison.Ordinal);
        Assert.Contains("_state.Cancel()", session, StringComparison.Ordinal);
        Assert.Contains("tracked.CloseAndDetach();", session, StringComparison.Ordinal);
        Assert.Contains("_window.Close();", session, StringComparison.Ordinal);
        Assert.Contains("window.Owner = _owner;", session, StringComparison.Ordinal);
        Assert.DoesNotContain(".Password", session, StringComparison.Ordinal);
        Assert.DoesNotContain("TryCopyKey", session, StringComparison.Ordinal);
        Assert.DoesNotContain("KeyPasswordBox", session, StringComparison.Ordinal);

        var workArea = TrackedFiles.ReadText("src/BaboJUPulse/Tray/DialogWorkArea.cs");
        Assert.Contains("States.TryAdd(window, state)", workArea, StringComparison.Ordinal);
        Assert.Contains("window.IsVisibleChanged +=", workArea, StringComparison.Ordinal);
        Assert.Contains("window.SizeChanged +=", workArea, StringComparison.Ordinal);
        Assert.Contains("window.DpiChanged +=", workArea, StringComparison.Ordinal);
        Assert.Contains("TrayPopupPositioner.CalculateCenteredForDialog(", workArea, StringComparison.Ordinal);
        var positioner = TrackedFiles.ReadText("src/BaboJUPulse/Tray/TrayPopupPositioner.cs");
        Assert.Contains("ResolveDialogMonitor(ownerHandle, dialogHandle)", positioner, StringComparison.Ordinal);
        Assert.Contains("CalculateCenteredOnMonitor(", positioner, StringComparison.Ordinal);
    }

    private static readonly string[] RequiredStyleKeys =
    [
        "EnrollmentWindowBorder",
        "EnrollmentHeaderBar",
        "EnrollmentHeaderTile",
        "EnrollmentHeaderTitle",
        "EnrollmentCloseIconButton",
        "EnrollmentSectionTitle",
        "EnrollmentChip",
        "EnrollmentFieldLabel",
        "EnrollmentFieldHint",
        "EnrollmentProviderListBox",
        "EnrollmentProviderListItem",
        "EnrollmentNoticeCard",
        "EnrollmentFactIconPath",
        "EnrollmentDetailBody",
        "EnrollmentDetailsExpander",
        "EnrollmentDetailsHeaderToggle",
        "EnrollmentFooterBar",
        "EnrollmentBackButton",
        "EnrollmentStatusText",
        "EnrollmentFactTemplate",
        "EnrollmentDetailBlockTemplate",
    ];

    private static void AssertEnrollmentDialog(
        (string Dialog, string Title, string[] Labels, string[] Hints, string[] Chips) spec)
    {
        var document = LoadDialogXaml(spec.Dialog);
        AssertEnrollmentWindow(document, spec.Dialog, spec.Title);
        var elements = document.Descendants().ToList();
        AssertEnrollmentTextCopy(elements, spec);
        AssertEnrollmentChrome(elements);
        AssertAllFieldControlsAccessible(elements);
        AssertEnrollmentDetailsContract(elements);
        AssertEnrollmentFooterContract(elements);
        AssertDialogSpecificControls(spec.Dialog, document);
    }

    private static void AssertEnrollmentWindow(XDocument document, string dialogName, string title)
    {
        var root = document.Root;
        Assert.NotNull(root);
        Assert.Equal("740", root.Attribute("Width")?.Value);
        Assert.Equal("Height", root.Attribute("SizeToContent")?.Value);
        Assert.Equal("None", root.Attribute("WindowStyle")?.Value);
        Assert.Equal("NoResize", root.Attribute("ResizeMode")?.Value);
        Assert.Equal("False", root.Attribute("ShowInTaskbar")?.Value);
        Assert.Equal("CenterScreen", root.Attribute("WindowStartupLocation")?.Value);
        Assert.Equal(title, root.Attribute("Title")?.Value);
        Assert.Equal(title, root.Attribute("AutomationProperties.Name")?.Value);
        var xaml = ReadDialogXaml(dialogName);
        Assert.Contains(
            "Source=\"/BaboJUPulse;component/Tray/EnrollmentStyles.xaml\"",
            xaml,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Status.Caution", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Icon.Warning", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("ToolTip=\"", xaml, StringComparison.Ordinal);
    }

    private static void AssertEnrollmentTextCopy(
        List<XElement> elements,
        (string Dialog, string Title, string[] Labels, string[] Hints, string[] Chips) spec)
    {
        var textBlocks = elements
            .Where(element => element.Name.LocalName == "TextBlock")
            .Select(element => element.Attribute("Text")?.Value)
            .Where(text => !string.IsNullOrEmpty(text))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var text in new[] { spec.Title, "Account", "Details", "Error" }
                     .Concat(spec.Labels)
                     .Concat(spec.Hints)
                     .Concat(spec.Chips))
        {
            Assert.Contains(text, textBlocks);
        }
    }

    private static void AssertEnrollmentChrome(List<XElement> elements)
    {
        var header = NamedElement(elements, "HeaderBar");
        Assert.Equal("Border", header.Name.LocalName);
        Assert.Equal("{StaticResource EnrollmentHeaderBar}", header.Attribute("Style")?.Value);
        var close = NamedElement(elements, "CloseButton");
        Assert.Equal("{StaticResource EnrollmentCloseIconButton}", close.Attribute("Style")?.Value);
        Assert.StartsWith(
            "Close ",
            close.Attribute("AutomationProperties.Name")?.Value ?? string.Empty,
            StringComparison.Ordinal);
        Assert.Equal("Cancel and close this dialog.", close.Attribute("AutomationProperties.HelpText")?.Value);
        Assert.Equal("Cancel and close this dialog.", ToolTipContent(close));
        var body = NamedElement(elements, "BodyScrollViewer");
        Assert.Equal("{StaticResource PulseScrollViewer}", body.Attribute("Style")?.Value);
        Assert.Equal("20,17", body.Attribute("Padding")?.Value);
        Assert.Equal("Auto", body.Attribute("VerticalScrollBarVisibility")?.Value);
        Assert.Equal("Disabled", body.Attribute("HorizontalScrollBarVisibility")?.Value);
        Assert.True(elements.Count(element =>
            element.Attribute("Style")?.Value == "{StaticResource SettingsCard}") >= 2);
        Assert.True(elements.Count(element =>
            element.Attribute("Style")?.Value == "{StaticResource SettingsHeadIconTile}") >= 2);
        foreach (var style in new[]
                 {
                     "{StaticResource SettingsAlertCard}",
                     "{StaticResource EnrollmentNoticeCard}",
                     "{StaticResource SettingsStandardButton}",
                     "{StaticResource SettingsPrimaryButton}",
                     "{StaticResource SettingsToolTip}",
                     "{StaticResource PulseErrorCallout}",
                 })
        {
            Assert.Contains(elements, element => element.Attribute("Style")?.Value == style);
        }
    }

    private static void AssertAllFieldControlsAccessible(List<XElement> elements)
    {
        foreach (var control in elements.Where(element =>
                     element.Name.LocalName is "TextBox" or "PasswordBox" or "CheckBox"))
        {
            Assert.False(
                string.IsNullOrWhiteSpace(control.Attribute("AutomationProperties.Name")?.Value));
        }

        foreach (var browse in elements.Where(element =>
                     element.Name.LocalName == "Button"
                     && element.Attribute("Content")?.Value == "Browse..."))
        {
            Assert.StartsWith(
                "Browse for ",
                browse.Attribute("AutomationProperties.Name")?.Value ?? string.Empty,
                StringComparison.Ordinal);
        }
    }

    private static void AssertEnrollmentDetailsContract(List<XElement> elements)
    {
        var expander = NamedElement(elements, "DetailsExpander");
        Assert.Equal("Expander", expander.Name.LocalName);
        Assert.Equal("{StaticResource EnrollmentDetailsExpander}", expander.Attribute("Style")?.Value);
        Assert.Equal("False", expander.Attribute("IsExpanded")?.Value);
        var scroll = expander.Descendants().Single(element => Named(element) == "DetailsScrollViewer");
        Assert.Equal("{StaticResource PulseScrollViewer}", scroll.Attribute("Style")?.Value);
        Assert.Equal("160", scroll.Attribute("MaxHeight")?.Value);
        Assert.Equal("Auto", scroll.Attribute("VerticalScrollBarVisibility")?.Value);
        Assert.Equal("Disabled", scroll.Attribute("HorizontalScrollBarVisibility")?.Value);
        var hint = expander.Descendants().Single(element => Named(element) == "DetailsOverflowHint");
        Assert.Equal("Scroll for full text", hint.Attribute("Text")?.Value);
        Assert.Equal("Collapsed", hint.Attribute("Visibility")?.Value);
        Assert.Contains(
            expander.Descendants(),
            element => element.Name.LocalName == "ItemsControl"
                && element.Attribute("ItemsSource")?.Value == "{Binding DetailsBlocks}");
        Assert.Contains(
            expander.Descendants(),
            element => (element.Name.LocalName == "TextBlock"
                    && element.Attribute("Text")?.Value == "{Binding FullConsent}")
                || Named(element) == "DetailsConsentText");
    }

    private static void AssertEnrollmentFooterContract(List<XElement> elements)
    {
        var footer = elements.Single(element =>
            element.Name.LocalName == "Border"
            && element.Attribute("Style")?.Value == "{StaticResource EnrollmentFooterBar}");
        var columns = footer.Descendants()
            .First(element => element.Name.LocalName == "Grid")
            .Elements()
            .Single(element => element.Name.LocalName == "Grid.ColumnDefinitions")
            .Elements()
            .Select(element => element.Attribute("Width")?.Value ?? string.Empty)
            .ToArray();
        Assert.Equal(["Auto", "*", "Auto"], columns);
        AssertBackButton(elements);
        AssertFooterStatus(elements);
        AssertFooterActions(elements);
        Assert.Contains(elements, element =>
            element.Name.LocalName == "ToolTip"
            && element.Attribute("Style")?.Value == "{StaticResource SettingsToolTip}");
    }

    private static void AssertBackButton(List<XElement> elements)
    {
        var back = NamedElement(elements, "BackButton");
        Assert.Equal("{StaticResource EnrollmentBackButton}", back.Attribute("Style")?.Value);
        Assert.Equal("Collapsed", back.Attribute("Visibility")?.Value);
        Assert.Equal("Back to Add account", back.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal("Back to Add account", back.Attribute("AutomationProperties.HelpText")?.Value);
        Assert.Equal("Back to Add account", ToolTipContent(back));
        Assert.Contains(
            back.Descendants(),
            element => element.Name.LocalName == "Path"
                && element.Attribute("Data")?.Value == "{StaticResource Icon.Chevron}"
                && element.Descendants().Any(transform =>
                    transform.Name.LocalName == "RotateTransform"
                    && transform.Attribute("Angle")?.Value == "90"));
        Assert.Contains(
            back.Descendants(),
            element => element.Name.LocalName == "TextBlock"
                && element.Attribute("Text")?.Value == "Back");
    }

    private static void AssertFooterStatus(List<XElement> elements)
    {
        var status = NamedElement(elements, "EnrollmentStatusText");
        Assert.Equal("{StaticResource EnrollmentStatusText}", status.Attribute("Style")?.Value);
        var dot = NamedElement(elements, "EnrollmentStatusDot");
        Assert.Equal("Ellipse", dot.Name.LocalName);
        Assert.Equal("6", dot.Attribute("Width")?.Value);
        Assert.Equal("6", dot.Attribute("Height")?.Value);
        Assert.StartsWith(
            "{DynamicResource Brush.",
            dot.Attribute("Fill")?.Value ?? string.Empty,
            StringComparison.Ordinal);
    }

    private static void AssertFooterActions(List<XElement> elements)
    {
        var cancel = NamedElement(elements, "CancelButton");
        Assert.Equal("Cancel", cancel.Attribute("Content")?.Value);
        Assert.Equal("{StaticResource SettingsStandardButton}", cancel.Attribute("Style")?.Value);
        Assert.Equal("True", cancel.Attribute("IsCancel")?.Value);
        Assert.Equal("Cancel and close this dialog.", ToolTipContent(cancel));
        var confirm = NamedElement(elements, "ConfirmButton");
        Assert.Equal("Add account", confirm.Attribute("Content")?.Value);
        Assert.Equal("{StaticResource SettingsPrimaryButton}", confirm.Attribute("Style")?.Value);
        Assert.Equal("True", confirm.Attribute("IsDefault")?.Value);
        Assert.Equal("Add account", confirm.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal("True", confirm.Attribute("ToolTipService.ShowOnDisabled")?.Value);
    }

    private static void AssertDialogSpecificControls(string dialogName, XDocument document)
    {
        var elements = document.Descendants().ToList();
        Assert.Contains(elements, element =>
            element.Name.LocalName == "TextBlock"
            && element.Attribute("Text")?.Value == "{Binding DisplayName}");
        Assert.Contains(elements, element =>
            element.Name.LocalName == "TextBlock"
            && element.Attribute("Text")?.Value == "{Binding CardinalityPill}");
        Assert.Contains(elements, element =>
            element.Name.LocalName == "ItemsControl"
            && element.Attribute("ItemsSource")?.Value == "{Binding Facts}");
        Assert.Contains(elements, element =>
            element.Name.LocalName == "TextBlock"
            && element.Attribute("Text")?.Value == "{Binding NoticeTitle}");
        Assert.Contains(elements, element =>
            element.Name.LocalName == "TextBlock"
            && element.Attribute("Text")?.Value == "{Binding NoticeSupport}");

        if (dialogName == "CodexAccountDialog")
        {
            var heading = NamedElement(elements, "HeadingText");
            Assert.Equal("{StaticResource EnrollmentHeaderTitle}", heading.Attribute("Style")?.Value);
            Assert.Equal("Add Codex account", heading.Attribute("Text")?.Value);
            Assert.Equal("TextBlock", NamedElement(elements, "ConsentText").Name.LocalName);
        }

        if (dialogName == "OpenCodeGoAccountDialog")
        {
            Assert.Equal(
                "{StaticResource PulsePasswordBox}",
                NamedElement(elements, "KeyPasswordBox").Attribute("Style")?.Value);
        }

        if (dialogName == "AntigravityAccountDialog")
        {
            Assert.Equal(
                "True",
                NamedElement(elements, "ExecutablePathTextBox").Attribute("IsReadOnly")?.Value);
        }
    }

    private static void AssertStylesHaveKeys(XDocument styles)
    {
        var stylesWithKeys = styles.Descendants()
            .Where(element => element.Name.LocalName == "Style")
            .ToArray();
        Assert.NotEmpty(stylesWithKeys);
        Assert.All(stylesWithKeys, style => Assert.NotNull(style.Attribute(XName.Get("Key", XamlNamespace))));
    }

    private static void AssertStyleTokens(XDocument styles)
    {
        foreach (var (style, property, value) in new[]
                 {
                     ("EnrollmentHeaderBar", "Height", "58"),
                     ("EnrollmentHeaderTile", "Width", "32"),
                     ("EnrollmentHeaderTile", "Height", "32"),
                     ("EnrollmentHeaderTile", "CornerRadius", "{StaticResource Radius.Flyout}"),
                     ("EnrollmentHeaderTitle", "FontSize", "18.5"),
                     ("EnrollmentHeaderTitle", "FontWeight", "Bold"),
                     ("EnrollmentCloseIconButton", "Width", "30"),
                     ("EnrollmentCloseIconButton", "Height", "30"),
                     ("EnrollmentSectionTitle", "FontSize", "15"),
                     ("EnrollmentSectionTitle", "FontWeight", "Bold"),
                     ("EnrollmentFooterBar", "Height", "56"),
                     ("EnrollmentStatusText", "FontSize", "12"),
                     ("EnrollmentStatusText", "TextWrapping", "NoWrap"),
                     ("EnrollmentStatusText", "TextTrimming", "CharacterEllipsis"),
                     ("EnrollmentDetailBody", "TextWrapping", "Wrap"),
                     ("EnrollmentDetailBody", "TextTrimming", "None"),
                 })
        {
            AssertStyleSetter(styles, style, property, value);
        }
    }

    private static void AssertDetailsExpanderStyle(XDocument styles)
    {
        var expanderStyle = FindKeyedElement(styles, "EnrollmentDetailsExpander");
        Assert.Contains(
            expanderStyle.Descendants().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "AutomationProperties.HelpText"
                && setter.Attribute("Value")?.Value == "Show or hide full provider and consent information.");
        Assert.Contains(
            expanderStyle.Descendants(),
            element => element.Name.LocalName == "ToggleButton" && Named(element) == "HeaderSite");
        Assert.Contains(
            expanderStyle.Descendants(),
            element => element.Name.LocalName == "ContentPresenter" && Named(element) == "ExpandSite");
    }

    private static void AssertChooserFlowMethods(string flow)
    {
        foreach (var (methodName, requestMarker) in new[]
                 {
                     ("EnrollCodexFromChooserAsync", "RequestCodexEnrollmentAsync"),
                     ("EnrollClaudeCodeFromChooserAsync", "EnrollClaudeCodeCoreAsync"),
                     ("EnrollOpenCodeGoFromChooserAsync", "RequestOpenCodeGoEnrollmentAsync"),
                     ("EnrollAntigravityFromChooserAsync", "RequestAntigravityEnrollmentAsync"),
                 })
        {
            var body = SettingsContractSyntax.MethodBody(flow, methodName);
            Assert.Contains("session.GetOrCreate(", body, StringComparison.Ordinal);
            Assert.Contains("((IEnrollmentDialog)dialog).PrepareForShow();", body, StringComparison.Ordinal);
            Assert.Contains("dialog.ShowDialog() != true", body, StringComparison.Ordinal);
            Assert.Contains("ResolveCancelOutcome((IEnrollmentDialog)dialog)", body, StringComparison.Ordinal);
            Assert.True(
                body.IndexOf("dialog.ShowDialog() != true", StringComparison.Ordinal) <
                body.IndexOf(requestMarker, StringComparison.Ordinal));
        }
    }

    private static void AssertStyleSetter(
        XDocument styles,
        string styleKey,
        string property,
        string value)
    {
        var style = FindKeyedElement(styles, styleKey);
        Assert.Contains(
            style.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == property
                && setter.Attribute("Value")?.Value == value);
    }

    private static XDocument LoadDialogXaml(string dialogName) =>
        XDocument.Parse(ReadDialogXaml(dialogName));

    private static string ReadDialogXaml(string dialogName) =>
        TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml");

    private static string ReadDialogResource(string fileName) =>
        TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{fileName}");

    private static XElement NamedElement(List<XElement> elements, string name) =>
        elements.Single(element => Named(element) == name);

    private static XElement FindKeyedElement(XDocument document, string key) =>
        document.Descendants().Single(element =>
            element.Attribute(XName.Get("Key", XamlNamespace))?.Value == key);

    private static IEnumerable<string> GeometryKeys(XDocument document) =>
        document.Descendants()
            .Where(element => element.Name.LocalName == "Geometry")
            .Select(element => element.Attribute(XName.Get("Key", XamlNamespace))?.Value)
            .Where(key => !string.IsNullOrEmpty(key))
            .Select(key => key ?? string.Empty);

    private static string? ToolTipContent(XElement owner) =>
        owner.Elements()
            .FirstOrDefault(element => element.Name.LocalName.EndsWith(".ToolTip", StringComparison.Ordinal))
            ?.Elements()
            .SingleOrDefault(element => element.Name.LocalName == "ToolTip")
            ?.Attribute("Content")
            ?.Value;

    private static string? Named(XElement element) =>
        element.Attribute(XName.Get("Name", XamlNamespace))?.Value;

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
