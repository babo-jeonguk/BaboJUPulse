using System.Xml.Linq;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class EnrollmentVisualContractTests
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] RetiredEnrollmentFiles =
    [
        "src/BaboJUPulse/Tray/ProviderChooserDialog.xaml",
        "src/BaboJUPulse/Tray/ProviderChooserDialog.xaml.cs",
        "src/BaboJUPulse/Tray/ProviderChooserCatalog.cs",
        "src/BaboJUPulse/Tray/WpfEnrollmentDraft.cs",
        "src/BaboJUPulse/Tray/EnrollmentDialogController.cs",
        "src/BaboJUPulse/Tray/ClaudeCodeAccountDialog.xaml",
        "src/BaboJUPulse/Tray/ClaudeCodeAccountDialog.xaml.cs",
        "src/BaboJUPulse/Tray/AntigravityAccountDialog.xaml",
        "src/BaboJUPulse/Tray/AntigravityAccountDialog.xaml.cs",
    ];

    private static readonly string[] ClaudeSetupPanelChildOrder =
    [
        "SetupHeadingText",
        "SetupIntroText",
        "SetupContextNoticeText",
        "SetupUnavailableText",
        "SetupAvailableBeforeCopy",
        "SetupCopyRow",
        "SetupAvailableAfterCopy",
    ];

    private static readonly string[] ClaudeSetupBeforeCopyTextOrder =
    [
        "1. Get the Windows helper",
        "{Binding HelperInstruction}",
        "2. Copy this Account's command",
        "{Binding CommandTemplate, Mode=OneWay}",
    ];

    private static readonly string[] ClaudeSetupAfterCopyTextOrder =
    [
        "{Binding PlaceholderExplanation}",
        "3. Set up the status line",
        "{Binding DestinationInstruction}",
        "No status line yet",
        "{Binding NewStatusLineInstruction}",
        "{Binding JsonHint}",
        "Already have a status line?",
        "{Binding ExistingStatusLineInstruction}",
        "{Binding GuidePointer}",
        "How to tell it's working",
        "{Binding ResultInstruction}",
        "{Binding WaitingHelp}",
        "{Binding ReceivedHelp}",
        "Use one command per Account",
        "{Binding Limitations}",
        "{Binding Ownership}",
        "Before switching",
        "{Binding SwitchGuidance}",
    ];

    [Fact]
    public void AddAccountUsesOneCompactWindowAndRetiredChooserPathsAreGone()
    {
        foreach (var retired in RetiredEnrollmentFiles)
        {
            Assert.False(
                File.Exists(Path.Combine(RepositoryPaths.Root, retired)),
                $"Retired enrollment path still exists: {retired}");
        }

        var windowDocument = XDocument.Parse(ReadTrayXaml("AddAccountWindow.xaml"));
        var root = windowDocument.Root;
        Assert.NotNull(root);
        Assert.Equal("464", root.Attribute("Width")?.Value);
        Assert.Equal("Height", root.Attribute("SizeToContent")?.Value);
        Assert.Equal("None", root.Attribute("WindowStyle")?.Value);
        Assert.Equal("NoResize", root.Attribute("ResizeMode")?.Value);
        Assert.Equal("False", root.Attribute("ShowInTaskbar")?.Value);
        Assert.Equal("CenterScreen", root.Attribute("WindowStartupLocation")?.Value);
        Assert.Equal("Add account", root.Attribute("Title")?.Value);
        Assert.Equal("Add account", root.Attribute("AutomationProperties.Name")?.Value);
        Assert.Contains(
            "Style=\"{StaticResource PulseWindow}\"",
            ReadTrayXaml("AddAccountWindow.xaml"),
            StringComparison.Ordinal);
        Assert.Contains(
            "Source=\"/BaboJUPulse;component/Tray/EnrollmentStyles.xaml\"",
            ReadTrayXaml("AddAccountWindow.xaml"),
            StringComparison.Ordinal);
        Assert.Contains("EnrollmentShell", ReadTrayXaml("AddAccountWindow.xaml"), StringComparison.Ordinal);
        Assert.Contains("AddAccountBody", ReadTrayXaml("AddAccountWindow.xaml.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("BackButton", ReadTrayXaml("AddAccountWindow.xaml"), StringComparison.Ordinal);
        Assert.DoesNotContain("ContinueButton", ReadTrayXaml("AddAccountWindow.xaml"), StringComparison.Ordinal);
        Assert.DoesNotContain("ProviderCountText", ReadTrayXaml("AddAccountWindow.xaml"), StringComparison.Ordinal);
        Assert.DoesNotContain("StepCaptionText", ReadTrayXaml("AddAccountWindow.xaml"), StringComparison.Ordinal);

        var body = XDocument.Parse(ReadTrayXaml("AddAccountBody.xaml"));
        var list = NamedElement(body.Descendants(), "ProviderListBox");
        Assert.Equal("ListBox", list.Name.LocalName);
        Assert.Equal("{StaticResource EnrollmentProviderListBox}", list.Attribute("Style")?.Value);
        Assert.Equal("Single", list.Attribute("SelectionMode")?.Value);
        Assert.Equal("Providers", list.Attribute("AutomationProperties.Name")?.Value);
        var bodyText = ReadTrayXaml("AddAccountBody.xaml");
        Assert.DoesNotContain("BackButton", bodyText, StringComparison.Ordinal);
        Assert.DoesNotContain("ContinueButton", bodyText, StringComparison.Ordinal);
        Assert.DoesNotContain("Step 1 of 2", bodyText, StringComparison.Ordinal);
        Assert.DoesNotContain("Providers that reached their limit", bodyText, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.HelpText", bodyText, StringComparison.Ordinal);

        AssertClaudeSetupBodyContract(bodyText);
    }

    [Fact]
    public void SharedShellOwnsHeaderFooterDetailsFeedbackAndErrorCallout()
    {
        var shell = XDocument.Parse(ReadTrayXaml("EnrollmentShell.xaml"));
        var elements = shell.Descendants().ToList();
        Assert.Equal("UserControl", shell.Root?.Name.LocalName);
        foreach (var name in new[]
                 {
                     "HeaderBar",
                     "CloseButton",
                     "BodyScrollViewer",
                     "FeedbackCard",
                     "FeedbackTextBlock",
                     "ErrorCallout",
                     "ErrorTextBlock",
                     "DetailsExpander",
                     "DetailsScrollViewer",
                     "DetailsOverflowHint",
                     "DetailsConsentText",
                     "EnrollmentStatusText",
                     "EnrollmentStatusDot",
                     "CancelButton",
                     "ConfirmButton",
                     "DoneButton",
                 })
        {
            NamedElement(elements, name);
        }

        var error = NamedElement(elements, "ErrorTextBlock");
        Assert.Equal("Collapsed", error.Attribute("Visibility")?.Value);
        Assert.Equal("Polite", error.Attribute("AutomationProperties.LiveSetting")?.Value);
        var errorCallout = NamedElement(elements, "ErrorCallout");
        Assert.Equal("Collapsed", errorCallout.Attribute("Visibility")?.Value);
        Assert.Equal(
            "{StaticResource PulseErrorCallout}",
            errorCallout.Attribute("Style")?.Value);
        var bodyScroll = NamedElement(elements, "BodyScrollViewer");
        Assert.DoesNotContain(errorCallout, bodyScroll.Descendants());
        Assert.Equal("2", errorCallout.Attribute("Grid.Row")?.Value);
        Assert.Equal("Wrap", error.Attribute("TextWrapping")?.Value);
        Assert.Equal(
            "Collapsed",
            NamedElement(elements, "FeedbackCard").Attribute("Visibility")?.Value);
        Assert.Equal(
            "Polite",
            NamedElement(elements, "FeedbackTextBlock").Attribute("AutomationProperties.LiveSetting")?.Value);
        Assert.Equal(
            "False",
            NamedElement(elements, "DetailsExpander").Attribute("IsExpanded")?.Value);
        Assert.Equal(
            "{Binding FullConsent}",
            NamedElement(elements, "DetailsConsentText").Attribute("Text")?.Value);
        Assert.Contains(
            "{Binding Facts}",
            ReadTrayXaml("EnrollmentShell.xaml"),
            StringComparison.Ordinal);
        Assert.Equal(
            "Auto",
            NamedElement(elements, "BodyScrollViewer").Attribute("VerticalScrollBarVisibility")?.Value);
        Assert.Equal(
            "Disabled",
            NamedElement(elements, "BodyScrollViewer").Attribute("HorizontalScrollBarVisibility")?.Value);
        Assert.Equal("Add account", NamedElement(elements, "HeadingText").Attribute("Text")?.Value);
        Assert.Equal("Cancel", NamedElement(elements, "CancelButton").Attribute("Content")?.Value);
        Assert.Equal("Add account", NamedElement(elements, "ConfirmButton").Attribute("Content")?.Value);
        Assert.Equal("Done", NamedElement(elements, "DoneButton").Attribute("Content")?.Value);
        Assert.Equal(
            "Collapsed",
            NamedElement(elements, "DoneButton").Attribute("Visibility")?.Value);
        Assert.DoesNotContain(
            elements,
            element => element.Attribute(XName.Get("Name", XamlNamespace))?.Value == "BackButton");

        var shellBehaviorSource = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentShell.xaml.cs");
        Assert.Contains("new EnrollmentDialogChrome(", shellBehaviorSource, StringComparison.Ordinal);
        Assert.Contains("CloseRequested?.Invoke", shellBehaviorSource, StringComparison.Ordinal);
        Assert.Contains("CancelRequested?.Invoke", shellBehaviorSource, StringComparison.Ordinal);
        Assert.Contains("ConfirmRequested?.Invoke", shellBehaviorSource, StringComparison.Ordinal);
        Assert.Contains("DoneRequested?.Invoke", shellBehaviorSource, StringComparison.Ordinal);
        Assert.Contains("SettingsDialogAnnouncer.Announce(ErrorTextBlock, message)", shellBehaviorSource, StringComparison.Ordinal);
        Assert.Contains("_ = focusTarget.Focus();", shellBehaviorSource, StringComparison.Ordinal);
        Assert.Contains("element.BringIntoView();", shellBehaviorSource, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.LiveSetting", ReadTrayXaml("EnrollmentShell.xaml"), StringComparison.Ordinal);

        foreach (var window in new[] { "AddAccountWindow.xaml", "CodexAccountDialog.xaml", "OpenCodeGoAccountDialog.xaml" })
        {
            var xaml = ReadTrayXaml(window);
            Assert.Contains("EnrollmentShell", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("BackButton", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("ContinueButton", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("ToolTip=\"", xaml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EnrollmentStylesProvideDynamicThemeTokensFocusAndSelectedStates()
    {
        var stylesText = ReadTrayXaml("EnrollmentStyles.xaml");
        var styles = XDocument.Parse(stylesText);
        Assert.Contains(
            "Source=\"/BaboJUPulse;component/Tray/SettingsStyles.xaml\"",
            stylesText,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Status.Caution", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("Icon.Warning", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("StaticResource Brush.", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("SystemColors.", stylesText, StringComparison.Ordinal);
        Assert.DoesNotContain("#", stylesText, StringComparison.Ordinal);
        foreach (var key in new[]
                 {
                     "EnrollmentWindowBorder",
                     "EnrollmentHeaderBar",
                     "EnrollmentCloseIconButton",
                     "EnrollmentFooterBar",
                     "EnrollmentProviderListBox",
                     "EnrollmentProviderTile",
                     "EnrollmentNoticeCard",
                     "EnrollmentDetailsExpander",
                     "EnrollmentDetailsHeaderToggle",
                     "EnrollmentStatusText",
                     "EnrollmentDetailBody",
                     "EnrollmentDetailBlockTemplate",
                 })
        {
            Assert.Contains(
                styles.Descendants(),
                element => element.Attribute(XName.Get("Key", XamlNamespace))?.Value == key);
        }

        AssertProviderTileStyle(styles);
        AssertProviderListStyle(styles);
        AssertDetailsExpanderStyle(styles);
    }

    private static void AssertProviderTileStyle(XDocument styles)
    {
        var tile = FindKeyedElement(styles, "EnrollmentProviderTile");
        var styleSetters = tile.Elements().Where(element => element.Name.LocalName == "Setter").ToArray();
        Assert.Contains(styleSetters, setter =>
            setter.Attribute("Property")?.Value == "IsEnabled" &&
            setter.Attribute("Value")?.Value == "{Binding CanSelect}");
        Assert.Contains(styleSetters, setter =>
            setter.Attribute("Property")?.Value == "AutomationProperties.Name" &&
            setter.Attribute("Value")?.Value == "{Binding Presentation.DisplayName}");
        Assert.Contains(styleSetters, setter =>
            setter.Attribute("Property")?.Value == "AutomationProperties.HelpText" &&
            setter.Attribute("Value")?.Value == "{Binding Reason}");
        Assert.Contains(styleSetters, setter =>
            setter.Attribute("Property")?.Value == "Width" &&
            setter.Attribute("Value")?.Value == "100");
        Assert.Contains(styleSetters, setter =>
            setter.Attribute("Property")?.Value == "FocusVisualStyle" &&
            setter.Attribute("Value")?.Value == "{x:Null}");

        var template = tile.Descendants().Single(element => element.Name.LocalName == "ControlTemplate");
        var templateText = template.ToString();
        foreach (var required in new[]
                 {
                     "TileReason",
                     "{Binding Reason}",
                     "SelectedMark",
                     "FocusRing",
                     "{DynamicResource Brush.Surface.CardHover}",
                     "{DynamicResource Brush.Surface.CardSelected}",
                     "{DynamicResource Brush.Action.Primary}",
                     "{DynamicResource Brush.Border.FocusOnSelected}",
                     "{DynamicResource Brush.Text.Disabled}",
                     "{DynamicResource Brush.Surface.SubtleFill}",
                 })
        {
            Assert.Contains(required, templateText, StringComparison.Ordinal);
        }

        AssertProviderTileFocusContract(template);
    }

    private static void AssertProviderTileFocusContract(XElement template)
    {
        var focusTrigger = template.Descendants().Single(element =>
            element.Name.LocalName == "MultiDataTrigger" &&
            element.Descendants().Any(condition =>
                condition.Name.LocalName == "Condition" &&
                condition.Attribute("Binding")?.Value?.Contains(
                    "SettingsFocusCues.ShowCues",
                    StringComparison.Ordinal) == true));
        var conditions = focusTrigger.Descendants()
            .Where(element => element.Name.LocalName == "Condition")
            .ToArray();
        Assert.Equal(3, conditions.Length);
        Assert.All(conditions, condition => Assert.Equal("True", condition.Attribute("Value")?.Value));
        var bindings = conditions
            .Select(condition => condition.Attribute("Binding")?.Value ?? string.Empty)
            .ToArray();
        Assert.Contains(
            bindings,
            binding => binding == "{Binding IsKeyboardFocused, RelativeSource={RelativeSource Self}}");
        Assert.Contains(
            bindings,
            binding => binding == "{Binding Path=(local:SettingsFocusCues.ShowCues), RelativeSource={RelativeSource Self}}");
        Assert.Contains(
            bindings,
            binding => binding == "{Binding IsEnabled, RelativeSource={RelativeSource Self}}");
        Assert.DoesNotContain(
            bindings,
            binding => binding.Contains("TemplatedParent", StringComparison.Ordinal));
        var focusSetter = focusTrigger.Elements()
            .Single(element => element.Name.LocalName == "Setter");
        Assert.Equal("FocusRing", focusSetter.Attribute("TargetName")?.Value);
        Assert.Equal("Visibility", focusSetter.Attribute("Property")?.Value);
        Assert.Equal("Visible", focusSetter.Attribute("Value")?.Value);

        AssertSelectedFocusRing(template);
    }

    private static void AssertSelectedFocusRing(XElement template)
    {
        var selectedTrigger = template.Descendants().Single(element =>
            element.Name.LocalName == "Trigger" &&
            element.Attribute("Property")?.Value == "IsSelected" &&
            element.Attribute("Value")?.Value == "True");
        var selectedSetters = selectedTrigger.Elements()
            .Where(element => element.Name.LocalName == "Setter")
            .ToArray();
        Assert.Contains(
            selectedSetters,
            setter => setter.Attribute("TargetName")?.Value == "FocusRing" &&
                setter.Attribute("Property")?.Value == "BorderBrush" &&
                setter.Attribute("Value")?.Value == "{DynamicResource Brush.Border.FocusOnSelected}");
        Assert.Contains(
            selectedSetters,
            setter => setter.Attribute("TargetName")?.Value == "SelectedMark" &&
                setter.Attribute("Property")?.Value == "Visibility" &&
                setter.Attribute("Value")?.Value == "Visible");
        var focusRing = template.Descendants()
            .Single(element => Named(element) == "FocusRing");
        Assert.Equal(
            "{DynamicResource Brush.Border.Focus}",
            focusRing.Attribute("BorderBrush")?.Value);
        Assert.Equal("2", focusRing.Attribute("BorderThickness")?.Value);
    }

    private static void AssertProviderListStyle(XDocument styles)
    {
        var list = FindKeyedElement(styles, "EnrollmentProviderListBox");
        Assert.Contains(
            list.Descendants(),
            element => element.Name.LocalName == "WrapPanel" &&
                element.Attribute("Orientation")?.Value == "Horizontal");
        var setters = list.Elements().Where(element => element.Name.LocalName == "Setter").ToArray();
        Assert.Contains(setters, setter =>
            setter.Attribute("Property")?.Value == "ScrollViewer.HorizontalScrollBarVisibility" &&
            setter.Attribute("Value")?.Value == "Disabled");
        Assert.Contains(setters, setter =>
            setter.Attribute("Property")?.Value == "ItemContainerStyle" &&
            setter.Attribute("Value")?.Value == "{StaticResource EnrollmentProviderTile}");
    }

    private static void AssertDetailsExpanderStyle(XDocument styles)
    {
        var details = FindKeyedElement(styles, "EnrollmentDetailsExpander");
        Assert.Contains(
            details.Descendants(),
            element => element.Name.LocalName == "ToggleButton" &&
                Named(element) == "HeaderSite");
        Assert.Contains(
            details.Descendants(),
            element => element.Name.LocalName == "ContentPresenter" &&
                Named(element) == "ExpandSite");
    }

    [Fact]
    public void PresentationCatalogKeepsFullNamesFixedOrderAndNeutralSafetyCopy()
    {
        var expectedNames = new[] { "Codex", "Claude Code", "OpenCode Go", "Antigravity" };
        var ids = new[]
        {
            new ProviderId("codex"),
            new ProviderId("claude-code"),
            new ProviderId("opencode-go"),
            new ProviderId("antigravity"),
        };
        Assert.Equal(
            ids,
            AddAccountAvailabilityProjector.OrderedProviderIds.ToArray());
        var presentations = ids
            .Select(id => EnrollmentPresentation.Describe(id, id.Value, "detail"))
            .ToArray();
        Assert.Equal(
            expectedNames,
            presentations.Select(presentation => presentation.DisplayName).ToArray());

        var styles = XDocument.Parse(ReadTrayXaml("EnrollmentStyles.xaml"));
        var icons = XDocument.Parse(TrackedFiles.ReadText("src/BaboJUPulse/Themes/Icons.xaml"));
        var geometryKeys = GeometryKeys(styles)
            .Concat(GeometryKeys(icons))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var presentation in presentations)
        {
            Assert.Contains(presentation.ProviderIconKey, geometryKeys);
            foreach (var fact in presentation.Facts)
            {
                Assert.Contains(fact.IconKey, geometryKeys);
            }
        }

        var claude = EnrollmentPresentation.Describe(ids[1], "Claude Code", "detail");
        Assert.Contains("project-local", DetailsText(claude), StringComparison.Ordinal);
        Assert.Contains("managed statusLine", DetailsText(claude), StringComparison.Ordinal);
        Assert.Contains("Shared credentials", DetailsText(claude), StringComparison.Ordinal);
        Assert.Contains("stop old sessions, remove this account, and enroll again", DetailsText(claude), StringComparison.Ordinal);
        Assert.Contains("never reuse the old capture generation", DetailsText(claude), StringComparison.Ordinal);

        var openCode = EnrollmentPresentation.Describe(ids[2], "OpenCode Go", "detail");
        Assert.Contains("Windows Credential Manager", DetailsText(openCode), StringComparison.Ordinal);
        Assert.Contains("https://opencode.ai/inference/go/v1/usage", DetailsText(openCode), StringComparison.Ordinal);
        Assert.Contains("Usage: Read", DetailsText(openCode), StringComparison.Ordinal);
        Assert.Contains("current Windows user and machine", openCode.FullConsent, StringComparison.Ordinal);

        var antigravity = EnrollmentPresentation.Describe(ids[3], "Antigravity", "detail");
        Assert.Contains("Manual Refresh only", DetailsText(antigravity), StringComparison.Ordinal);
        Assert.Contains("No background quota or recovery alerts", DetailsText(antigravity), StringComparison.Ordinal);
        Assert.Contains("Close all Antigravity sessions before each Refresh", DetailsText(antigravity), StringComparison.Ordinal);
        Assert.Contains("current CLI sign-in is not verified", DetailsText(antigravity), StringComparison.Ordinal);
        Assert.Contains("remove and re-enroll", antigravity.FullConsent, StringComparison.Ordinal);
        Assert.DoesNotContain("1.5.27", DetailsText(antigravity), StringComparison.Ordinal);

        var codex = EnrollmentPresentation.Describe(ids[0], "Codex", "detail");
        Assert.Contains("Windows-native", DetailsText(codex), StringComparison.Ordinal);
        Assert.Contains("Leave blank only for the first Codex account", DetailsText(codex), StringComparison.Ordinal);
        Assert.Contains("app-server", DetailsText(codex), StringComparison.Ordinal);
    }

    [Fact]
    public void EditorsAreCompactInlineControlsWithFullAccessibilityAndVisibleSafety()
    {
        var specs = new (string Editor, string Provider, string RequiredField, string ConsentBound, string[] Labels)[]
        {
            (
                "CodexEnrollmentEditor",
                "codex",
                "ExecutablePathTextBox",
                "ConsentCheckBox",
                ["Codex executable (required)", "Codex home (optional)", "Account alias (required)"]),
            (
                "ClaudeCodeEnrollmentEditor",
                "claude-code",
                "ConfigDirectoryTextBox",
                "ConsentCheckBox",
                ["Claude Code configuration directory (required)", "Account alias (required)"]),
            (
                "OpenCodeGoEnrollmentEditor",
                "opencode-go",
                "AliasTextBox",
                "ConsentCheckBox",
                ["Account alias (required)", "OpenCode Go API key (required)"]),
            (
                "AntigravityEnrollmentEditor",
                "antigravity",
                "ExecutablePathTextBox",
                "ConsentCheckBox",
                ["Account alias (required)", "Antigravity CLI executable (required)"]),
        };

        foreach (var spec in specs)
        {
            var xaml = ReadTrayXaml($"{spec.Editor}.xaml");
            var document = XDocument.Parse(xaml);
            var root = document.Root;
            Assert.NotNull(root);
            Assert.Equal("UserControl", root.Name.LocalName);
            Assert.DoesNotContain("BackButton", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("ContinueButton", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("EnrollmentChip", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("Text=\"Account\"", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("ToolTip=\"", xaml, StringComparison.Ordinal);
            foreach (var label in spec.Labels)
            {
                Assert.Contains(label, xaml, StringComparison.Ordinal);
            }

            Assert.Contains(spec.RequiredField, xaml, StringComparison.Ordinal);
            var consent = NamedElement(document.Descendants(), spec.ConsentBound);
            Assert.Equal("{Binding ShortConsent}", consent.Attribute("AutomationProperties.Name")?.Value);
            foreach (var control in document.Descendants().Where(element =>
                         element.Name.LocalName is "TextBox" or "PasswordBox" or "CheckBox"))
            {
                Assert.False(
                    string.IsNullOrWhiteSpace(control.Attribute("AutomationProperties.Name")?.Value));
                Assert.False(
                    string.IsNullOrWhiteSpace(control.Attribute("AutomationProperties.HelpText")?.Value));
            }

            var source = TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{spec.Editor}.xaml.cs");
            Assert.Contains("IEnrollmentEditor", source, StringComparison.Ordinal);
            Assert.Contains("EnrollmentEditorSupport", source, StringComparison.Ordinal);
            Assert.Contains("Dispose()", source, StringComparison.Ordinal);
            Assert.Contains("InputChanged", source, StringComparison.Ordinal);
            Assert.Contains("ProviderId ProviderId =>", source, StringComparison.Ordinal);
            Assert.DoesNotContain("MessageBox", source, StringComparison.Ordinal);
            Assert.DoesNotContain("Trace.", source, StringComparison.Ordinal);
            Assert.DoesNotContain("MessageBox", source, StringComparison.Ordinal);
        }

        var codexXaml = ReadTrayXaml("CodexEnrollmentEditor.xaml");
        Assert.Contains(
            "Blank only for the first default account; additional accounts need a distinct existing home.",
            codexXaml,
            StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name=\"Codex home (optional)\"", codexXaml, StringComparison.Ordinal);

        var claudeXaml = ReadTrayXaml("ClaudeCodeEnrollmentEditor.xaml");
        Assert.Contains("Subscription not verified.", claudeXaml, StringComparison.Ordinal);
        Assert.Contains("does not launch Claude Code", claudeXaml, StringComparison.Ordinal);

        var openCodeXaml = ReadTrayXaml("OpenCodeGoEnrollmentEditor.xaml");
        Assert.Contains("Workspace not verified.", openCodeXaml, StringComparison.Ordinal);
        Assert.Contains("Windows Credential Manager", openCodeXaml, StringComparison.Ordinal);
        Assert.Contains("Usage: Read", openCodeXaml, StringComparison.Ordinal);

        var antigravityXaml = ReadTrayXaml("AntigravityEnrollmentEditor.xaml");
        Assert.Contains("Manual Refresh only. No background quota or recovery alerts.", antigravityXaml, StringComparison.Ordinal);
        Assert.Contains("Close all Antigravity sessions before each Refresh.", antigravityXaml, StringComparison.Ordinal);
        Assert.Contains("The current CLI sign-in is not verified.", antigravityXaml, StringComparison.Ordinal);
        Assert.Contains("remove and re-enroll", antigravityXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void SelectionEditorHostAndFactoryKeepOneActiveFreshEditor()
    {
        var selection = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountSelectionView.cs");
        Assert.Contains("_listBox.SelectionChanged += OnSelectionChanged;", selection, StringComparison.Ordinal);
        Assert.Contains("_listBox.PreviewKeyDown += OnPreviewKeyDown;", selection, StringComparison.Ordinal);
        Assert.Contains("!option.CanSelect", selection, StringComparison.Ordinal);
        Assert.Contains("RestoreSelection(state);", selection, StringComparison.Ordinal);
        Assert.Contains("_coordinator.Select(option.ProviderId)", selection, StringComparison.Ordinal);
        Assert.Contains("case Key.Left:", selection, StringComparison.Ordinal);
        Assert.Contains("case Key.Up:", selection, StringComparison.Ordinal);
        Assert.Contains("case Key.Right:", selection, StringComparison.Ordinal);
        Assert.Contains("case Key.Down:", selection, StringComparison.Ordinal);
        Assert.Contains("case Key.Space:", selection, StringComparison.Ordinal);
        Assert.Contains("case Key.Enter:", selection, StringComparison.Ordinal);
        Assert.Contains("e.Handled = true;", selection, StringComparison.Ordinal);
        Assert.Contains("internal void Detach()", selection, StringComparison.Ordinal);
        Assert.Contains("_listBox.SelectionChanged -= OnSelectionChanged;", selection, StringComparison.Ordinal);
        Assert.Contains("_listBox.PreviewKeyDown -= OnPreviewKeyDown;", selection, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", selection, StringComparison.Ordinal);
        Assert.DoesNotContain("Window.Closed", selection, StringComparison.Ordinal);
        Assert.DoesNotContain("Owner", selection, StringComparison.Ordinal);

        var factory = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountEditorFactory.cs");
        var host = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountEditorHost.cs");
        Assert.Contains("CodexEnrollmentEditor", factory, StringComparison.Ordinal);
        Assert.Contains("ClaudeCodeEnrollmentEditor", factory, StringComparison.Ordinal);
        Assert.Contains("OpenCodeGoEnrollmentEditor", factory, StringComparison.Ordinal);
        Assert.Contains("AntigravityEnrollmentEditor", factory, StringComparison.Ordinal);
        Assert.Contains("IEnrollmentEditor? _editor;", host, StringComparison.Ordinal);
        Assert.Contains("_editor = AddAccountEditorFactory.Create(selectedOption.ProviderId);", host, StringComparison.Ordinal);
        Assert.Contains("_provider != selectedOption.ProviderId", host, StringComparison.Ordinal);
        Assert.Contains("_epoch != state.EditorEpoch", host, StringComparison.Ordinal);
        Assert.Contains("editor.Dispose();", host, StringComparison.Ordinal);
        Assert.Contains("_host.Content = null;", host, StringComparison.Ordinal);
        Assert.Contains("_host.Content = editor.View;", host, StringComparison.Ordinal);
        Assert.Contains("editor.PrepareForShow();", host, StringComparison.Ordinal);
        Assert.Contains("editor.InputChanged -= OnEditorInputChanged;", host, StringComparison.Ordinal);
        Assert.Contains("EnrollmentShellPresenter.ResetDetails(_shell);", host, StringComparison.Ordinal);

        var support = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentEditorSupport.cs");
        Assert.Contains("_discovery?.Detach();", support, StringComparison.Ordinal);
        Assert.Contains("textBox.TextChanged -= OnTextChanged;", support, StringComparison.Ordinal);
        Assert.Contains("textBox.Text = string.Empty;", support, StringComparison.Ordinal);
        Assert.Contains("passwordBox.PasswordChanged -= OnPasswordChanged;", support, StringComparison.Ordinal);
        Assert.Contains("passwordBox.Password = string.Empty;", support, StringComparison.Ordinal);
        Assert.Contains("_consentCheckBox.Checked -= OnConsentChanged;", support, StringComparison.Ordinal);
        Assert.Contains("_consentCheckBox.Unchecked -= OnConsentChanged;", support, StringComparison.Ordinal);
        Assert.Contains("_consentCheckBox.IsChecked = false;", support, StringComparison.Ordinal);
        Assert.Contains("if (_disposed)", support, StringComparison.Ordinal);
        Assert.DoesNotContain("Window.Closed", support, StringComparison.Ordinal);
    }

    [Fact]
    public void OpenCodeGoKeyStaysInMountedPasswordBoxAndBufferIsZeroed()
    {
        var input = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogInput.cs");
        var hasKey = MethodBody(input, "HasOpenCodeKey");
        Assert.Contains("using var secret = keyBox.SecurePassword;", hasKey, StringComparison.Ordinal);
        Assert.Contains("return secret.Length > 0;", hasKey, StringComparison.Ordinal);
        Assert.DoesNotContain(".Password", hasKey, StringComparison.Ordinal);
        var copyKey = MethodBody(input, "TryCopyOpenCodeKey");
        Assert.Contains("var password = keyBox.Password;", copyKey, StringComparison.Ordinal);
        Assert.Contains("key = Encoding.UTF8.GetBytes(password);", copyKey, StringComparison.Ordinal);
        Assert.Contains("keyBox.Password = string.Empty;", copyKey, StringComparison.Ordinal);

        var editor = TrackedFiles.ReadText("src/BaboJUPulse/Tray/OpenCodeGoEnrollmentEditor.xaml.cs");
        var required = MethodText(editor, "HasRequiredFields");
        Assert.Contains("EnrollmentDialogInput.HasOpenCodeKey(KeyPasswordBox)", required, StringComparison.Ordinal);
        Assert.DoesNotContain(".Password", required, StringComparison.Ordinal);
        Assert.Contains("invalidatesConsent: true", editor, StringComparison.Ordinal);
        Assert.Contains("EnrollmentDialogInput.TryCopyOpenCodeKey(KeyPasswordBox, out key)", editor, StringComparison.Ordinal);
        Assert.DoesNotContain("Binding", editor, StringComparison.Ordinal);
        Assert.DoesNotContain("Trace.", editor, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", editor, StringComparison.Ordinal);

        var submission = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountProviderSubmission.cs");
        Assert.Contains("EnrollmentDialogInput.TryCopyOpenCodeKey(", submission, StringComparison.Ordinal);
        Assert.Contains("CryptographicOperations.ZeroMemory(key);", submission, StringComparison.Ordinal);
        Assert.Contains("finally", submission, StringComparison.Ordinal);
        Assert.Contains("editor.HandleSubmissionFailure();", submission, StringComparison.Ordinal);
        Assert.DoesNotContain("Password =", submission, StringComparison.Ordinal);
        Assert.DoesNotContain("Trace.", submission, StringComparison.Ordinal);

        var coordinator = TrackedFiles.ReadText("src/BaboJUPulse.Core/Presentation/AddAccountFlowCoordinator.cs");
        Assert.DoesNotContain("Password", coordinator, StringComparison.Ordinal);
        Assert.DoesNotContain("KeyPassword", coordinator, StringComparison.Ordinal);
        Assert.DoesNotContain("Clipboard", coordinator, StringComparison.Ordinal);
        Assert.DoesNotContain("System.Windows", coordinator, StringComparison.Ordinal);

        var availability = TrackedFiles.ReadText("src/BaboJUPulse.Core/Presentation/AddAccountAvailability.cs");
        var accountManager = TrackedFiles.ReadText("src/BaboJUPulse/Accounts/AccountManager.cs");
        Assert.Contains("AddAccountAvailabilityProjector.Project", accountManager, StringComparison.Ordinal);
        Assert.Contains("GetAddAccountAvailabilityAsync", accountManager, StringComparison.Ordinal);
        Assert.Contains("Already added", availability, StringComparison.Ordinal);
        Assert.Contains("Limit of 32 accounts reached", availability, StringComparison.Ordinal);
        Assert.Contains("Account collection unavailable", availability, StringComparison.Ordinal);
        Assert.Contains("OrderedProviderIds", availability, StringComparison.Ordinal);
        Assert.DoesNotContain("GetAvailableProvidersAsync", accountManager, StringComparison.Ordinal);
    }

    [Fact]
    public void FlowAndSetupOutcomesPreserveResultMappingAndFixedStandaloneFlows()
    {
        var flow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ProviderEnrollmentFlow.cs");
        Assert.Contains("_addSubmission.SubmitAsync(providerId, editor, cancellationToken)", flow, StringComparison.Ordinal);
        Assert.Contains("new CodexAccountDialog", flow, StringComparison.Ordinal);
        Assert.Contains("CodexAccountEnrollmentRequests.FromConfiguration(configuration)", flow, StringComparison.Ordinal);
        Assert.Contains("EnrollmentDialogMessages.ConfirmReplaceKey(_promptHost, _owner)", flow, StringComparison.Ordinal);
        Assert.Contains("_promptHost = promptHost;", flow, StringComparison.Ordinal);
        Assert.Contains("_accountManager.RemoveAsync(accountId, cancellationToken)", flow, StringComparison.Ordinal);
        Assert.Contains("if (!removed.IsSuccess)", flow, StringComparison.Ordinal);
        Assert.Contains("new OpenCodeGoAccountDialog", flow, StringComparison.Ordinal);
        Assert.Contains("dialog.TakeConfirmedSubmission();", flow, StringComparison.Ordinal);
        Assert.Contains("using (submission)", flow, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", flow, StringComparison.Ordinal);
        Assert.DoesNotContain("CreateAddDraft", flow, StringComparison.Ordinal);
        Assert.DoesNotContain("EnrollAddAsync", flow, StringComparison.Ordinal);
        Assert.DoesNotContain("allowBack", flow, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowAntigravity", flow, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowClaudeCodeInstallation", flow, StringComparison.Ordinal);

        var messages = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogMessages.cs");
        Assert.Contains("Replace this key? BaboJUPulse removes the current account", messages, StringComparison.Ordinal);
        Assert.Contains("BaboJUPulse never performs that action.", messages, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", messages, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowAntigravityEnrollment", messages, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowClaudeCodeInstallation", messages, StringComparison.Ordinal);

        var claudeRequests = TrackedFiles.ReadText("src/BaboJUPulse/Accounts/ClaudeCodeAccountEnrollmentRequests.cs");
        Assert.Contains("CreateSetupPresentation(", claudeRequests, StringComparison.Ordinal);
        Assert.Contains("ClaudeCodeSetupPresentation.Create(configuration, committedAccountId)", claudeRequests, StringComparison.Ordinal);
        Assert.DoesNotContain("CreateInstallationMessage", claudeRequests, StringComparison.Ordinal);
        Assert.DoesNotContain("Environment.NewLine", claudeRequests, StringComparison.Ordinal);

        var antigravityRequests = TrackedFiles.ReadText("src/BaboJUPulse/Accounts/AntigravityAccountEnrollmentRequests.cs");
        Assert.DoesNotContain("CreateEnrollmentMessage", antigravityRequests, StringComparison.Ordinal);
        Assert.DoesNotContain("Environment.NewLine", antigravityRequests, StringComparison.Ordinal);

        var mapper = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountResultMapper.cs");
        Assert.Contains("_accountManager.GetConfiguration(accountId)", mapper, StringComparison.Ordinal);
        Assert.Contains("ClaudeCodeAccountEnrollmentRequests.CreateSetupPresentation(", mapper, StringComparison.Ordinal);
        Assert.Contains("result.AccountId", mapper, StringComparison.Ordinal);
        Assert.Contains("AddAccountSubmissionResult.Committed(", mapper, StringComparison.Ordinal);
        Assert.Contains("AddAccountSubmissionResult.CleanupIncomplete(", mapper, StringComparison.Ordinal);
        Assert.Contains("AddAccountSubmissionResult.Failed(", mapper, StringComparison.Ordinal);
        Assert.DoesNotContain("Alias", mapper, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", mapper, StringComparison.Ordinal);

        var submission = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountProviderSubmission.cs");
        Assert.Contains("AddAccountResultMapper", submission, StringComparison.Ordinal);
        Assert.Contains("_mapper.Map(result, providerId)", submission, StringComparison.Ordinal);
        Assert.Contains("AddAccountSubmissionResult.Cancelled()", submission, StringComparison.Ordinal);
        Assert.Contains("AccountCleanupException", submission, StringComparison.Ordinal);
        Assert.Contains("AccountBindingService.IsExpectedLocalFailure", submission, StringComparison.Ordinal);
    }

    [Fact]
    public void ClaudeSetupScreenCopiesOnlyTemplateAndNeverRollsBackOrRepeatsEnrollment()
    {
        var setupView = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountClaudeSetupView.cs");
        AssertClaudeSetupViewSourceContract(setupView);

        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountWindowView.cs");
        AssertClaudeSetupWindowViewContract(view);
        var shell = XDocument.Parse(ReadTrayXaml("EnrollmentShell.xaml"));
        Assert.Equal(
            "Close setup. The Account stays added.",
            NamedElement(shell.Descendants(), "DoneButton").Attribute("AutomationProperties.HelpText")?.Value);

        var controller = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountWindowController.cs");
        Assert.Contains("if (state.Phase == AddAccountFlowPhase.ClaudeSetup)", controller, StringComparison.Ordinal);
        Assert.Contains("RequestDismiss();", controller, StringComparison.Ordinal);
        Assert.Contains("_coordinator.Dismiss()", controller, StringComparison.Ordinal);
        Assert.Contains("ConfirmAsync(state.EditorEpoch, _lifetimeToken)", controller, StringComparison.Ordinal);
        Assert.Contains("_view.FreezeActiveEditor();", controller, StringComparison.Ordinal);
        Assert.Contains("if (_closeDeferred &&", controller, StringComparison.Ordinal);
        Assert.Contains("if (state.Phase == AddAccountFlowPhase.Closed)", controller, StringComparison.Ordinal);
        Assert.Contains("_view.ShowBusyStatus();", controller, StringComparison.Ordinal);
        Assert.Contains("e.Cancel = true;", controller, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", controller, StringComparison.Ordinal);
    }

    [Fact]
    public void EnrollmentDiscoveryHasExplicitActivationDetachAndNoWindowLifetime()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDiscoveryView.cs");
        Assert.Contains("internal void Activate()", view, StringComparison.Ordinal);
        Assert.Contains("internal void Detach()", view, StringComparison.Ordinal);
        Assert.Contains("_detached = true;", view, StringComparison.Ordinal);
        Assert.Contains("if (_detached)", view, StringComparison.Ordinal);
        Assert.Contains("_targetTextBox.TextChanged -= OnTargetTextChanged;", view, StringComparison.Ordinal);
        Assert.Contains("_candidateComboBox.SelectionChanged -= OnCandidateSelectionChanged;", view, StringComparison.Ordinal);
        Assert.Contains("consentField.TextChanged -= OnConsentFieldTextChanged;", view, StringComparison.Ordinal);
        Assert.DoesNotContain("Closed +=", view, StringComparison.Ordinal);
        Assert.DoesNotContain("Window.Closed", view, StringComparison.Ordinal);
        var cancel = MethodBody(view, "void CancelDiscovery");
        Assert.Contains("pending.Cancel();", cancel, StringComparison.Ordinal);
        Assert.DoesNotContain("Dispose()", cancel, StringComparison.Ordinal);
        var run = MethodBody(view, "Task RunDiscoveryAsync");
        Assert.Contains("finally", run, StringComparison.Ordinal);
        Assert.Contains("cancellation.Dispose();", run, StringComparison.Ordinal);
        Assert.Contains("if (cancellation.IsCancellationRequested || _detached)", run, StringComparison.Ordinal);
        Assert.Contains("EnrollmentPathDiscovery.DiscoverAsync(", view, StringComparison.Ordinal);
        Assert.Contains("_field.ApplyDiscovery(generation, result)", view, StringComparison.Ordinal);
        Assert.Contains("_field.NoteUserEdit(_targetTextBox.Text)", view, StringComparison.Ordinal);
        Assert.Contains("TrackOptionalConsentField(TextBox textBox)", view, StringComparison.Ordinal);
        Assert.Contains("new EnrollmentConsentChangeTracker(textBox.Text)", view, StringComparison.Ordinal);
        Assert.Contains("InvalidateConsent()", view, StringComparison.Ordinal);
        Assert.DoesNotContain("Process.", view, StringComparison.Ordinal);
        Assert.DoesNotContain("File.Read", view, StringComparison.Ordinal);
        Assert.DoesNotContain("Credential", view, StringComparison.Ordinal);

        var codex = TrackedFiles.ReadText("src/BaboJUPulse/Tray/CodexEnrollmentEditor.xaml.cs");
        Assert.Contains("enableDiscovery: !isRebind", codex, StringComparison.Ordinal);
        Assert.Contains("if (!isRebind)", codex, StringComparison.Ordinal);
        Assert.Contains("ExecutablePathTextBox.IsReadOnly = true;", codex, StringComparison.Ordinal);
        Assert.Contains("BrowseExecutableButton.IsEnabled = false;", codex, StringComparison.Ordinal);
        Assert.Contains("I consent to start the selected Codex app server again and re-read quota for this account.", codex, StringComparison.Ordinal);

        var claude = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ClaudeCodeEnrollmentEditor.xaml.cs");
        Assert.Contains("EnrollmentDiscoveryView.ForClaudeCode(", claude, StringComparison.Ordinal);
        var antigravity = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AntigravityEnrollmentEditor.xaml.cs");
        Assert.Contains("EnrollmentDiscoveryView.ForAntigravity(", antigravity, StringComparison.Ordinal);
        var openCodeXaml = ReadTrayXaml("OpenCodeGoEnrollmentEditor.xaml");
        var openCode = TrackedFiles.ReadText("src/BaboJUPulse/Tray/OpenCodeGoEnrollmentEditor.xaml.cs");
        Assert.DoesNotContain("CandidatePanel", openCodeXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("CandidateComboBox", openCodeXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("EnrollmentDiscovery", openCode, StringComparison.Ordinal);

        var input = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogInput.cs");
        Assert.Contains("ValidateCodex(", input, StringComparison.Ordinal);
        Assert.Contains("ValidateClaudeCode(", input, StringComparison.Ordinal);
        Assert.Contains("ValidateOpenCodeGo(", input, StringComparison.Ordinal);
        Assert.Contains("ValidateAntigravity(", input, StringComparison.Ordinal);
        Assert.Contains("Path.IsPathFullyQualified", input, StringComparison.Ordinal);
        Assert.Contains("Directory.Exists", input, StringComparison.Ordinal);
        Assert.Contains("Encoding.UTF8.GetByteCount(password)", input, StringComparison.Ordinal);
        Assert.Contains("char.IsControl", input, StringComparison.Ordinal);
        Assert.Contains("char.IsWhiteSpace", input, StringComparison.Ordinal);
        Assert.Contains("Consent is required", input, StringComparison.Ordinal);
    }

    [Fact]
    public void CodexAddHomeChangesRequireFreshConsentWhileRebindRemainsReadOnly()
    {
        var codex = TrackedFiles.ReadText("src/BaboJUPulse/Tray/CodexEnrollmentEditor.xaml.cs");
        var rebindGuard = codex.IndexOf("if (!isRebind)", StringComparison.Ordinal);
        var homeRegistration = codex.IndexOf(
            "_discovery.TrackOptionalConsentField(CodexHomeTextBox);",
            StringComparison.Ordinal);
        Assert.True(rebindGuard >= 0 && homeRegistration > rebindGuard);
        Assert.Contains("CodexHomeTextBox.Text = dialog.FolderName;", codex, StringComparison.Ordinal);
        Assert.Contains("enableDiscovery: !isRebind", codex, StringComparison.Ordinal);
        Assert.Contains("CodexHomeTextBox.IsReadOnly = true;", codex, StringComparison.Ordinal);
        Assert.Contains("BrowseHomeButton.IsEnabled = false;", codex, StringComparison.Ordinal);

        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDiscoveryView.cs");
        var tracking = MethodBody(view, "void TrackOptionalConsentField");
        Assert.Contains("_consentFieldTextBox = textBox;", tracking, StringComparison.Ordinal);
        Assert.Contains("_consentFieldTracker = new EnrollmentConsentChangeTracker(textBox.Text);", tracking, StringComparison.Ordinal);
        Assert.Contains("textBox.TextChanged += OnConsentFieldTextChanged;", tracking, StringComparison.Ordinal);
        var changed = MethodBody(view, "void OnConsentFieldTextChanged");
        Assert.Contains("tracker.Observe(textBox.Text)", changed, StringComparison.Ordinal);
        Assert.Contains("InvalidateConsent();", changed, StringComparison.Ordinal);
        var invalidate = MethodBody(view, "void InvalidateConsent");
        Assert.Contains("if (!_detached && _consentCheckBox.IsChecked == true)", invalidate, StringComparison.Ordinal);
        Assert.Contains("_consentCheckBox.IsChecked = false;", invalidate, StringComparison.Ordinal);
        var detach = MethodBody(view, "void Detach");
        Assert.Contains("consentField.TextChanged -= OnConsentFieldTextChanged;", detach, StringComparison.Ordinal);
    }

    [Fact]
    public void NativeClosingNeverReentersCloseAndDeferredOutcomesRemainVisible()
    {
        var controller = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountWindowController.cs");
        Assert.Contains("private bool _inClosing;", controller, StringComparison.Ordinal);
        var apply = MethodBody(controller, "void ApplyState");
        var closedBranch = apply.IndexOf("if (state.Phase == AddAccountFlowPhase.Closed)", StringComparison.Ordinal);
        Assert.True(closedBranch >= 0);
        Assert.Contains("RequestCloseNow();", apply[closedBranch..], StringComparison.Ordinal);
        var deferredBranch = apply.LastIndexOf("_closeDeferred = false;", StringComparison.Ordinal);
        var render = apply.IndexOf("_view.RenderState(state);", deferredBranch, StringComparison.Ordinal);
        Assert.True(deferredBranch >= 0 && render > deferredBranch);
        var deferredBody = apply[deferredBranch..render];
        Assert.DoesNotContain("RequestCloseNow", deferredBody, StringComparison.Ordinal);
        Assert.DoesNotContain("_window.Close", deferredBody, StringComparison.Ordinal);

        var dismiss = MethodBody(controller, "bool TryDismissOrDefer");
        Assert.Contains("_coordinator.State.Phase != AddAccountFlowPhase.Committing", dismiss, StringComparison.Ordinal);
        Assert.Contains("_coordinator.Dismiss()", dismiss, StringComparison.Ordinal);
        Assert.Contains("_closeDeferred = true;", dismiss, StringComparison.Ordinal);
        Assert.Contains("_view.ShowBusyStatus();", dismiss, StringComparison.Ordinal);
        Assert.Contains("return false;", dismiss, StringComparison.Ordinal);

        var closeNow = MethodBody(controller, "void RequestCloseNow");
        Assert.Contains("if (_disposed || _allowClose || _inClosing)", closeNow, StringComparison.Ordinal);
        var closing = MethodBody(controller, "void OnClosing");
        Assert.Contains("if (_allowClose)", closing, StringComparison.Ordinal);
        Assert.Contains("_window.Dispatcher.HasShutdownStarted", closing, StringComparison.Ordinal);
        Assert.Contains("_inClosing = true;", closing, StringComparison.Ordinal);
        Assert.Contains("try", closing, StringComparison.Ordinal);
        Assert.Contains("if (TryDismissOrDefer())", closing, StringComparison.Ordinal);
        Assert.Contains("_allowClose = true;", closing, StringComparison.Ordinal);
        Assert.Contains("e.Cancel = true;", closing, StringComparison.Ordinal);
        Assert.Contains("finally", closing, StringComparison.Ordinal);
        Assert.Contains("_inClosing = false;", closing, StringComparison.Ordinal);
        Assert.DoesNotContain("_window.Close()", closing, StringComparison.Ordinal);
        Assert.DoesNotContain("RequestCloseNow()", closing, StringComparison.Ordinal);
    }

    [Fact]
    public void SharedActionHostGateRejectsOverlappingAddRequests()
    {
        var accountUi = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountUiController.cs");
        Assert.Contains("private readonly AddAccountInvocationGate _addAccountGate = new();", accountUi, StringComparison.Ordinal);
        var add = MethodBody(accountUi, "Task AddAccountAsync");
        Assert.Contains("if (!_addAccountGate.TryEnter())", add, StringComparison.Ordinal);
        Assert.Contains("return;", add, StringComparison.Ordinal);
        Assert.Contains("try", add, StringComparison.Ordinal);
        Assert.Contains("AccountAddFlow.AddAccountAsync(", add, StringComparison.Ordinal);
        Assert.Contains("finally", add, StringComparison.Ordinal);
        Assert.Contains("_addAccountGate.Exit();", add, StringComparison.Ordinal);
        var host = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountAddFlowHost.cs");
        Assert.Contains("if (_activeInvocation)", host, StringComparison.Ordinal);
        Assert.Contains("window.ShowDialog();", host, StringComparison.Ordinal);
        var addFlow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountAddFlow.cs");
        Assert.Contains("new AccountAddFlowHost(", addFlow, StringComparison.Ordinal);
        Assert.Contains("await host.RunAsync(cancellationToken)", addFlow, StringComparison.Ordinal);
    }

    [Fact]
    public void StandaloneReplacementTransfersKeyBeforeCloseAndClearsOnEveryPath()
    {
        var dialog = TrackedFiles.ReadText("src/BaboJUPulse/Tray/OpenCodeGoAccountDialog.xaml.cs");
        var confirm = MethodBody(dialog, "void OnConfirmRequested");
        var validate = confirm.IndexOf("_editor.Validate(Shell)", StringComparison.Ordinal);
        var copy = confirm.IndexOf("_editor.TryCopyKey(out var key)", StringComparison.Ordinal);
        var lease = confirm.IndexOf(
            "new OpenCodeGoReplacementSubmission(_editor.Alias, key)",
            StringComparison.Ordinal);
        var accepted = confirm.IndexOf("DialogResult = true;", StringComparison.Ordinal);
        Assert.True(validate >= 0 && validate < copy && copy < lease && lease < accepted);
        var take = MethodBody(dialog, "OpenCodeGoReplacementSubmission? TakeConfirmedSubmission");
        Assert.Contains("_confirmedSubmission = null;", take, StringComparison.Ordinal);
        var discard = MethodBody(dialog, "void DiscardConfirmedSubmission");
        Assert.Contains("_confirmedSubmission?.Dispose();", discard, StringComparison.Ordinal);
        Assert.Contains("_confirmedSubmission = null;", discard, StringComparison.Ordinal);
        var cancel = MethodBody(dialog, "void OnCancelRequested");
        Assert.Contains("DiscardConfirmedSubmission();", cancel, StringComparison.Ordinal);
        var dispose = MethodBody(dialog, "Dispose(bool disposing)");
        Assert.Contains("if (!_confirmedAccepted && _confirmedSubmission is not null)", dispose, StringComparison.Ordinal);
        Assert.Contains("_confirmedSubmission.Dispose();", dispose, StringComparison.Ordinal);
        Assert.DoesNotContain("DiscardConfirmedSubmission", dispose, StringComparison.Ordinal);

        var leaseSource = TrackedFiles.ReadText("src/BaboJUPulse/Tray/OpenCodeGoReplacementSubmission.cs");
        Assert.Contains("Interlocked.Exchange(ref _key, null)", leaseSource, StringComparison.Ordinal);
        Assert.Contains("CryptographicOperations.ZeroMemory(key);", leaseSource, StringComparison.Ordinal);
        Assert.Contains("ReadOnlyMemory<byte> Key", leaseSource, StringComparison.Ordinal);

        var flow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ProviderEnrollmentFlow.cs");
        var replacement = MethodBody(flow, "Task EnrollReplacementKeyAsync");
        var showed = replacement.IndexOf("if (dialog.ShowDialog() != true)", StringComparison.Ordinal);
        var discardOnReject = replacement.IndexOf(
            "dialog.DiscardConfirmedSubmission();",
            showed,
            StringComparison.Ordinal);
        var takeSubmission = replacement.IndexOf(
            "dialog.TakeConfirmedSubmission();",
            discardOnReject,
            StringComparison.Ordinal);
        var usingSubmission = replacement.IndexOf("using (submission)", takeSubmission, StringComparison.Ordinal);
        Assert.True(showed >= 0 && discardOnReject > showed && takeSubmission > discardOnReject && usingSubmission > takeSubmission);
        Assert.Contains("OpenCodeGoAccountEnrollmentRequests.Create(", replacement, StringComparison.Ordinal);
        Assert.Contains("submission.Alias", replacement, StringComparison.Ordinal);
        Assert.Contains("submission.Key", replacement, StringComparison.Ordinal);
        Assert.DoesNotContain("dialog.Alias", replacement, StringComparison.Ordinal);
        Assert.DoesNotContain("dialog.TryCopyKey", replacement, StringComparison.Ordinal);
        Assert.DoesNotContain("_runOperation", replacement[takeSubmission..usingSubmission], StringComparison.Ordinal);
    }

    [Fact]
    public void PlacementThemeAndWindowChromeContractsRemainIntact()
    {
        var workArea = TrackedFiles.ReadText("src/BaboJUPulse/Tray/DialogWorkArea.cs");
        Assert.Contains("internal static void Attach(Window window)", workArea, StringComparison.Ordinal);
        Assert.Contains("internal static void AttachCentered(Window window)", workArea, StringComparison.Ordinal);
        Assert.Contains("TrayPopupPositioner.CalculateCenteredForDialog(", workArea, StringComparison.Ordinal);
        Assert.DoesNotContain("WindowStartupLocation", workArea, StringComparison.Ordinal);

        var positioner = TrackedFiles.ReadText("src/BaboJUPulse/Tray/TrayPopupPositioner.cs");
        Assert.Contains("ResolveDialogMonitor(ownerHandle, dialogHandle)", positioner, StringComparison.Ordinal);
        Assert.Contains("CalculateCenteredOnMonitor(", positioner, StringComparison.Ordinal);

        foreach (var window in new[] { "AddAccountWindow", "CodexAccountDialog", "OpenCodeGoAccountDialog" })
        {
            var source = TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{window}.xaml.cs");
            Assert.Equal(1, CountOccurrences(source, "DialogWorkArea.AttachCentered(this);"));
            Assert.Equal(1, CountOccurrences(source, "SettingsFocusCues.Attach(this);"));
            Assert.DoesNotContain("DialogWorkArea.Attach(this);", source, StringComparison.Ordinal);
        }

        var settings = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialog.xaml.cs");
        Assert.Contains("DialogWorkArea.Attach(this);", settings, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogWorkArea.AttachCentered", settings, StringComparison.Ordinal);

        var host = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountAddFlowHost.cs");
        Assert.Contains("_attachDialogTheme(window);", host, StringComparison.Ordinal);
        Assert.Contains("window.ShowDialog();", host, StringComparison.Ordinal);
        Assert.Contains("if (_activeInvocation)", host, StringComparison.Ordinal);
        Assert.Contains("_showAccountCollectionNotice(status);", host, StringComparison.Ordinal);
        Assert.Contains("GetAddAccountAvailabilityAsync(cancellationToken)", host, StringComparison.Ordinal);
        Assert.Contains("SubmitActiveEditorAsync(", host, StringComparison.Ordinal);

        var flow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ProviderEnrollmentFlow.cs");
        Assert.Contains("_attachDialogTheme(dialog);", flow, StringComparison.Ordinal);
        Assert.Contains("dialog.ShowDialog()", flow, StringComparison.Ordinal);
        Assert.DoesNotContain("GetAvailableProvidersAsync", flow, StringComparison.Ordinal);

        var chrome = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDialogChrome.cs");
        Assert.Contains("e.Handled = true;", chrome, StringComparison.Ordinal);
        Assert.Contains("if (e.IsRepeat)", chrome, StringComparison.Ordinal);
        Assert.Contains("Key.Escape", chrome, StringComparison.Ordinal);
        Assert.Contains("DragMove()", chrome, StringComparison.Ordinal);
        Assert.Contains("FindAncestor<Button>", chrome, StringComparison.Ordinal);
        Assert.Contains("SettingsFocusCues.SuppressForProgrammaticFocus(_window);", chrome, StringComparison.Ordinal);
        var headerDrag = MethodBody(chrome, "OnHeaderMouseLeftButtonDown");
        Assert.Contains("e.ChangedButton != MouseButton.Left", headerDrag, StringComparison.Ordinal);
        Assert.Contains("e.ClickCount != 1", headerDrag, StringComparison.Ordinal);
        Assert.Contains("e.LeftButton != MouseButtonState.Pressed", headerDrag, StringComparison.Ordinal);
        Assert.Contains("catch (InvalidOperationException exception)", headerDrag, StringComparison.Ordinal);
        Assert.Contains("Trace.TraceWarning(", headerDrag, StringComparison.Ordinal);
        Assert.Contains("the dialog remains open", headerDrag, StringComparison.Ordinal);

        var details = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentDetailsController.cs");
        Assert.Contains("IsVisualDescendant(_scrollViewer, focused)", details, StringComparison.Ordinal);
        Assert.Contains("FocusHeader();", details, StringComparison.Ordinal);
        var presenter = TrackedFiles.ReadText("src/BaboJUPulse/Tray/EnrollmentStatusPresenter.cs");
        Assert.Contains("Brush.Status.Critical.Fill", presenter, StringComparison.Ordinal);
        Assert.Contains("Brush.Text.Accent", presenter, StringComparison.Ordinal);
        Assert.Contains("Brush.Status.Healthy.Fill", presenter, StringComparison.Ordinal);
        Assert.DoesNotContain("Caution", presenter, StringComparison.Ordinal);

        var standalone = TrackedFiles.ReadText("src/BaboJUPulse/Tray/CodexAccountDialog.xaml.cs");
        Assert.Contains("new CodexEnrollmentEditor(isRebind: true)", standalone, StringComparison.Ordinal);
        Assert.Contains("EnrollmentShellPresenter.ConfigurePrimary(Shell, \"Rebind\", \"Rebind account\")", standalone, StringComparison.Ordinal);
        Assert.DoesNotContain("AllowBack", standalone, StringComparison.Ordinal);
        Assert.DoesNotContain("BackButton", standalone, StringComparison.Ordinal);
        var openCodeDialog = TrackedFiles.ReadText("src/BaboJUPulse/Tray/OpenCodeGoAccountDialog.xaml.cs");
        Assert.Contains("new OpenCodeGoEnrollmentEditor()", openCodeDialog, StringComparison.Ordinal);
        Assert.Contains("OpenCodeGoReplacementSubmission? TakeConfirmedSubmission()", openCodeDialog, StringComparison.Ordinal);
        Assert.DoesNotContain("BackButton", openCodeDialog, StringComparison.Ordinal);
    }

    [Fact]
    public void AntigravityRefreshApprovalAndStandaloneRowsRemainPerAttempt()
    {
        var accountUi = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountUiController.cs");
        Assert.Contains("new AntigravityManualRefreshDialog", accountUi, StringComparison.Ordinal);
        Assert.Contains("CreateManualRefreshConfirmation(accountId)", accountUi, StringComparison.Ordinal);
        Assert.Contains("TryRequestManualRefresh(accountId, confirmation)", accountUi, StringComparison.Ordinal);
        Assert.Contains("Refresh is not available yet.", accountUi, StringComparison.Ordinal);
        Assert.Contains("ShowDialog()", accountUi, StringComparison.Ordinal);

        var host = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountAddFlowHost.cs");
        Assert.Contains("if (!_activeInvocation)", host, StringComparison.Ordinal);
        Assert.DoesNotContain("Refresh", host, StringComparison.Ordinal);
        Assert.DoesNotContain("AntigravityManualRefreshDialog", host, StringComparison.Ordinal);
        var addFlow = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountAddFlow.cs");
        Assert.DoesNotContain("Refresh", addFlow, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", addFlow, StringComparison.Ordinal);
    }

    [Fact]
    public void SelectionDetachIsIdempotentAndSuppressesLateSync()
    {
        var selection = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AddAccountSelectionView.cs");
        Assert.Contains("private bool _detached;", selection, StringComparison.Ordinal);
        Assert.Contains("if (_detached)", selection, StringComparison.Ordinal);
        Assert.Contains("_detached = true;", selection, StringComparison.Ordinal);
        var sync = MethodBody(selection, "void Sync");
        Assert.Contains("if (_detached)", sync, StringComparison.Ordinal);
        var detach = MethodBody(selection, "void Detach");
        Assert.Contains("if (_detached)", detach, StringComparison.Ordinal);
        Assert.Contains("_detached = true;", detach, StringComparison.Ordinal);
        Assert.Contains("_listBox.ItemsSource = null;", detach, StringComparison.Ordinal);
    }

    private static void AssertClaudeSetupViewSourceContract(string setupView)
    {
        var constructor = MethodBody(setupView, "AddAccountClaudeSetupView(");
        Assert.Contains("_copyButton.Click += OnCopyClick;", constructor, StringComparison.Ordinal);
        Assert.DoesNotContain("OnCopyClick(", constructor, StringComparison.Ordinal);
        var render = MethodBody(setupView, "void Render");
        var availableIf = render.IndexOf("if (_current.IsAvailable)", StringComparison.Ordinal);
        Assert.True(availableIf >= 0);
        var availableOpen = render.IndexOf('{', availableIf);
        var availableBranch = BracedBlock(render, availableOpen);
        var availableEnd = availableOpen + availableBranch.Length + 2;
        var renderPrefix = render[..availableIf];
        var unavailableBranch = render[availableEnd..];
        Assert.EndsWith("return;", availableBranch.TrimEnd(), StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(availableBranch, "return;"));
        var availableEnable = availableBranch.IndexOf("_copyButton.IsEnabled = true;", StringComparison.Ordinal);
        var availableReturn = availableBranch.LastIndexOf("return;", StringComparison.Ordinal);
        Assert.True(availableEnable >= 0 && availableEnable < availableReturn);
        Assert.Contains("_current = setup ?? ClaudeCodeSetupPresentation.Unavailable;", renderPrefix, StringComparison.Ordinal);
        Assert.Contains("_panel.DataContext = _current;", renderPrefix, StringComparison.Ordinal);
        Assert.Contains("_panel.Visibility = Visibility.Visible;", renderPrefix, StringComparison.Ordinal);
        Assert.Contains("_copyFeedback.Text = string.Empty;", renderPrefix, StringComparison.Ordinal);
        Assert.Contains("_copyFeedback.Visibility = Visibility.Collapsed;", renderPrefix, StringComparison.Ordinal);
        Assert.Contains("_unavailableText.Visibility = Visibility.Collapsed;", availableBranch, StringComparison.Ordinal);
        Assert.Contains("_availableBeforeCopy.Visibility = Visibility.Visible;", availableBranch, StringComparison.Ordinal);
        Assert.Contains("_availableAfterCopy.Visibility = Visibility.Visible;", availableBranch, StringComparison.Ordinal);
        Assert.Contains("_copyButton.IsEnabled = true;", availableBranch, StringComparison.Ordinal);
        Assert.DoesNotContain("_copyButton.IsEnabled = false;", availableBranch, StringComparison.Ordinal);
        Assert.DoesNotContain("_copyButton.Visibility", availableBranch, StringComparison.Ordinal);
        Assert.Contains("_unavailableText.Visibility = Visibility.Visible;", unavailableBranch, StringComparison.Ordinal);
        Assert.Contains("_availableBeforeCopy.Visibility = Visibility.Collapsed;", unavailableBranch, StringComparison.Ordinal);
        Assert.Contains("_availableAfterCopy.Visibility = Visibility.Collapsed;", unavailableBranch, StringComparison.Ordinal);
        Assert.Contains("_copyButton.IsEnabled = false;", unavailableBranch, StringComparison.Ordinal);
        Assert.DoesNotContain("_copyButton.IsEnabled = true;", unavailableBranch, StringComparison.Ordinal);
        Assert.DoesNotContain("_copyButton.Visibility", unavailableBranch, StringComparison.Ordinal);
        Assert.DoesNotContain("Clipboard", render, StringComparison.Ordinal);

        var clear = MethodBody(setupView, "void Clear");
        Assert.Contains("_current = null;", clear, StringComparison.Ordinal);
        Assert.Contains("_panel.DataContext = null;", clear, StringComparison.Ordinal);
        Assert.Contains("_panel.Visibility = Visibility.Collapsed;", clear, StringComparison.Ordinal);
        Assert.Contains("_unavailableText.Visibility = Visibility.Collapsed;", clear, StringComparison.Ordinal);
        Assert.Contains("_availableBeforeCopy.Visibility = Visibility.Visible;", clear, StringComparison.Ordinal);
        Assert.Contains("_availableAfterCopy.Visibility = Visibility.Visible;", clear, StringComparison.Ordinal);
        Assert.Contains("_copyButton.IsEnabled = false;", clear, StringComparison.Ordinal);
        Assert.Contains("_copyFeedback.Text = string.Empty;", clear, StringComparison.Ordinal);
        Assert.Contains("_copyFeedback.Visibility = Visibility.Collapsed;", clear, StringComparison.Ordinal);
        Assert.DoesNotContain("Clipboard", clear, StringComparison.Ordinal);

        Assert.Equal(2, CountOccurrences(setupView, "OnCopyClick"));
        Assert.Equal(1, CountOccurrences(setupView, "OnCopyClick("));
        Assert.DoesNotContain("OnCopyClick", render, StringComparison.Ordinal);
        Assert.DoesNotContain("OnCopyClick", clear, StringComparison.Ordinal);
        Assert.DoesNotContain("RaiseEvent", setupView, StringComparison.Ordinal);
        var copyClick = MethodBody(setupView, "void OnCopyClick");
        var guardIndex = copyClick.IndexOf(
            "if (_current is not { IsAvailable: true, CommandTemplate.Length: > 0 } setup)",
            StringComparison.Ordinal);
        var guardReturn = copyClick.IndexOf("return;", guardIndex, StringComparison.Ordinal);
        var clipboardWrite = copyClick.IndexOf("Clipboard.SetText(setup.CommandTemplate);", StringComparison.Ordinal);
        Assert.True(guardIndex >= 0 && guardReturn > guardIndex && clipboardWrite > guardReturn);
        Assert.Equal(1, CountOccurrences(setupView, "Clipboard."));
        Assert.Equal(1, CountOccurrences(setupView, "Clipboard.SetText"));
        Assert.Contains("Copied this Account's command template.", copyClick, StringComparison.Ordinal);
        Assert.Contains("exception is ExternalException or InvalidOperationException", copyClick, StringComparison.Ordinal);
        Assert.Contains("Couldn't copy. Select and copy the command manually.", copyClick, StringComparison.Ordinal);
        Assert.Contains("_copyFeedback.Visibility = Visibility.Visible;", copyClick, StringComparison.Ordinal);
        Assert.Contains("SettingsDialogAnnouncer.Announce(_copyFeedback, _copyFeedback.Text);", copyClick, StringComparison.Ordinal);
        Assert.DoesNotContain("Clipboard.Clear", setupView, StringComparison.Ordinal);
        Assert.DoesNotContain("Clipboard.Get", setupView, StringComparison.Ordinal);
        Assert.DoesNotContain("Clipboard.Contains", setupView, StringComparison.Ordinal);
        Assert.DoesNotContain("File.", setupView, StringComparison.Ordinal);
        Assert.DoesNotContain("Process.", setupView, StringComparison.Ordinal);
        Assert.DoesNotContain("MessageBox", setupView, StringComparison.Ordinal);
        Assert.DoesNotContain("Trace.", setupView, StringComparison.Ordinal);
        Assert.DoesNotContain("HttpClient", setupView, StringComparison.Ordinal);
        Assert.DoesNotContain("Credential", setupView, StringComparison.Ordinal);
        Assert.DoesNotContain("_templateLabel", setupView, StringComparison.Ordinal);
    }

    private static void AssertClaudeSetupWindowViewContract(string view)
    {
        var renderClaudeSetup = MethodBody(view, "void RenderClaudeSetup");
        Assert.Contains("_setupView.Render(setup);", renderClaudeSetup, StringComparison.Ordinal);
        Assert.Contains(
            "setup.IsAvailable ? \"Account added\" : setup.UnavailableMessage",
            renderClaudeSetup,
            StringComparison.Ordinal);
        Assert.Contains(
            "setup.IsAvailable ? EnrollmentStatusTone.Ready : EnrollmentStatusTone.Pending",
            renderClaudeSetup,
            StringComparison.Ordinal);
        Assert.Contains("cancelVisible: false", renderClaudeSetup, StringComparison.Ordinal);
        Assert.Contains("confirmVisible: false", renderClaudeSetup, StringComparison.Ordinal);
        Assert.Contains("doneVisible: true", renderClaudeSetup, StringComparison.Ordinal);
        Assert.Contains("EnrollmentShellPresenter.SetDoneEnabled(_shell, true);", renderClaudeSetup, StringComparison.Ordinal);
        Assert.Contains("_editorHost.Unmount();", renderClaudeSetup, StringComparison.Ordinal);
        Assert.Contains("_body.SetupAvailableBeforeCopy", view, StringComparison.Ordinal);
        Assert.Contains("_body.SetupAvailableAfterCopy", view, StringComparison.Ordinal);
        Assert.DoesNotContain("_body.SetupTemplateLabel", view, StringComparison.Ordinal);
        Assert.DoesNotContain("_body.SetupCommandTextBox", view, StringComparison.Ordinal);
    }

    private static void AssertClaudeSetupBodyContract(string bodyText)
    {
        var setup = XDocument.Parse(bodyText);
        var setupPanel = NamedElement(setup.Descendants(), "ClaudeSetupPanel");
        var commandTextBox = AssertClaudeSetupCommandContract(setup, bodyText);
        AssertClaudeSetupFlowOrder(setup, setupPanel, commandTextBox);
        AssertClaudeSetupGuidanceOrder(setupPanel);
        AssertClaudeSetupGuidanceBindings(setupPanel);
    }

    private static XElement AssertClaudeSetupCommandContract(XDocument setup, string bodyText)
    {
        var heading = NamedElement(setup.Descendants(), "SetupHeadingText");
        Assert.Equal("{Binding Heading}", heading.Attribute("Text")?.Value);
        Assert.Equal("Wrap", heading.Attribute("TextWrapping")?.Value);
        var commandTextBox = NamedElement(setup.Descendants(), "SetupCommandTextBox");
        Assert.Equal("True", commandTextBox.Attribute("IsReadOnly")?.Value);
        Assert.Equal("Claude Code forwarding command template", commandTextBox.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal("{Binding CommandTemplate, Mode=OneWay}", commandTextBox.Attribute("Text")?.Value);
        Assert.Equal("Wrap", commandTextBox.Attribute("TextWrapping")?.Value);
        Assert.Equal("Auto", commandTextBox.Attribute("ScrollViewer.VerticalScrollBarVisibility")?.Value);
        Assert.Equal("Disabled", commandTextBox.Attribute("ScrollViewer.HorizontalScrollBarVisibility")?.Value);
        var copyButton = NamedElement(setup.Descendants(), "CopySetupCommandButton");
        Assert.Equal("Copy forwarding command", copyButton.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal(
            "Copy only this Account's command template.",
            copyButton.Attribute("AutomationProperties.HelpText")?.Value);
        Assert.DoesNotContain("Forwarding command template", bodyText, StringComparison.Ordinal);
        return commandTextBox;
    }

    private static void AssertClaudeSetupFlowOrder(
        XDocument setup,
        XElement setupPanel,
        XElement commandTextBox)
    {
        var panelChildren = setupPanel.Elements().ToList();
        Assert.Equal(
            ClaudeSetupPanelChildOrder,
            panelChildren.Select(element => Named(element) ?? string.Empty).ToArray());
        var intro = NamedElement(setup.Descendants(), "SetupIntroText");
        var contextNotice = NamedElement(setup.Descendants(), "SetupContextNoticeText");
        var unavailableText = NamedElement(setup.Descendants(), "SetupUnavailableText");
        Assert.Equal(
            "{Binding IsAvailable, Converter={StaticResource BooleanToVisibilityConverter}}",
            intro.Attribute("Visibility")?.Value);
        Assert.Equal("{Binding UnavailableExplanation}", unavailableText.Attribute("Text")?.Value);
        Assert.Equal("Wrap", unavailableText.Attribute("TextWrapping")?.Value);
        Assert.True(
            unavailableText.Attribute("TextTrimming") is null ||
            unavailableText.Attribute("TextTrimming")?.Value == "None");
        Assert.Null(unavailableText.Attribute("Height"));
        Assert.Equal("Collapsed", unavailableText.Attribute("Visibility")?.Value);
        var setupElements = setupPanel.Descendants().ToList();
        var introIndex = setupElements.IndexOf(intro);
        var contextNoticeIndex = setupElements.IndexOf(contextNotice);
        var unavailableTextIndex = setupElements.IndexOf(unavailableText);
        Assert.True(introIndex >= 0 && introIndex < contextNoticeIndex);
        Assert.True(contextNoticeIndex < unavailableTextIndex);

        var beforeCopy = NamedElement(setup.Descendants(), "SetupAvailableBeforeCopy");
        var afterCopy = NamedElement(setup.Descendants(), "SetupAvailableAfterCopy");
        var copyRow = NamedElement(setup.Descendants(), "SetupCopyRow");
        var copyButton = NamedElement(setup.Descendants(), "CopySetupCommandButton");
        var copyFeedback = NamedElement(setup.Descendants(), "CopyFeedbackText");
        Assert.Contains(copyButton, copyRow.Descendants());
        Assert.Contains(copyFeedback, copyRow.Descendants());
        Assert.Null(copyRow.Attribute("Visibility"));
        Assert.Null(copyButton.Attribute("Visibility"));
        var beforeCopyText = beforeCopy.Elements()
            .Select(element => element.Attribute("Text")?.Value ?? string.Empty)
            .ToArray();
        Assert.Equal(ClaudeSetupBeforeCopyTextOrder, beforeCopyText);
        Assert.Equal(commandTextBox, beforeCopy.Elements().Last());
        var commandLabelIndex = setupElements.FindIndex(element =>
            element.Attribute("Text")?.Value == "2. Copy this Account's command");
        var commandTextBoxIndex = setupElements.IndexOf(commandTextBox);
        var copyRowIndex = setupElements.IndexOf(copyRow);
        Assert.True(commandLabelIndex >= 0);
        Assert.Equal(commandLabelIndex + 1, commandTextBoxIndex);
        Assert.Equal(commandTextBoxIndex + 1, copyRowIndex);
        Assert.True(setupElements.IndexOf(beforeCopy) < copyRowIndex);
        Assert.True(copyRowIndex < setupElements.IndexOf(afterCopy));
    }

    private static void AssertClaudeSetupGuidanceOrder(XElement setupPanel)
    {
        var afterCopy = NamedElement(setupPanel.Descendants(), "SetupAvailableAfterCopy");
        var afterCopyText = afterCopy.Elements()
            .Select(element => element.Attribute("Text")?.Value ?? string.Empty)
            .ToArray();
        Assert.Equal(ClaudeSetupAfterCopyTextOrder, afterCopyText);
    }

    private static void AssertClaudeSetupGuidanceBindings(XElement setupPanel)
    {
        var requiredSetupBindings = new[]
        {
            "{Binding UnavailableExplanation}",
            "{Binding ContextNotice}",
            "{Binding Intro}",
            "{Binding HelperInstruction}",
            "{Binding PlaceholderExplanation}",
            "{Binding DestinationInstruction}",
            "{Binding NewStatusLineInstruction}",
            "{Binding JsonHint}",
            "{Binding ExistingStatusLineInstruction}",
            "{Binding GuidePointer}",
            "{Binding ResultInstruction}",
            "{Binding WaitingHelp}",
            "{Binding ReceivedHelp}",
            "{Binding Limitations}",
            "{Binding Ownership}",
            "{Binding SwitchGuidance}",
        };
        foreach (var binding in requiredSetupBindings)
        {
            var element = setupPanel.Descendants().Single(candidate =>
                candidate.Attribute("Text")?.Value == binding);
            Assert.Equal("Wrap", element.Attribute("TextWrapping")?.Value);
            Assert.True(
                element.Attribute("TextTrimming") is null ||
                element.Attribute("TextTrimming")?.Value == "None");
            Assert.Null(element.Attribute("Height"));
        }
    }

    private static string DetailsText(ProviderEnrollmentPresentation presentation) =>
        string.Join(
            "\n",
            presentation.DetailsBlocks.Select(block =>
                string.IsNullOrEmpty(block.Heading)
                    ? block.Body
                    : $"{block.Heading}\n{block.Body}"));

    private static string ReadTrayXaml(string fileName) =>
        TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{fileName}");

    private static XElement NamedElement(IEnumerable<XElement> elements, string name) =>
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

    private static string? Named(XElement element) =>
        element.Attribute(XName.Get("Name", XamlNamespace))?.Value;

    private static string BracedBlock(string source, int openBrace)
    {
        Assert.True(openBrace >= 0 && openBrace < source.Length && source[openBrace] == '{');
        var depth = 0;
        for (var position = openBrace; position < source.Length; position++)
        {
            if (source[position] == '{')
            {
                depth++;
            }
            else if (source[position] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return source[(openBrace + 1)..position];
                }
            }
        }

        throw new InvalidOperationException("Unclosed block.");
    }

    private static string MethodBody(string source, string methodName)
    {
        var marker = methodName.Contains('(', StringComparison.Ordinal)
            ? $" {methodName}"
            : $" {methodName}(";
        var index = source.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(index >= 0, $"Method not found: {methodName}");
        var brace = source.IndexOf('{', index);
        Assert.True(brace >= 0, $"Method body not found: {methodName}");
        var depth = 0;
        for (var position = brace; position < source.Length; position++)
        {
            if (source[position] == '{')
            {
                depth++;
            }
            else if (source[position] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return source[(brace + 1)..position];
                }
            }
        }

        throw new InvalidOperationException($"Unclosed method body: {methodName}");
    }

    private static string MethodText(string source, string memberName)
    {
        var index = source.IndexOf(memberName, StringComparison.Ordinal);
        Assert.True(index >= 0, $"Member not found: {memberName}");
        var end = source.IndexOf(';', index);
        if (end < 0)
        {
            end = source.Length - 1;
        }

        return source[index..end];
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
