using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// Source-contract checks for the secondary tray dialogs. The Windows WPF assembly cannot
/// run in the portable test process, so these protect the shared semantic theme usage,
/// scrollability, styled error callouts, work-area attachment, and critical named controls.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class DialogVisualContractTests
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] DialogNames =
    [
        "SettingsDialog",
        "ProviderChooserDialog",
        "CodexAccountDialog",
        "OpenCodeGoAccountDialog",
        "ClaudeCodeAccountDialog",
        "AntigravityAccountDialog",
        "AccountAliasDialog",
        "AntigravityManualRefreshDialog",
        "SettingsDiscardDialog",
    ];

    private static readonly string[] ErrorDialogNames =
    [
        "CodexAccountDialog",
        "OpenCodeGoAccountDialog",
        "ClaudeCodeAccountDialog",
        "AntigravityAccountDialog",
        "AntigravityManualRefreshDialog",
    ];

    private static readonly string[] EnrollmentDialogNames =
    [
        "CodexAccountDialog",
        "ClaudeCodeAccountDialog",
        "OpenCodeGoAccountDialog",
        "AntigravityAccountDialog",
    ];

    private static readonly Dictionary<string, string[]> RequiredNamedControls = new(StringComparer.Ordinal)
    {
        ["SettingsDialog"] =
        [
            "CloseButton",
            "AccountErrorIcon",
            "AccountOrderList",
            "AccountOrderScroll",
            "NotificationErrorIcon",
            "NotificationsMasterToggle",
            "ResourceAlertsToggle",
            "QuotaAlertsToggle",
            "ResourceHighTextBox",
            "ResourceHighSlider",
            "ResourceClearTextBox",
            "ResourceClearSlider",
            "QuotaLowTextBox",
            "QuotaLowSlider",
            "QuotaClearTextBox",
            "QuotaClearSlider",
            "StartupErrorIcon",
            "StartupErrorHitTarget",
            "StartupWarningIcon",
            "StartupWarningHitTarget",
            "StartupStatusText",
            "StartupRepairButton",
            "StartupRemovalAction",
            "StartupRemovalActionLabel",
            "StartupToggle",
            "ResetButton",
            "PendingChangesText",
            "CancelButton",
            "ApplyButton",
            "LiveRegion",
        ],
        ["ProviderChooserDialog"] =
        [
            "HeaderBar",
            "CloseButton",
            "BodyScrollViewer",
            "ProviderListBox",
            "DetailsExpander",
            "DetailsScrollViewer",
            "DetailsOverflowHint",
            "CancelButton",
            "ContinueButton",
            "StepCaptionText",
        ],
        ["CodexAccountDialog"] =
        [
            "HeaderBar",
            "CloseButton",
            "BodyScrollViewer",
            "HeadingText",
            "ExecutablePathTextBox",
            "CandidatePanel",
            "CandidateComboBox",
            "BrowseExecutableButton",
            "CodexHomeTextBox",
            "BrowseHomeButton",
            "AliasTextBox",
            "ConsentCheckBox",
            "ConsentText",
            "ErrorTextBlock",
            "DetailsExpander",
            "DetailsScrollViewer",
            "DetailsOverflowHint",
            "EnrollmentStatusText",
            "EnrollmentStatusDot",
            "BackButton",
            "CancelButton",
            "ConfirmButton",
        ],
        ["OpenCodeGoAccountDialog"] =
        [
            "HeaderBar",
            "CloseButton",
            "BodyScrollViewer",
            "AliasTextBox",
            "KeyPasswordBox",
            "ConsentCheckBox",
            "ErrorTextBlock",
            "DetailsExpander",
            "DetailsScrollViewer",
            "DetailsOverflowHint",
            "EnrollmentStatusText",
            "EnrollmentStatusDot",
            "BackButton",
            "CancelButton",
            "ConfirmButton",
        ],
        ["ClaudeCodeAccountDialog"] =
        [
            "HeaderBar",
            "CloseButton",
            "BodyScrollViewer",
            "ConfigDirectoryTextBox",
            "CandidatePanel",
            "CandidateComboBox",
            "BrowseDirectoryButton",
            "AliasTextBox",
            "ConsentCheckBox",
            "ErrorTextBlock",
            "DetailsExpander",
            "DetailsScrollViewer",
            "DetailsOverflowHint",
            "EnrollmentStatusText",
            "EnrollmentStatusDot",
            "BackButton",
            "CancelButton",
            "ConfirmButton",
        ],
        ["AntigravityAccountDialog"] =
        [
            "HeaderBar",
            "CloseButton",
            "BodyScrollViewer",
            "AliasTextBox",
            "ExecutablePathTextBox",
            "CandidatePanel",
            "CandidateComboBox",
            "BrowseButton",
            "ConsentCheckBox",
            "ErrorTextBlock",
            "DetailsExpander",
            "DetailsScrollViewer",
            "DetailsOverflowHint",
            "EnrollmentStatusText",
            "EnrollmentStatusDot",
            "BackButton",
            "CancelButton",
            "ConfirmButton",
        ],
        ["AccountAliasDialog"] = ["AliasTextBox"],
        ["AntigravityManualRefreshDialog"] =
        [
            "SessionsClosedCheckBox",
            "ErrorTextBlock",
        ],
        ["SettingsDiscardDialog"] =
        [
            "HeaderBar",
            "CloseButton",
            "MessageText",
            "KeepEditingButton",
            "DiscardButton",
        ],
    };

    [Fact]
    public void EveryDialogUsesSemanticWindowThemeAndNoSystemColorKeys()
    {
        foreach (var dialogName in DialogNames)
        {
            var xaml = ReadDialogXaml(dialogName);
            Assert.Contains("Style=\"{StaticResource PulseWindow}\"", xaml, StringComparison.Ordinal);
            var toolTipBase = dialogName is "SettingsDialog" or "SettingsDiscardDialog"
                or "ProviderChooserDialog" or "CodexAccountDialog" or "ClaudeCodeAccountDialog"
                or "OpenCodeGoAccountDialog" or "AntigravityAccountDialog"
                ? "{StaticResource SettingsToolTip}"
                : "{StaticResource PulseToolTip}";
            Assert.Contains($"BasedOn=\"{toolTipBase}\"", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("SystemColors.", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("HighlightTextBrushKey", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("StaticResource Brush.", xaml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SettingsToolTipsUseLocalWrappingTemplateAndExplicitKeyedToolTips()
    {
        AssertSettingsToolTipStyles();
        AssertSettingsDialogExplicitToolTips();
    }

    private static void AssertSettingsToolTipStyles()
    {
        var styles = XDocument.Parse(TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsStyles.xaml"));
        var template = styles.Descendants().Single(element =>
            element.Name.LocalName == "DataTemplate"
            && element.Attribute(XName.Get("Key", XamlNamespace))?.Value == "SettingsToolTipTextTemplate");
        var textBlock = template.Elements().Single(element => element.Name.LocalName == "TextBlock");
        Assert.Equal("{Binding}", textBlock.Attribute("Text")?.Value);
        Assert.Equal("Wrap", textBlock.Attribute("TextWrapping")?.Value);
        Assert.Equal("None", textBlock.Attribute("TextTrimming")?.Value);
        foreach (var attribute in new[] { "Width", "Height", "MaxHeight", "MinHeight", "FontFamily", "FontSize", "Foreground" })
        {
            Assert.Null(textBlock.Attribute(attribute));
        }

        var style = styles.Descendants().Single(element =>
            element.Name.LocalName == "Style"
            && element.Attribute(XName.Get("Key", XamlNamespace))?.Value == "SettingsToolTip");
        Assert.Equal("{StaticResource PulseToolTip}", style.Attribute("BasedOn")?.Value);
        Assert.Contains(
            style.Descendants().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "MaxWidth"
                && setter.Attribute("Value")?.Value == "340");
        Assert.Contains(
            style.Descendants().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "ContentTemplate"
                && setter.Attribute("Value")?.Value == "{StaticResource SettingsToolTipTextTemplate}");
        Assert.DoesNotContain(
            style.Descendants().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "Template");

        var shared = XDocument.Parse(TrackedFiles.ReadText("src/BaboJUPulse/Themes/Controls.xaml"));
        var sharedToolTip = shared.Descendants().Single(element =>
            element.Name.LocalName == "Style"
            && element.Attribute(XName.Get("Key", XamlNamespace))?.Value == "PulseToolTip");
        Assert.Contains(
            sharedToolTip.Descendants().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "MaxWidth"
                && setter.Attribute("Value")?.Value == "300");
        Assert.DoesNotContain(
            "SettingsToolTip",
            TrackedFiles.ReadText("src/BaboJUPulse/Themes/Controls.xaml"),
            StringComparison.Ordinal);
    }

    private static void AssertSettingsDialogExplicitToolTips()
    {
        var dialog = LoadDialogXaml("SettingsDialog");
        var implicitStyle = dialog.Descendants().Single(element =>
            element.Name.LocalName == "Style"
            && element.Attribute("TargetType")?.Value == "{x:Type ToolTip}"
            && element.Attribute(XName.Get("Key", XamlNamespace)) is null);
        Assert.Equal("{StaticResource SettingsToolTip}", implicitStyle.Attribute("BasedOn")?.Value);

        var xaml = ReadDialogXaml("SettingsDialog");
        Assert.DoesNotContain("ToolTip=\"", xaml, StringComparison.Ordinal);
        var toolTips = dialog.Descendants()
            .Where(element => element.Name.LocalName == "ToolTip")
            .ToArray();
        Assert.Equal(47, toolTips.Length);
        Assert.All(toolTips, AssertSettingsToolTipElement);
        AssertSettingsToolTipOwners(dialog);
    }

    private static void AssertSettingsToolTipElement(XElement toolTip)
    {
        Assert.Equal("{StaticResource SettingsToolTip}", toolTip.Attribute("Style")?.Value);
        var content = toolTip.Attribute("Content")?.Value;
        Assert.False(string.IsNullOrWhiteSpace(content));
        if (content?.StartsWith("{Binding ", StringComparison.Ordinal) == true)
        {
            Assert.Matches(
                @"^\{Binding PlacementTarget\.DataContext\.[A-Za-z][A-Za-z0-9_.]*, RelativeSource=\{RelativeSource Self\}\}$",
                content);
        }
    }

    private static void AssertSettingsToolTipOwners(XDocument dialog)
    {
        AssertBoundToolTipOwners(dialog);
        AssertNamedLiteralToolTips(dialog);
        AssertDialogAndFooterToolTips(dialog);
        AssertTextOwnerToolTips(dialog);
    }

    private static void AssertBoundToolTipOwners(XDocument dialog)
    {
        foreach (var (ownerName, path) in new[]
                 {
                     ("AccountCard", "AccountSectionHelpText"),
                     ("AccountErrorIcon", "AccountSectionError"),
                     ("AccountRow", "TooltipText"),
                     ("NotificationErrorIcon", "NotificationSectionError"),
                     ("ResourceHighTextBox", "HelpText"),
                     ("ResourceHighSlider", "HelpText"),
                     ("ResourceClearTextBox", "HelpText"),
                     ("ResourceClearSlider", "HelpText"),
                     ("QuotaLowTextBox", "HelpText"),
                     ("QuotaLowSlider", "HelpText"),
                     ("QuotaClearTextBox", "HelpText"),
                     ("QuotaClearSlider", "HelpText"),
                     ("StartupErrorHitTarget", "StartupSectionError"),
                     ("StartupWarningHitTarget", "Startup.WarningTooltip"),
                     ("StartupStatusText", "StartupStatusText"),
                     ("StartupRepairButton", "Startup.RepairTooltip"),
                     ("StartupRemovalAction", "Startup.RemovalActionTooltip"),
                     ("StartupToggle", "Startup.TooltipText"),
                     ("ApplyButton", "ApplyTooltip"),
                 })
        {
            Assert.Equal(BoundToolTip(path), ToolTipContent(Owner(dialog, ownerName)));
        }
    }

    private static void AssertNamedLiteralToolTips(XDocument dialog)
    {
        Assert.Equal("Drag to reorder", ToolTipContent(Owner(dialog, "AccountDragGrip")));
        Assert.Equal("Move up", ToolTipContent(Owner(dialog, "MoveUpButton")));
        Assert.Equal("Move down", ToolTipContent(Owner(dialog, "MoveDownButton")));
        Assert.Equal("Unsaved changes", ToolTipContent(Owner(dialog, "PendingChangesText")));

        var master = Owner(dialog, "NotificationsMasterToggle");
        Assert.Equal(
            "Enable or disable all local notifications on this PC. Local alerts are off by default and are never a provider request.",
            ToolTipContent(master));
        Assert.Equal(ToolTipContent(master), master.Attribute("AutomationProperties.HelpText")?.Value);

        var resource = Owner(dialog, "ResourceAlertsToggle");
        Assert.Equal(
            "Enable resource alerts for CPU, RAM, GPU utilization, and dedicated GPU memory.",
            ToolTipContent(resource));
        Assert.Equal(
            "Enable resource alerts for CPU, RAM, GPU utilization, and dedicated GPU memory; shared GPU memory and temperature are excluded.",
            resource.Attribute("AutomationProperties.HelpText")?.Value);

        var quota = Owner(dialog, "QuotaAlertsToggle");
        Assert.Equal(
            "Enable quota alerts for valid percentage quota windows. Recovery is an observed reading, not a guaranteed reset.",
            ToolTipContent(quota));
        Assert.Equal(ToolTipContent(quota), quota.Attribute("AutomationProperties.HelpText")?.Value);
    }

    private static void AssertDialogAndFooterToolTips(XDocument dialog)
    {
        const string closeHelp =
            "Close Settings. You'll be asked before unsaved changes are discarded.";
        var close = Owner(dialog, "CloseButton");
        Assert.Equal(closeHelp, ToolTipContent(close));
        Assert.Equal("Close Settings", close.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal(closeHelp, close.Attribute("AutomationProperties.HelpText")?.Value);

        const string cancelHelp =
            "Discard unsaved changes and close Settings without asking.";
        var cancel = Owner(dialog, "CancelButton");
        Assert.Equal(cancelHelp, ToolTipContent(cancel));
        Assert.Equal(cancelHelp, cancel.Attribute("AutomationProperties.HelpText")?.Value);
        Assert.Equal(
            "Cancel and close Settings without asking",
            cancel.Attribute("AutomationProperties.Name")?.Value);

        var apply = Owner(dialog, "ApplyButton");
        Assert.Equal(BoundToolTip("ApplyTooltip"), ToolTipContent(apply));
        Assert.Equal("{Binding ApplyTooltip}", apply.Attribute("AutomationProperties.HelpText")?.Value);
        Assert.Equal("{Binding CanApply}", apply.Attribute("IsEnabled")?.Value);
        Assert.Equal("True", apply.Attribute("ToolTipService.ShowOnDisabled")?.Value);

        var reset = Owner(dialog, "ResetButton");
        Assert.Equal(
            "Restore defaults: account order reset, notifications off; resource 90 / 85; quota 10 / 15; Start with Windows off. Apply removes saved overrides where available.",
            ToolTipContent(reset));

        var pending = Owner(dialog, "PendingChangesText");
        Assert.Equal(
            "{Binding IsDirty, Converter={StaticResource BooleanToVisibilityConverter}}",
            pending.Attribute("Visibility")?.Value);
    }

    private static void AssertTextOwnerToolTips(XDocument dialog)
    {
        Assert.Equal(
            BoundToolTip("AccountOrderHelpText"),
            ToolTipContent(TextOwner(dialog, "Account order")));
        Assert.Equal(
            BoundToolTip("Startup.TooltipText"),
            ToolTipContent(TextOwner(dialog, "Start with Windows")));
        Assert.Equal(
            BoundToolTip("Startup.HelpText"),
            ToolTipContent(TextOwner(dialog, "Launch automatically at sign-in")));

        Assert.Equal(
            "Local notifications on this PC. To use them, choose Enable notifications, then enable a category and set thresholds. Off by default and never a provider request. Uses generic provider and metric labels; never includes aliases, IDs, tokens, paths, or payloads. Windows quiet time is respected; no history is kept and suppressed or failed alerts are not retried. Defaults: resource 90 / 85, quota 10 / 15; sustained ~30 s; five-minute per-condition repeat after rearm; at most one submission per 30 s.",
            ToolTipContent(TextOwner(dialog, "Notifications")));
    }

    private static XElement Owner(XDocument document, string name) =>
        document.Descendants().Single(element => Named(element) == name);

    private static XElement TextOwner(XDocument document, string text) =>
        document.Descendants().Single(element =>
            element.Name.LocalName == "TextBlock" &&
            element.Attribute("Text")?.Value == text);

    [Fact]
    public void EveryDialogScrollsWithPulseScrollViewer()
    {
        foreach (var dialogName in DialogNames)
        {
            var document = LoadDialogXaml(dialogName);
            var scrollViewer = document.Descendants()
                .Single(element =>
                    element.Name.LocalName == "ScrollViewer"
                    && Named(element) != "DetailsScrollViewer"
                    && (element.Attribute("Style")?.Value.Contains("PulseScrollViewer", StringComparison.Ordinal) ?? false));

            Assert.Equal("Auto", scrollViewer.Attribute("VerticalScrollBarVisibility")?.Value);
            Assert.Equal("Disabled", scrollViewer.Attribute("HorizontalScrollBarVisibility")?.Value);
        }
    }

    [Fact]
    public void ProviderChooserUsesSplitRailNeutralPresentationAndGuardsContinue()
    {
        var document = LoadDialogXaml("ProviderChooserDialog");
        var root = document.Root;
        Assert.NotNull(root);
        Assert.Equal("680", root.Attribute("Width")?.Value);
        Assert.Equal("Height", root.Attribute("SizeToContent")?.Value);
        Assert.Equal("None", root.Attribute("WindowStyle")?.Value);
        Assert.Equal("NoResize", root.Attribute("ResizeMode")?.Value);
        Assert.Equal("False", root.Attribute("ShowInTaskbar")?.Value);
        Assert.Equal("CenterScreen", root.Attribute("WindowStartupLocation")?.Value);
        Assert.Equal("Add account", root.Attribute("Title")?.Value);
        Assert.Contains(
            "Source=\"/BaboJUPulse;component/Tray/EnrollmentStyles.xaml\"",
            ReadDialogXaml("ProviderChooserDialog"),
            StringComparison.Ordinal);

        var names = document.Descendants()
            .Select(Named)
            .Where(name => !string.IsNullOrEmpty(name))
            .ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain("ProviderComboBox", names);
        Assert.DoesNotContain("BackButton", names);
        var list = document.Descendants().Single(element => Named(element) == "ProviderListBox");
        Assert.Equal("ListBox", list.Name.LocalName);
        Assert.Equal("Single", list.Attribute("SelectionMode")?.Value);
        Assert.Equal("Providers", list.Attribute("AutomationProperties.Name")?.Value);

        var continueButton = document.Descendants().Single(element => Named(element) == "ContinueButton");
        Assert.Equal("{StaticResource SettingsPrimaryButton}", continueButton.Attribute("Style")?.Value);
        Assert.Equal("True", continueButton.Attribute("IsDefault")?.Value);
        var cancelButton = document.Descendants().Single(element => Named(element) == "CancelButton");
        Assert.Equal("{StaticResource SettingsStandardButton}", cancelButton.Attribute("Style")?.Value);
        Assert.Equal("True", cancelButton.Attribute("IsCancel")?.Value);

        foreach (var text in new[] { "Add account", "Providers", "Step 1 of 2", "Details" })
        {
            Assert.Contains(
                document.Descendants(),
                element => element.Name.LocalName == "TextBlock" && element.Attribute("Text")?.Value == text);
        }

        Assert.Equal("Cancel", cancelButton.Attribute("Content")?.Value);
        Assert.Equal("Continue", continueButton.Attribute("Content")?.Value);

        AssertChooserDetails(document);
        AssertChooserPresentationBindings(document);
        AssertChooserCodeBehind();
        var xaml = ReadDialogXaml("ProviderChooserDialog");
        Assert.DoesNotContain("Status.Caution", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Icon.Warning", xaml, StringComparison.Ordinal);
    }

    private static void AssertChooserDetails(XDocument document)
    {
        var expander = document.Descendants().Single(element => Named(element) == "DetailsExpander");
        Assert.Equal("Expander", expander.Name.LocalName);
        Assert.Equal("{StaticResource EnrollmentDetailsExpander}", expander.Attribute("Style")?.Value);
        Assert.Equal("False", expander.Attribute("IsExpanded")?.Value);
        var scroll = expander.Descendants().Single(element => Named(element) == "DetailsScrollViewer");
        Assert.Contains("PulseScrollViewer", scroll.Attribute("Style")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal("160", scroll.Attribute("MaxHeight")?.Value);
        Assert.Equal("Auto", scroll.Attribute("VerticalScrollBarVisibility")?.Value);
        Assert.Equal("Disabled", scroll.Attribute("HorizontalScrollBarVisibility")?.Value);
        var hint = expander.Descendants().Single(element => Named(element) == "DetailsOverflowHint");
        Assert.Equal("Scroll for full text", hint.Attribute("Text")?.Value);
        Assert.Equal("Collapsed", hint.Attribute("Visibility")?.Value);
        Assert.Contains(
            expander.Descendants(),
            element => element.Name.LocalName == "Path"
                && element.Attribute("Style")?.Value == "{StaticResource EnrollmentDetailsChevron}");
        var toolTips = document.Descendants().Where(element => element.Name.LocalName == "ToolTip").ToArray();
        Assert.NotEmpty(toolTips);
        Assert.All(toolTips, toolTip => Assert.Equal("{StaticResource SettingsToolTip}", toolTip.Attribute("Style")?.Value));
    }

    private static void AssertChooserPresentationBindings(XDocument document)
    {
        var xaml = ReadDialogXaml("ProviderChooserDialog");
        Assert.Contains("{Binding DisplayName}", xaml, StringComparison.Ordinal);
        Assert.Contains("{Binding RowSubline}", xaml, StringComparison.Ordinal);
        Assert.Contains("{Binding CardinalityPill}", xaml, StringComparison.Ordinal);
        Assert.Contains("{Binding NoticeTitle}", xaml, StringComparison.Ordinal);
        Assert.Contains("{Binding NoticeSupport}", xaml, StringComparison.Ordinal);
        Assert.Contains("{Binding Facts}", xaml, StringComparison.Ordinal);
        Assert.Contains("{Binding ChooserDetailsBlocks}", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Choose a provider", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Providers that reached their limit are not listed.", xaml, StringComparison.Ordinal);
    }

    private static void AssertChooserCodeBehind()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ProviderChooserDialog.xaml.cs");
        Assert.Contains("SettingsFocusCues.Attach(this);", source, StringComparison.Ordinal);
        Assert.Contains("new EnrollmentDialogChrome(", source, StringComparison.Ordinal);
        Assert.Contains("new ProviderChooserCatalog(providers);", source, StringComparison.Ordinal);
        Assert.Contains("_catalog.FindInitialIndex(rememberedProvider);", source, StringComparison.Ordinal);
        Assert.Contains("_chrome.ResetDetailsForProviderChange();", source, StringComparison.Ordinal);
        var catalog = TrackedFiles.ReadText("src/BaboJUPulse/Tray/ProviderChooserCatalog.cs");
        Assert.Contains("EnrollmentPresentation.Project(choices);", catalog, StringComparison.Ordinal);
        Assert.Contains("EnrollmentPresentation.FindInitialSelectionIndex(", catalog, StringComparison.Ordinal);
        Assert.Contains(
            "ContinueButton.IsEnabled = ProviderListBox.SelectedItem is ProviderEnrollmentPresentation;",
            source,
            StringComparison.Ordinal);
        Assert.Contains("if (SelectedProvider is null)", source, StringComparison.Ordinal);
        var onContinue = SettingsContractSyntax.MethodBody(source, "OnContinueClick");
        AssertOrderedMethod(onContinue, "if (SelectedProvider is null)", "DialogResult = true;");
    }

    private static void AssertOrderedMethod(string body, string first, string second)
    {
        var firstIndex = body.IndexOf(first, StringComparison.Ordinal);
        var secondIndex = body.IndexOf(second, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0);
        Assert.True(secondIndex > firstIndex);
    }

    [Fact]
    public void ErrorBearingDialogsUseStyledErrorCalloutAroundHiddenErrorText()
    {
        foreach (var dialogName in ErrorDialogNames)
        {
            var document = LoadDialogXaml(dialogName);
            var errorText = document.Descendants()
                .Single(element => Named(element) == "ErrorTextBlock");

            Assert.Equal("Collapsed", errorText.Attribute("Visibility")?.Value);
            Assert.Contains("PulseBodyText", errorText.Attribute("Style")?.Value ?? string.Empty, StringComparison.Ordinal);
            Assert.Equal("{DynamicResource Brush.Status.Critical.Foreground}", errorText.Attribute("Foreground")?.Value);

            var callout = errorText.Ancestors()
                .FirstOrDefault(ancestor =>
                    ancestor.Name.LocalName == "Border"
                    && (ancestor.Attribute("Style")?.Value.Contains("PulseErrorCallout", StringComparison.Ordinal) ?? false));
            Assert.NotNull(callout);
            Assert.Equal(
                "{Binding Visibility, ElementName=ErrorTextBlock}",
                callout.Attribute("Visibility")?.Value);
            Assert.Contains(
                callout.Descendants(),
                element =>
                    element.Attribute("Data")?.Value == "{StaticResource Icon.Error}"
                    && element.Attribute("Stroke")?.Value == "{DynamicResource Brush.Status.Critical.Foreground}");
        }
    }

    [Fact]
    public void EveryDialogCodeBehindAttachesDialogWorkAreaOnce()
    {
        var centeredDialogs = new HashSet<string>(StringComparer.Ordinal)
        {
            "ProviderChooserDialog",
            "CodexAccountDialog",
            "ClaudeCodeAccountDialog",
            "OpenCodeGoAccountDialog",
            "AntigravityAccountDialog",
        };
        foreach (var dialogName in DialogNames)
        {
            var source = TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml.cs");
            if (centeredDialogs.Contains(dialogName))
            {
                Assert.Equal(1, CountOccurrences(source, "DialogWorkArea.AttachCentered(this);"));
                Assert.Equal(0, CountOccurrences(source, "DialogWorkArea.Attach(this);"));
            }
            else
            {
                Assert.Equal(1, CountOccurrences(source, "DialogWorkArea.Attach(this);"));
                Assert.Equal(0, CountOccurrences(source, "DialogWorkArea.AttachCentered(this);"));
            }
        }
    }

    [Fact]
    public void SettingsRemainsClampOnlyWhileAddAccountDialogsOptInToCentering()
    {
        var workArea = TrackedFiles.ReadText("src/BaboJUPulse/Tray/DialogWorkArea.cs");
        Assert.Contains(
            "internal static void Attach(Window window) => AttachCore(window, centerOnOwnerMonitor: false);",
            workArea,
            StringComparison.Ordinal);
        Assert.Contains(
            "internal static void AttachCentered(Window window) => AttachCore(window, centerOnOwnerMonitor: true);",
            workArea,
            StringComparison.Ordinal);
        Assert.DoesNotContain("WindowStartupLocation", workArea, StringComparison.Ordinal);
        Assert.Contains(
            "if (state.Center)",
            workArea,
            StringComparison.Ordinal);

        var settings = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialog.xaml.cs");
        Assert.Contains("DialogWorkArea.Attach(this);", settings, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogWorkArea.AttachCentered", settings, StringComparison.Ordinal);
        foreach (var dialogName in DialogNames.Where(name => name != "SettingsDialog"))
        {
            var source = TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml.cs");
            var centered = dialogName is "ProviderChooserDialog" or "CodexAccountDialog"
                or "ClaudeCodeAccountDialog" or "OpenCodeGoAccountDialog" or "AntigravityAccountDialog";
            Assert.Equal(centered ? 0 : 1, CountOccurrences(source, "DialogWorkArea.Attach(this);"));
            Assert.Equal(centered ? 1 : 0, CountOccurrences(source, "DialogWorkArea.AttachCentered(this);"));
        }
    }

    [Fact]
    public void DialogHostsAttachThemeBeforeShowingEveryDialog()
    {
        var workArea = TrackedFiles.ReadText("src/BaboJUPulse/Tray/DialogWorkArea.cs");
        Assert.DoesNotContain("ThemeHelper", workArea, StringComparison.Ordinal);

        foreach (var hostName in new[]
                 {
                     "AccountUiController",
                     "AccountAddFlowHost",
                     "ProviderEnrollmentFlow",
                     "SettingsDialogRunCoordinator",
                     "SettingsDiscardPromptHost",
                 })
        {
            var source = TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{hostName}.cs");
            Assert.DoesNotContain("DialogWorkArea.ThemeHelper", source, StringComparison.Ordinal);
            SourceSyntaxContracts.AssertThemeAttachedBeforeShowDialog(hostName, source);
        }

        var app = TrackedFiles.ReadText("src/BaboJUPulse/App.xaml.cs");
        Assert.DoesNotContain("RegisterDialogHost", app, StringComparison.Ordinal);
        Assert.Contains("_themeRuntime.AttachDialog", app, StringComparison.Ordinal);
        Assert.Contains(
            "internal void AttachDialog(Window window) => Attach(window, isFlyout: false);",
            TrackedFiles.ReadText("src/BaboJUPulse/Tray/WindowThemeHelper.cs"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void CriticalNamedControlsRemainIntactAcrossDialogs()
    {
        foreach (var (dialogName, expectedNames) in RequiredNamedControls)
        {
            var document = LoadDialogXaml(dialogName);
            var names = document.Descendants()
                .Select(Named)
                .Where(name => !string.IsNullOrEmpty(name))
                .ToHashSet(StringComparer.Ordinal);

            foreach (var expected in expectedNames)
            {
                Assert.Contains(expected, names);
            }
        }
    }

    [Fact]
    public void ScreenCenteredDialogsAreExactlySettingsAndTheAddAccountFlow()
    {
        Assert.Equal(9, DialogNames.Length);
        var settings = LoadDialogXaml("SettingsDialog");
        var window = settings.Root;
        Assert.NotNull(window);
        Assert.Equal("CenterScreen", window.Attribute("WindowStartupLocation")?.Value);
        Assert.Equal("940", window.Attribute("Width")?.Value);
        Assert.Equal("462", window.Attribute("Height")?.Value);
        Assert.Equal("None", window.Attribute("WindowStyle")?.Value);
        Assert.Equal("NoResize", window.Attribute("ResizeMode")?.Value);
        Assert.Equal("False", window.Attribute("ShowInTaskbar")?.Value);
        Assert.Equal("Settings", window.Attribute("Title")?.Value);

        var centeredDialogs = new[]
        {
            "SettingsDialog",
            "ProviderChooserDialog",
            "CodexAccountDialog",
            "OpenCodeGoAccountDialog",
            "ClaudeCodeAccountDialog",
            "AntigravityAccountDialog",
        };
        foreach (var dialogName in centeredDialogs)
        {
            Assert.Equal(
                "CenterScreen",
                LoadDialogXaml(dialogName).Root?.Attribute("WindowStartupLocation")?.Value);
        }

        foreach (var dialogName in DialogNames.Except(centeredDialogs, StringComparer.Ordinal))
        {
            Assert.Equal(
                "CenterOwner",
                LoadDialogXaml(dialogName).Root?.Attribute("WindowStartupLocation")?.Value);
        }
    }

    [Fact]
    public void SettingsDiscardPromptUsesOwnedWrappedSafeDefaultActions()
    {
        var document = LoadDialogXaml("SettingsDiscardDialog");
        AssertSettingsDiscardWindow(document.Root);
        var elements = document.Descendants().ToList();
        Assert.Equal(
            "Discard unsaved changes and close Settings?",
            elements.Single(element => Named(element) == "MessageText").Attribute("Text")?.Value);
        AssertSettingsDiscardButtons(elements);
        AssertSingleDiscardClickBinding(document);
        Assert.DoesNotContain(
            document.Descendants().Attributes("AutomationProperties.LiveSetting"),
            attribute => !string.IsNullOrEmpty(attribute.Value));

        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDiscardDialog.xaml.cs");
        CloseContractSyntax.AssertDiscardDialogConsentFlow(source);
        SettingsBindingSyntax.AssertSingleEventSubscription(
            source,
            "SettingsDiscardDialog",
            "SettingsDiscardDialog",
            "PreviewKeyDown",
            "OnPreviewKeyDown");
        Assert.Contains("internal bool FocusDefaultAction() => KeepEditingButton.Focus();", source, StringComparison.Ordinal);
        Assert.Contains("KeepEditingButton.Focus();", SettingsContractSyntax.MethodBody(source, "OnLoaded"), StringComparison.Ordinal);
        Assert.Contains("SettingsFocusCues.Attach(this);", source, StringComparison.Ordinal);
        Assert.Contains(
            "SettingsFocusCues.SuppressForProgrammaticFocus(this);",
            SettingsContractSyntax.MethodBody(source, "OnLoaded"),
            StringComparison.Ordinal);
        Assert.Contains(
            "private void OnCloseClick(object sender, RoutedEventArgs e) => Decline();",
            source,
            StringComparison.Ordinal);
    }

    private static void AssertSettingsDiscardWindow(XElement? window)
    {
        Assert.NotNull(window);
        Assert.Equal("BaboJUPulse Settings", window.Attribute("Title")?.Value);
        Assert.Equal("None", window.Attribute("WindowStyle")?.Value);
        Assert.Equal("Height", window.Attribute("SizeToContent")?.Value);
        Assert.Equal("NoResize", window.Attribute("ResizeMode")?.Value);
        Assert.Equal("False", window.Attribute("ShowInTaskbar")?.Value);
        Assert.Equal("CenterOwner", window.Attribute("WindowStartupLocation")?.Value);
    }

    [Fact]
    public void SettingsDiscardPromptHasExactlyOneOnDiscardClickWiring()
    {
        AssertSingleDiscardClickBinding(MutateDiscardXaml());
        AssertSingleDiscardClickBinding(MutateDiscardXaml(
            ("                  Click=\"OnDiscardClick\"",
             "                  Click=\"  OnDiscardClick  \""),
            ("<Window.Resources>", "<!-- <Button Click=\"OnDiscardClick\" /> -->\n  <Window.Resources>")));

        var duplicate = MutateDiscardXaml(
            ("                  Click=\"OnKeepEditingClick\"",
             "                  Click=\"OnDiscardClick\""));
        var duplicateFailure = Record.Exception(() => AssertSingleDiscardClickBinding(duplicate));
        Assert.NotNull(duplicateFailure);
        Assert.IsAssignableFrom<Xunit.Sdk.XunitException>(duplicateFailure);

        var alternateEvent = MutateDiscardXaml(
            ("                  Click=\"OnKeepEditingClick\"",
             "                  Click=\"OnKeepEditingClick\"\n"
             + "                  PreviewMouseDown=\"OnDiscardClick\""));
        var alternateFailure = Record.Exception(() => AssertSingleDiscardClickBinding(alternateEvent));
        Assert.NotNull(alternateFailure);
        Assert.IsAssignableFrom<Xunit.Sdk.XunitException>(alternateFailure);
        Assert.Throws<InvalidOperationException>(() => MutateDiscardXaml(("missing-anchor", "x")));
    }

    private static XDocument MutateDiscardXaml(
        params (string Anchor, string Replacement)[] mutations)
    {
        var source = ReadDialogXaml("SettingsDiscardDialog");
        foreach (var (anchor, replacement) in mutations)
        {
            if (anchor.Length == 0)
            {
                throw new InvalidOperationException("XAML mutation anchor must not be empty.");
            }

            var index = source.IndexOf(anchor, StringComparison.Ordinal);
            if (index < 0)
            {
                throw new InvalidOperationException("XAML mutation anchor not found.");
            }

            if (source.IndexOf(anchor, index + anchor.Length, StringComparison.Ordinal) >= 0)
            {
                throw new InvalidOperationException("XAML mutation anchor must be unique.");
            }

            source = source[..index] + replacement + source[(index + anchor.Length)..];
        }

        return XDocument.Parse(source);
    }

    private static void AssertSingleDiscardClickBinding(XDocument document)
    {
        var attributeBindings = document.Descendants()
            .OfType<XElement>()
            .SelectMany(element => element.Attributes().Select(attribute => (element, attribute)))
            .Where(binding => string.Equals(binding.attribute.Value.Trim(), "OnDiscardClick", StringComparison.Ordinal))
            .ToArray();
        Assert.DoesNotContain(document.Descendants()
            .OfType<XElement>(),
            element =>
                !element.HasElements &&
                string.Equals(element.Value.Trim(), "OnDiscardClick", StringComparison.Ordinal));
        var binding = Assert.Single(attributeBindings);
        Assert.Equal("Click", binding.attribute.Name.LocalName);
        Assert.Equal("DiscardButton", Named(binding.element));
        Assert.Equal("Button", binding.element.Name.LocalName);
    }

    private static void AssertSettingsDiscardButtons(List<XElement> elements)
    {
        var keepEditing = elements.Single(element => Named(element) == "KeepEditingButton");
        Assert.Equal("Button", keepEditing.Name.LocalName);
        Assert.Equal("{StaticResource SettingsPrimaryButton}", keepEditing.Attribute("Style")?.Value);
        Assert.Equal("Keep editing", keepEditing.Attribute("Content")?.Value);
        Assert.Equal("True", keepEditing.Attribute("IsDefault")?.Value);
        Assert.Equal("True", keepEditing.Attribute("IsCancel")?.Value);
        Assert.Equal("OnKeepEditingClick", keepEditing.Attribute("Click")?.Value);
        Assert.Equal("Keep editing", keepEditing.Attribute("AutomationProperties.Name")?.Value);

        var discard = elements.Single(element => Named(element) == "DiscardButton");
        Assert.Equal("Button", discard.Name.LocalName);
        Assert.Equal("{StaticResource SettingsDangerButton}", discard.Attribute("Style")?.Value);
        Assert.Equal("Discard", discard.Attribute("Content")?.Value);
        Assert.Null(discard.Attribute("IsDefault"));
        Assert.Null(discard.Attribute("IsCancel"));
        Assert.Equal("OnDiscardClick", discard.Attribute("Click")?.Value);
        Assert.Equal("Discard unsaved changes and close Settings", discard.Attribute("AutomationProperties.Name")?.Value);

        var close = elements.Single(element => Named(element) == "CloseButton");
        Assert.Equal("Button", close.Name.LocalName);
        Assert.Equal("{StaticResource SettingsIconButton}", close.Attribute("Style")?.Value);
        Assert.Equal("OnCloseClick", close.Attribute("Click")?.Value);
        Assert.Equal("Keep editing and close prompt", close.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal("Keep editing and close this prompt.", close.Attribute("AutomationProperties.HelpText")?.Value);
        Assert.Contains(
            "Source=\"/BaboJUPulse;component/Tray/SettingsStyles.xaml\"",
            ReadDialogXaml("SettingsDiscardDialog"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void UnifiedSettingsProvidesFourSynchronizedThresholdPairs()
    {
        var elements = LoadDialogXaml("SettingsDialog").Descendants().ToList();
        var textBoxes = elements.Where(IsThresholdTextBox).ToArray();
        var sliders = elements.Where(IsThresholdSlider).ToArray();

        Assert.Equal(4, textBoxes.Length);
        Assert.Equal(4, sliders.Length);
        Assert.Equal(4, elements.Count(IsSwitch));
        foreach (var textBox in textBoxes)
        {
            AssertThresholdTextBox(textBox);
        }

        foreach (var slider in sliders)
        {
            AssertThresholdSlider(slider);
        }

        var interaction = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogInteraction.cs");
        Assert.Contains("box.TextChanged +=", interaction, StringComparison.Ordinal);
        Assert.Contains("box.LostKeyboardFocus +=", interaction, StringComparison.Ordinal);
        Assert.Contains("slider.ValueChanged +=", interaction, StringComparison.Ordinal);
        Assert.Contains("TryNormalizeFocused", interaction, StringComparison.Ordinal);
    }

    [Fact]
    public void UnifiedSettingsProvidesTogglesGripArrowsAndRepair()
    {
        var elements = LoadDialogXaml("SettingsDialog").Descendants().ToList();
        var names = elements
            .Select(Named)
            .Where(name => !string.IsNullOrEmpty(name))
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains("AccountDragGrip", names);
        Assert.Contains("MoveUpButton", names);
        Assert.Contains("MoveDownButton", names);
        var dragSource = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountOrderDragBehavior.cs");
        Assert.Contains("PreviewMouseLeftButtonDown +=", dragSource, StringComparison.Ordinal);
        Assert.Contains("PreviewMouseMove +=", dragSource, StringComparison.Ordinal);
        Assert.Contains("DragOver +=", dragSource, StringComparison.Ordinal);
        Assert.Contains("Drop +=", dragSource, StringComparison.Ordinal);
        Assert.Contains("OnPreviewMouseLeftButtonDown", dragSource, StringComparison.Ordinal);
        var repair = elements.Single(element => Named(element) == "StartupRepairButton");
        var removal = elements.Single(element => Named(element) == "StartupRemovalAction");
        var startupToggle = elements.Single(element => Named(element) == "StartupToggle");
        AssertStartupActionSlots(repair, removal, startupToggle);
        Assert.Contains(
            "StartupRepairButton.Click += OnStartupRepairClick",
            TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogControllers.cs"),
            StringComparison.Ordinal);
        Assert.Contains(
            elements,
            element => element.Name.LocalName == "TextBlock"
                && element.Attribute("Text")?.Value == "Start with Windows");
        Assert.Contains(
            elements,
            element => element.Name.LocalName == "TextBlock"
                && element.Attribute("Text")?.Value == "Launch automatically at sign-in");
    }

    private static void AssertStartupActionSlots(
        XElement repair,
        XElement removal,
        XElement startupToggle)
    {
        Assert.Equal("Button", repair.Name.LocalName);
        Assert.Equal("{StaticResource SettingsStartupActionButton}", repair.Attribute("Style")?.Value);
        Assert.Equal("Repair", repair.Attribute("Content")?.Value);
        Assert.Equal("{Binding Startup.ShowRepairButton, Converter={StaticResource BooleanToVisibilityConverter}}", repair.Attribute("Visibility")?.Value);
        Assert.Equal("{Binding Startup.CanRequestRepair}", repair.Attribute("IsEnabled")?.Value);
        Assert.Equal(BoundToolTip("Startup.RepairTooltip"), ToolTipContent(repair));
        Assert.Equal("True", repair.Attribute("ToolTipService.ShowOnDisabled")?.Value);
        Assert.Equal("{Binding Startup.RepairButtonAccessibleName}", repair.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal("{Binding Startup.RepairTooltip}", repair.Attribute("AutomationProperties.HelpText")?.Value);

        Assert.Equal("Border", removal.Name.LocalName);
        Assert.Equal("{StaticResource SettingsStagedActionSlot}", removal.Attribute("Style")?.Value);
        Assert.Equal("False", removal.Attribute("Focusable")?.Value);
        Assert.Equal(
            "{Binding Startup.IsRemovalStaged, Converter={StaticResource BooleanToVisibilityConverter}}",
            removal.Attribute("Visibility")?.Value);
        Assert.Equal(BoundToolTip("Startup.RemovalActionTooltip"), ToolTipContent(removal));
        Assert.Null(removal.Attribute("AutomationProperties.Name"));
        Assert.Null(removal.Attribute("AutomationProperties.HelpText"));
        Assert.DoesNotContain(
            removal.Descendants(),
            element => element.Name.LocalName is "Button" or "ToggleButton");
        var removalClock = removal.Descendants().Single(element => element.Name.LocalName == "Path");
        Assert.Equal("{StaticResource Geometry.StagedClock}", removalClock.Attribute("Data")?.Value);
        Assert.Equal("14", removalClock.Attribute("Width")?.Value);
        Assert.Equal("14", removalClock.Attribute("Height")?.Value);
        Assert.Equal("False", removalClock.Attribute("Focusable")?.Value);
        Assert.Equal("False", removalClock.Attribute("IsHitTestVisible")?.Value);
        Assert.Equal("{DynamicResource Brush.Text.Selected}", removalClock.Attribute("Stroke")?.Value);
        var removalLabel = removal.Descendants()
            .Single(element => Named(element) == "StartupRemovalActionLabel");
        Assert.Equal("TextBlock", removalLabel.Name.LocalName);
        Assert.Equal("Remove", removalLabel.Attribute("Text")?.Value);
        Assert.Equal("{DynamicResource Brush.Text.Selected}", removalLabel.Attribute("Foreground")?.Value);
        Assert.Equal(
            "{Binding Startup.RemovalActionAccessibleName}",
            removalLabel.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal(
            "{Binding Startup.RemovalActionTooltip}",
            removalLabel.Attribute("AutomationProperties.HelpText")?.Value);

        Assert.Same(repair.Parent, removal.Parent);
        Assert.Same(repair.Parent, startupToggle.Parent);
        Assert.Equal("True", startupToggle.Attribute("ToolTipService.ShowOnDisabled")?.Value);
    }

    [Fact]
    public void StartupWarningAndErrorTargetsProvideHoverAreasAndAccessibleHelp()
    {
        var elements = LoadDialogXaml("SettingsDialog").Descendants().ToList();
        AssertStartupHitTarget(
            elements,
            "StartupErrorHitTarget",
            "StartupErrorIcon",
            "{Binding HasStartupSectionError, Converter={StaticResource BooleanToVisibilityConverter}}",
            "{Binding StartupSectionError}");
        AssertStartupHitTarget(
            elements,
            "StartupWarningHitTarget",
            "StartupWarningIcon",
            "{Binding Startup.ShowWarningIcon, Converter={StaticResource BooleanToVisibilityConverter}}",
            "{Binding Startup.WarningTooltip}");

        var status = elements.Single(element => Named(element) == "StartupStatusText");
        Assert.Equal("TextBlock", status.Name.LocalName);
        Assert.Equal("{StaticResource PulseCaptionText}", status.Attribute("Style")?.Value);
        Assert.Equal("11", status.Attribute("FontSize")?.Value);
        Assert.Equal("SemiBold", status.Attribute("FontWeight")?.Value);
        Assert.Equal("{DynamicResource Brush.Text.Secondary}", status.Attribute("Foreground")?.Value);
        Assert.Equal("NoWrap", status.Attribute("TextWrapping")?.Value);
        Assert.Equal("CharacterEllipsis", status.Attribute("TextTrimming")?.Value);
        Assert.Equal("False", status.Attribute("Focusable")?.Value);
        Assert.Equal("{Binding StartupStatusText}", status.Attribute("Text")?.Value);
        Assert.Equal(BoundToolTip("StartupStatusText"), ToolTipContent(status));
        Assert.Equal("{Binding StartupStatusText}", status.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal(
            "{Binding HasStartupStatus, Converter={StaticResource BooleanToVisibilityConverter}}",
            status.Attribute("Visibility")?.Value);
        Assert.Null(status.Attribute("AutomationProperties.LiveSetting"));
    }

    private static void AssertStartupHitTarget(
        List<XElement> elements,
        string borderName,
        string pathName,
        string expectedVisibility,
        string expectedTooltip)
    {
        var hitTarget = elements.Single(element => Named(element) == borderName);
        Assert.Equal("Border", hitTarget.Name.LocalName);
        Assert.Equal("28", hitTarget.Attribute("Width")?.Value);
        Assert.Equal("28", hitTarget.Attribute("Height")?.Value);
        Assert.Equal("Transparent", hitTarget.Attribute("Background")?.Value);
        Assert.Equal("False", hitTarget.Attribute("Focusable")?.Value);
        Assert.Equal("350", hitTarget.Attribute("ToolTipService.InitialShowDelay")?.Value);
        Assert.Equal("True", hitTarget.Attribute("ToolTipService.ShowOnDisabled")?.Value);
        Assert.Equal(expectedVisibility, hitTarget.Attribute("Visibility")?.Value);
        var helpBinding = string.Equals(borderName, "StartupErrorHitTarget", StringComparison.Ordinal)
            ? "{Binding StartupSectionError}"
            : "{Binding Startup.WarningTooltip}";
        Assert.Equal(BoundToolTip(helpBinding["{Binding ".Length..^1]), ToolTipContent(hitTarget));
        Assert.Equal(helpBinding, hitTarget.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal(helpBinding, hitTarget.Attribute("AutomationProperties.HelpText")?.Value);

        var icon = elements.Single(element => Named(element) == pathName);
        Assert.Equal("Path", icon.Name.LocalName);
        Assert.Equal("False", icon.Attribute("Focusable")?.Value);
        Assert.Equal("False", icon.Attribute("IsHitTestVisible")?.Value);
        Assert.Equal(hitTarget, icon.Parent);
    }

    [Fact]
    public void AccountOrderDragBehaviorUsesTypedPayloadInsertionLineAndEdgeScroll()
    {
        var dragSource = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountOrderDragBehavior.cs");
        Assert.Contains("DragDrop.DoDragDrop", dragSource, StringComparison.Ordinal);
        Assert.Contains("DataObject(DragFormat", dragSource, StringComparison.Ordinal);
        Assert.Contains("AdornerLayer", dragSource, StringComparison.Ordinal);
        Assert.Contains("SystemParameters.MinimumHorizontalDragDistance", dragSource, StringComparison.Ordinal);
        Assert.Contains("ScrollToVerticalOffset", dragSource, StringComparison.Ordinal);
        Assert.Contains(
            "AccountOrderDragController",
            TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogInteraction.cs"),
            StringComparison.Ordinal);
    }

    private static void AssertThresholdTextBox(XElement textBox)
    {
        Assert.Contains("RawText", textBox.Attribute("Text")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("Mode=OneWay", textBox.Attribute("Text")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains(
            "HelpText",
            textBox.Attribute("AutomationProperties.HelpText")?.Value ?? string.Empty,
            StringComparison.Ordinal);
    }

    private static void AssertThresholdSlider(XElement slider)
    {
        Assert.Contains("Minimum", slider.Attribute("Minimum")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("Maximum", slider.Attribute("Maximum")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("SliderValue", slider.Attribute("Value")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("Mode=OneWay", slider.Attribute("Value")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal("1", slider.Attribute("TickFrequency")?.Value);
        Assert.Equal("True", slider.Attribute("IsSnapToTickEnabled")?.Value);
        Assert.Contains(
            "HelpText",
            slider.Attribute("AutomationProperties.HelpText")?.Value ?? string.Empty,
            StringComparison.Ordinal);
    }

    private static bool IsThresholdTextBox(XElement element) =>
        element.Name.LocalName == "TextBox" &&
        (element.Attribute("Style")?.Value.Contains("SettingsThresholdTextBox", StringComparison.Ordinal) ?? false);

    private static bool IsThresholdSlider(XElement element) =>
        element.Name.LocalName == "Slider" &&
        (element.Attribute("Style")?.Value.Contains("SettingsSliderStyle", StringComparison.Ordinal) ?? false);

    private static bool IsSwitch(XElement element) =>
        element.Name.LocalName == "ToggleButton" &&
        (element.Attribute("Style")?.Value.Contains("SettingsSwitchStyle", StringComparison.Ordinal) ?? false);

    [Fact]
    public void UnifiedSettingsHasNoDisplaySectionVisibleProseOrCallouts()
    {
        var xaml = ReadDialogXaml("SettingsDialog");
        Assert.DoesNotContain("Display", xaml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("PulseCallout", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("PulseErrorCallout", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("TextWrapping=\"Wrap\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("All metrics are hidden", xaml, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("metric visibility", xaml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AutomationProperties.LiveSetting=\"Polite\"", xaml, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.HelpText", xaml, StringComparison.Ordinal);
        Assert.Contains("Style=\"{StaticResource SettingsToolTip}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"/BaboJUPulse;component/Tray/SettingsStyles.xaml\"", xaml, StringComparison.Ordinal);

        var styles = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsStyles.xaml");
        Assert.DoesNotContain("StaticResource Brush.", styles, StringComparison.Ordinal);
        Assert.DoesNotContain("SystemColors.", styles, StringComparison.Ordinal);
        Assert.Contains("SettingsSwitchStyle", styles, StringComparison.Ordinal);
        Assert.Contains("SettingsSliderStyle", styles, StringComparison.Ordinal);
        Assert.Contains("SettingsThresholdTextBox", styles, StringComparison.Ordinal);
    }

    [Fact]
    public void TrayPopupHasOneSettingsEntryWithOneMatchedHostSubscription()
    {
        const string settingsEvent = "Settings" + "Requested";
        var hostPath = "src/BaboJUPulse/Tray/TraySecondarySettingsHost.cs";
        var source = TrackedFiles.ReadText(hostPath);
        var popup = TrackedFiles.ReadText("src/BaboJUPulse/Tray/TrayPopup.xaml.cs");
        Assert.Equal(1, SourceSyntaxContracts.CountEventInvocations(popup, settingsEvent));
        SourceSyntaxContracts.AssertSingleHostSubscription(
            source,
            settingsEvent,
            "popup",
            "_popup",
            "OnSettingsRequested");

        foreach (var file in TrackedFiles.All().Where(path =>
                     path.EndsWith(".cs", StringComparison.Ordinal) ||
                     path.EndsWith(".xaml", StringComparison.Ordinal)))
        {
            var expected = string.Equals(file, hostPath, StringComparison.Ordinal) ? 2 : 0;
            Assert.Equal(
                expected,
                SourceSyntaxContracts.CountEventSubscriptions(TrackedFiles.ReadText(file), settingsEvent));
        }

        foreach (var retiredName in new[]
                 {
                     "NotificationSettings" + "Requested",
                     "Startup" + "Requested",
                     "OnNotifications" + "Click",
                     "OnStartup" + "Click",
                 })
        {
            foreach (var file in TrackedFiles.All().Where(path =>
                         path.EndsWith(".cs", StringComparison.Ordinal) ||
                         path.EndsWith(".xaml", StringComparison.Ordinal) ||
                         path.EndsWith(".md", StringComparison.Ordinal)))
            {
                Assert.DoesNotContain(
                    retiredName,
                    TrackedFiles.ReadText(file),
                    StringComparison.Ordinal);
            }
        }

        var coordinator = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogRunCoordinator.cs");
        Assert.Contains("Owner = _popup", coordinator, StringComparison.Ordinal);
        Assert.Contains("CenterScreen", ReadDialogXaml("SettingsDialog"), StringComparison.Ordinal);
        Assert.Contains("AccountOrderPreview", coordinator, StringComparison.Ordinal);
        Assert.Contains(
            "MessageBoxResult.No",
            TrackedFiles.ReadText("src/BaboJUPulse/Tray/StartupConfirmationPrompt.cs"),
            StringComparison.Ordinal);
    }

    private static string? ToolTipContent(XElement owner) =>
        owner.Elements()
            .FirstOrDefault(element => element.Name.LocalName.EndsWith(".ToolTip", StringComparison.Ordinal))
            ?.Elements()
            .SingleOrDefault(element => element.Name.LocalName == "ToolTip")
            ?.Attribute("Content")
            ?.Value;

    private static string BoundToolTip(string path) =>
        $"{{Binding PlacementTarget.DataContext.{path}, RelativeSource={{RelativeSource Self}}}}";

    private static XDocument LoadDialogXaml(string dialogName) =>
        XDocument.Parse(ReadDialogXaml(dialogName));

    private static string ReadDialogXaml(string dialogName) =>
        TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml");

    private static string? Named(XElement element) =>
        element.Attribute(XName.Get("Name", XamlNamespace))?.Value;

    private static int CountOccurrences(
        string text,
        string value,
        StringComparison comparison = StringComparison.Ordinal)
    {
        var count = 0;
        var index = text.IndexOf(value, comparison);
        while (index >= 0)
        {
            count++;
            index = text.IndexOf(value, index + value.Length, comparison);
        }

        return count;
    }
}
