using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// Source-contract checks for the compact Tray Popup shell. The WPF application assembly
/// cannot run in the portable test process, so these protect the semantic theme usage,
/// arc and meter instantiation rules, notice placement, accessible names, and code-behind
/// routing behavior that later slices and reviews depend on.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class TrayPopupContractTests
{
    private const string XamlPath = "src/BaboJUPulse/Tray/TrayPopup.xaml";
    private const string CodePath = "src/BaboJUPulse/Tray/TrayPopup.xaml.cs";
    private const string AppCodePath = "src/BaboJUPulse/App.xaml.cs";
    private const string ControllerPath = "src/BaboJUPulse/Tray/AccountUiController.cs";
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] HeaderClickHandlers = ["OnSettingsClick", "OnCloseClick"];

    [Fact]
    public void PopupUsesSemanticCompactWindowAndDynamicThemeBrushes()
    {
        var text = TrackedFiles.ReadText(XamlPath);

        Assert.Contains("Style=\"{StaticResource PulseWindow}\"", text, StringComparison.Ordinal);
        Assert.Contains("Width=\"324\"", text, StringComparison.Ordinal);
        Assert.Contains("SizeToContent=\"Height\"", text, StringComparison.Ordinal);
        Assert.Contains("MaxHeight=\"520\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Width=\"420\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Height=\"720\"", text, StringComparison.Ordinal);
        Assert.Contains("WindowStyle=\"None\"", text, StringComparison.Ordinal);
        Assert.Contains("ResizeMode=\"NoResize\"", text, StringComparison.Ordinal);
        Assert.Contains("ShowInTaskbar=\"False\"", text, StringComparison.Ordinal);
        Assert.Contains("WindowStartupLocation=\"Manual\"", text, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.Name=\"BaboJUPulse Tray Popup\"", text, StringComparison.Ordinal);
        Assert.Contains("DynamicResource Brush.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("StaticResource Brush.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("SystemColors.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("AllowsTransparency", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Opacity", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MoreActionsToggle", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Quota.IsConfigured", text, StringComparison.Ordinal);
        Assert.DoesNotContain("GpuSharedMemory", text, StringComparison.Ordinal);
        Assert.DoesNotContain("used / total", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Refresh all", text, StringComparison.Ordinal);

        var window = LoadXaml().Root;
        Assert.NotNull(window);
        Assert.Null(window.Attribute("MinWidth"));
        Assert.Null(window.Attribute("MinHeight"));
    }

    [Fact]
    public void GaugeTilesUseTwoColumnArcLayoutAndReadout()
    {
        var document = LoadXaml();
        var gaugeItems = document.Descendants()
            .Single(element =>
                element.Name.LocalName == "ItemsControl"
                && element.Attribute("ItemsSource")?.Value == "{Binding Metrics.VisibleMetrics}");
        var panel = gaugeItems.Descendants()
            .Single(element => element.Name.LocalName == "UniformGrid");
        Assert.Equal("2", panel.Attribute("Columns")?.Value);

        var staticTrack = document.Descendants()
            .Single(element =>
                element.Name.LocalName == "Path"
                && element.Attribute("Data")?.Value == "M 12.82,62 A 36,36 0 1 1 75.18,62");
        Assert.Equal(
            "{DynamicResource Brush.Meter.Track}",
            staticTrack.Attribute("Stroke")?.Value);
        Assert.Equal("6.5", staticTrack.Attribute("StrokeThickness")?.Value);
        Assert.Equal("Round", staticTrack.Attribute("StrokeStartLineCap")?.Value);
        Assert.Equal("Round", staticTrack.Attribute("StrokeEndLineCap")?.Value);

        Assert.Contains(
            document.Descendants(),
            element => element.Name.LocalName == "TextBlock"
                && element.Attribute("Text")?.Value == "{Binding CompactValue}");
        Assert.Contains(
            document.Descendants(),
            element => element.Name.LocalName == "TextBlock"
                && element.Attribute("Text")?.Value == "{Binding ShortLabel}");
        Assert.Contains(
            document.Descendants(),
            element => element.Name.LocalName == "TextBlock"
                && element.Attribute("Text")?.Value == "{Binding Metrics.EmptyMetricsMessage}");
    }

    [Fact]
    public void DynamicArcIsOnlyInstantiatedInsideHasMeterTemplateAndUsesToneColors()
    {
        var document = LoadXaml();
        var arcPath = document.Descendants()
            .Single(element =>
                element.Name.LocalName == "Path"
                && element.Attribute("Data")?.Value.Contains(
                    "ArcGeometryConverter",
                    StringComparison.Ordinal) == true);
        var template = arcPath.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName == "DataTemplate");
        Assert.NotNull(template);
        var trigger = arcPath.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName == "DataTrigger");
        Assert.NotNull(trigger);
        Assert.Equal("{Binding HasMeter}", trigger.Attribute("Binding")?.Value);
        Assert.Equal("True", trigger.Attribute("Value")?.Value);
        Assert.Contains("MeterPercent", arcPath.Attribute("Data")?.Value, StringComparison.Ordinal);
        Assert.Equal("6.5", arcPath.Attribute("StrokeThickness")?.Value);
        Assert.Equal("Round", arcPath.Attribute("StrokeStartLineCap")?.Value);
        Assert.Equal("Round", arcPath.Attribute("StrokeEndLineCap")?.Value);
        Assert.Equal("88", arcPath.Attribute("Width")?.Value);
        Assert.Equal("88", arcPath.Attribute("Height")?.Value);
        Assert.Equal("0", arcPath.Attribute("Canvas.Left")?.Value);
        Assert.Equal("0", arcPath.Attribute("Canvas.Top")?.Value);

        var arcContent = arcPath.Ancestors()
            .First(ancestor => ancestor.Name.LocalName == "ContentControl");
        Assert.Equal("88", arcContent.Attribute("Width")?.Value);
        Assert.Equal("88", arcContent.Attribute("Height")?.Value);
        Assert.Equal("0", arcContent.Attribute("Canvas.Left")?.Value);
        Assert.Equal("0", arcContent.Attribute("Canvas.Top")?.Value);

        var tones = arcPath.Descendants()
            .Where(element => element.Name.LocalName == "DataTrigger")
            .Select(element => element.Attribute("Value")?.Value)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var tone in new[] { "Normal", "Caution", "Critical", "Stale" })
        {
            Assert.Contains(tone, tones);
        }
    }

    [Fact]
    public void TheThreeQuotaMetersUseSeparateTemplatesGuardedByTheirOwnValues()
    {
        var progressBars = LoadXaml().Descendants()
            .Where(element => element.Name.LocalName == "ProgressBar")
            .ToList();

        Assert.Equal(3, progressBars.Count);
        AssertQuotaMeter(progressBars, "PrimaryUsedPercent", "HasPrimaryMeter", "PrimaryTone");
        AssertQuotaMeter(progressBars, "SecondaryUsedPercent", "HasSecondaryMeter", "SecondaryTone");
        var monthly = AssertQuotaMeter(progressBars, "MonthlyQuota.UsedPercent", "MonthlyQuota.HasMeter", "MonthlyQuota.Tone");
        Assert.Equal("Monthly quota used", monthly.Attribute("AutomationProperties.Name")?.Value);
    }

    [Fact]
    public void EachQuotaWindowOwnsOneLineWithSharedColumnsAndCenteredContent()
    {
        var readout = FindQuotaReadout(LoadXaml());

        Assert.Equal("True", readout.Attribute("Grid.IsSharedSizeScope")?.Value);
        var rowDefinitions = Assert.Single(readout.Elements(), element => element.Name.LocalName == "Grid.RowDefinitions");
        Assert.Equal(["Auto", "Auto", "Auto"], rowDefinitions.Elements().Select(element => element.Attribute("Height")?.Value));
        AssertQuotaLine(readout, "0", "ShowTwinMeters", "PrimaryUsedPercent", "PrimaryWindowLabel", "PrimaryPercentText");
        AssertQuotaLine(readout, "1", "ShowTwinMeters", "SecondaryUsedPercent", "SecondaryWindowLabel", "SecondaryPercentText");
        AssertQuotaLine(readout, "2", "ShowMonthlyQuota", "MonthlyQuota.UsedPercent", "MonthlyQuota.Label", "MonthlyQuota.PercentText");
    }

    [Fact]
    public void AccountStatusReplacesTheShorterWindowsAndActionsRetainTheMonthlyRowHeight()
    {
        var readout = FindQuotaReadout(LoadXaml());
        var status = Assert.Single(readout.Elements(), element => element.Attribute("Text")?.Value == "{Binding StatusText}");

        Assert.Equal("0", status.Attribute("Grid.Row")?.Value);
        var trigger = Assert.Single(status.Descendants(), element =>
            element.Name.LocalName == "DataTrigger"
            && element.Attribute("Binding")?.Value == "{Binding ShowTwinMeters}");
        Assert.Equal("True", trigger.Attribute("Value")?.Value);
        var setter = Assert.Single(trigger.Elements());
        Assert.Equal("Visibility", setter.Attribute("Property")?.Value);
        Assert.Equal("Collapsed", setter.Attribute("Value")?.Value);
        AssertMonthlyQuotaRetainsHeightForActions(readout, "IsMouseOver");
        AssertMonthlyQuotaRetainsHeightForActions(readout, "IsKeyboardFocusWithin");
    }

    [Fact]
    public void PinnedOutcomeOverridesRowHoverFocusAndOnlyAdmittedRefreshPins()
    {
        var document = LoadXaml();
        var accountList = Assert.Single(document.Descendants(), element => element.Name.LocalName == "ListBox");
        var accountTemplate = accountList.Descendants().First(element => element.Name.LocalName == "DataTemplate");
        var row = accountTemplate.Elements().First();
        Assert.Equal("OnAccountRowMouseEnter", row.Attribute("MouseEnter")?.Value);

        var readout = FindQuotaReadout(document);
        var readoutStyle = Assert.Single(
            Assert.Single(readout.Elements(), element => element.Name.LocalName == "Grid.Style").Elements(),
            element => element.Name.LocalName == "Style");
        var readoutTriggers = Assert.Single(readoutStyle.Elements(), element => element.Name.LocalName == "Style.Triggers").Elements().ToList();
        var readoutPin = readoutTriggers[^1];
        Assert.Equal("DataTrigger", readoutPin.Name.LocalName);
        Assert.Equal("{Binding IsOutcomePinned}", readoutPin.Attribute("Binding")?.Value);
        Assert.Equal("True", readoutPin.Attribute("Value")?.Value);
        var readoutSetter = Assert.Single(readoutPin.Elements());
        Assert.Equal("Visibility", readoutSetter.Attribute("Property")?.Value);
        Assert.Equal("Visible", readoutSetter.Attribute("Value")?.Value);

        var refreshButton = document.Descendants().Single(element =>
            element.Name.LocalName == "Button"
            && element.Attribute("AutomationProperties.Name")?.Value == "Refresh quota");
        var actionStrip = Assert.IsType<XElement>(refreshButton.Parent);
        Assert.Equal("StackPanel", actionStrip.Name.LocalName);
        var actionStyle = Assert.Single(
            Assert.Single(actionStrip.Elements(), element => element.Name.LocalName == "StackPanel.Style").Elements(),
            element => element.Name.LocalName == "Style");
        var actionTriggers = Assert.Single(actionStyle.Elements(), element => element.Name.LocalName == "Style.Triggers").Elements().ToList();
        var actionPin = actionTriggers[^1];
        Assert.Equal("DataTrigger", actionPin.Name.LocalName);
        Assert.Equal("{Binding IsOutcomePinned}", actionPin.Attribute("Binding")?.Value);
        Assert.Equal("True", actionPin.Attribute("Value")?.Value);
        var actionSetter = Assert.Single(actionPin.Elements());
        Assert.Equal("Visibility", actionSetter.Attribute("Property")?.Value);
        Assert.Equal("Collapsed", actionSetter.Attribute("Value")?.Value);

        var code = Compact(TrackedFiles.ReadText(CodePath));
        var refreshClick = MethodBody(code, "OnRefreshQuotaClick");
        Assert.Contains("varowner=TrayPopupWindowController.FindRowOwner(sender);", refreshClick, StringComparison.Ordinal);
        Assert.Contains("RaiseAccountAction(sender,RefreshQuotaRequested,args);", refreshClick, StringComparison.Ordinal);
        Assert.Contains("if(args.Admitted)", refreshClick, StringComparison.Ordinal);
        Assert.Contains("_windowController.PinRow(row,owner);", refreshClick, StringComparison.Ordinal);
        Assert.DoesNotContain("MarkRefreshAdmitted", refreshClick, StringComparison.Ordinal);
        Assert.Contains(
            "_windowController.ClearEnteredRowPin(sender);",
            MethodBody(code, "OnAccountRowMouseEnter"),
            StringComparison.Ordinal);
        var keyDown = MethodBody(code, "OnPreviewKeyDown");
        Assert.Contains("if(!e.IsRepeat){_windowController.ClearFocusedRowPin();}", keyDown, StringComparison.Ordinal);
        Assert.Contains("_windowController.Dismiss();", MethodBody(code, "HidePopup"), StringComparison.Ordinal);
        Assert.Contains("_windowController.ClearRowPins();", MethodBody(code, "OnClosed"), StringComparison.Ordinal);
        Assert.Contains("ClearRowPins();", MethodBody(code, "Hide"), StringComparison.Ordinal);
        Assert.Contains("PinOutcome(row.AccountId);", MethodBody(code, "PinRow"), StringComparison.Ordinal);
        Assert.Contains("owner?.Focus();", MethodBody(code, "PinRow"), StringComparison.Ordinal);
        Assert.Contains("ClearOutcomePin(row.AccountId);", MethodBody(code, "ClearFocusedRowPin"), StringComparison.Ordinal);
        Assert.Contains("ClearOutcomePin(row.AccountId);", MethodBody(code, "ClearEnteredRowPin"), StringComparison.Ordinal);
        Assert.Contains("ClearOutcomePins();", MethodBody(code, "ClearRowPins"), StringComparison.Ordinal);
    }

    private static XElement FindQuotaReadout(XDocument document)
    {
        var status = Assert.Single(document.Descendants(), element =>
            element.Name.LocalName == "TextBlock" && element.Attribute("Text")?.Value == "{Binding StatusText}");
        return Assert.IsType<XElement>(status.Parent);
    }

    private static void AssertQuotaLine(
        XElement readout,
        string row,
        string visibilityPath,
        string valuePath,
        string labelPath,
        string textPath)
    {
        var line = Assert.Single(readout.Elements(), element =>
            element.Name.LocalName == "Grid" && element.Attribute("Grid.Row")?.Value == row);
        Assert.Equal(
            $"{{Binding {visibilityPath}, Converter={{StaticResource BooleanToVisibilityConverter}}}}",
            line.Attribute("Visibility")?.Value);
        Assert.Equal(row == "0" ? null : "0,3,0,0", line.Attribute("Margin")?.Value);
        Assert.Null(line.Attribute("Height"));
        Assert.Null(line.Attribute("MinHeight"));

        var columns = Assert.Single(line.Elements(), element => element.Name.LocalName == "Grid.ColumnDefinitions");
        Assert.Equal(["*", "Auto", "Auto"], columns.Elements().Select(element => element.Attribute("Width")?.Value));
        Assert.Equal(
            [null, "WindowLabel", "WindowValue"],
            columns.Elements().Select(element => element.Attribute("SharedSizeGroup")?.Value));

        var cells = line.Elements().Where(element => element.Attribute("Grid.Column") is not null).ToList();
        Assert.Equal(["0", "1", "2"], cells.Select(element => element.Attribute("Grid.Column")?.Value));
        Assert.All(cells, cell => Assert.Equal("Center", cell.Attribute("VerticalAlignment")?.Value));
        AssertQuotaTrack(cells[0], valuePath);
        AssertQuotaText(cells[1], labelPath, margin: null, fontSize: "10");
        Assert.Equal("CharacterEllipsis", cells[1].Attribute("TextTrimming")?.Value);
        Assert.Equal("48", cells[1].Attribute("MaxWidth")?.Value);
        AssertQuotaText(cells[2], textPath, margin: "4,0,0,0", fontSize: "11");
        Assert.Equal("SemiBold", cells[2].Attribute("FontWeight")?.Value);
        Assert.Equal("Right", cells[2].Attribute("TextAlignment")?.Value);
        Assert.Equal("Tabular", cells[2].Attribute("Typography.NumeralAlignment")?.Value);
    }

    private static void AssertQuotaTrack(XElement track, string valuePath)
    {
        Assert.Equal("0,0,8,0", track.Attribute("Margin")?.Value);
        var content = Assert.Single(
            track.DescendantsAndSelf(), element => element.Name.LocalName == "ContentControl");
        Assert.Equal("Stretch", content.Attribute("HorizontalAlignment")?.Value);
        Assert.Equal("Stretch", content.Attribute("HorizontalContentAlignment")?.Value);
        Assert.Equal("Center", content.Attribute("VerticalAlignment")?.Value);
        Assert.Single(track.Descendants(), element =>
            element.Name.LocalName == "ProgressBar"
            && element.Attribute("Value")?.Value == $"{{Binding {valuePath}, Mode=OneWay}}");
    }

    private static void AssertQuotaText(XElement text, string path, string? margin, string fontSize)
    {
        Assert.Equal("TextBlock", text.Name.LocalName);
        Assert.Equal($"{{Binding {path}}}", text.Attribute("Text")?.Value);
        Assert.Equal(margin, text.Attribute("Margin")?.Value);
        Assert.Equal(fontSize, text.Attribute("FontSize")?.Value);
        Assert.Equal("NoWrap", text.Attribute("TextWrapping")?.Value);
    }

    private static XElement AssertQuotaMeter(
        List<XElement> progressBars,
        string valuePath,
        string guardPath,
        string tonePath)
    {
        var progressBar = Assert.Single(progressBars, element =>
            element.Attribute("Value")?.Value == $"{{Binding {valuePath}, Mode=OneWay}}");
        Assert.Equal("DataTemplate", progressBar.Parent?.Name.LocalName);
        var templateSetter = progressBar.Ancestors().First(element => element.Name.LocalName == "Setter");
        Assert.Equal("ContentTemplate", templateSetter.Attribute("Property")?.Value);
        var trigger = templateSetter.Parent;
        Assert.Equal("DataTrigger", trigger?.Name.LocalName);
        Assert.Equal($"{{Binding {guardPath}}}", trigger?.Attribute("Binding")?.Value);
        Assert.Equal("True", trigger?.Attribute("Value")?.Value);
        var contentStyle = templateSetter.Ancestors().First(element => element.Name.LocalName == "Style");
        Assert.Contains(contentStyle.Elements(), element =>
            element.Attribute("Property")?.Value == "ContentTemplate"
            && element.Attribute("Value")?.Value == "{x:Null}");

        var style = Assert.Single(progressBar.Descendants(), element => element.Name.LocalName == "Style");
        Assert.Equal("{StaticResource PulseTwinTrackMeter}", style.Attribute("BasedOn")?.Value);
        Assert.Contains(
            style.Descendants(),
            element => element.Name.LocalName == "DataTrigger"
                && element.Attribute("Binding")?.Value == $"{{Binding {tonePath}}}"
                && element.Attribute("Value")?.Value == "Critical");
        return progressBar;
    }

    private static void AssertMonthlyQuotaRetainsHeightForActions(XElement row, string activeState)
    {
        var trigger = Assert.Single(row.Descendants(), element =>
            element.Name.LocalName == "MultiDataTrigger" && element.Descendants().Any(condition =>
                condition.Attribute("Binding")?.Value ==
                $"{{Binding {activeState}, RelativeSource={{RelativeSource AncestorType={{x:Type ListBoxItem}}}}}}"));
        Assert.Contains(
            trigger.Descendants(),
            element => element.Name.LocalName == "Condition"
                && element.Attribute("Binding")?.Value == "{Binding ShowMonthlyQuota}"
                && element.Attribute("Value")?.Value == "True");
        Assert.Contains(
            trigger.Elements(),
            element => element.Name.LocalName == "Setter"
                && element.Attribute("Property")?.Value == "Visibility"
                && element.Attribute("Value")?.Value == "Hidden");
    }

    [Fact]
    public void NoticesRemainOutsideIndividualAccountRows()
    {
        var document = LoadXaml();
        var accountList = document.Descendants()
            .Single(element => element.Name.LocalName == "ListBox");

        var preferencesNotice = document.Descendants()
            .Single(element => element.Attribute("Text")?.Value == "{Binding PreferencesNotice}");
        var collectionNotice = document.Descendants()
            .Single(element => element.Attribute("Text")?.Value == "{Binding AccountCollectionNoticeText}");
        var actionNotice = document.Descendants()
            .Single(element => element.Attribute("Text")?.Value == "{Binding Quota.NoticeText}");
        var feedbackNotices = document.Descendants()
            .Single(element => element.Attribute("ItemsSource")?.Value == "{Binding FeedbackNotices}");

        Assert.DoesNotContain(preferencesNotice, accountList.Descendants());
        Assert.DoesNotContain(collectionNotice, accountList.Descendants());
        Assert.DoesNotContain(actionNotice, accountList.Descendants());
        Assert.DoesNotContain(feedbackNotices, accountList.Descendants());
        Assert.Contains(
            feedbackNotices.Ancestors(),
            ancestor => ancestor.Name.LocalName == "ScrollViewer");

        var collectionNoticeContainer = collectionNotice.Ancestors()
            .First(ancestor => ancestor.Name.LocalName == "Border");
        var actionNoticeContainer = actionNotice.Ancestors()
            .First(ancestor => ancestor.Name.LocalName == "Border");
        Assert.Contains(
            "HasAccountCollectionNotice",
            collectionNoticeContainer.Attribute("Visibility")?.Value,
            StringComparison.Ordinal);
        Assert.Contains(
            "Quota.HasNotice",
            actionNoticeContainer.Attribute("Visibility")?.Value,
            StringComparison.Ordinal);
        Assert.Contains(
            "HasFeedbackNotices",
            feedbackNotices.Attribute("Visibility")?.Value,
            StringComparison.Ordinal);

        var accountTemplate = accountList.Descendants()
            .First(element => element.Name.LocalName == "DataTemplate");
        Assert.DoesNotContain(
            new[] { preferencesNotice, collectionNotice, actionNotice, feedbackNotices },
            notice => accountTemplate.Descendants().Contains(notice));
    }

    [Fact]
    public void FeedbackNoticesExposeSeverityIconsAccessibleLabelsDismissAndWrapping()
    {
        var document = LoadXaml();
        var list = document.Descendants()
            .Single(element => element.Attribute("ItemsSource")?.Value == "{Binding FeedbackNotices}");
        Assert.Equal("ItemsControl", list.Name.LocalName);
        Assert.Equal("Account operation notices", list.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal("Stretch", list.Attribute("HorizontalContentAlignment")?.Value);
        Assert.Contains(
            list.Ancestors(),
            ancestor => ancestor.Name.LocalName == "ScrollViewer");
        Assert.Single(
            document.Descendants(),
            element => element.Name.LocalName == "ScrollViewer");

        var template = list.Descendants().Single(element => element.Name.LocalName == "DataTemplate");
        var root = template.Elements().Single();
        Assert.Equal("Border", root.Name.LocalName);
        Assert.Equal("{Binding AccessibleName}", root.Attribute("AutomationProperties.Name")?.Value);
        var templateText = template.ToString();
        foreach (var expected in new[]
                 {
                     "{Binding Severity}",
                     "Value=\"Warning\"",
                     "{StaticResource Icon.Info}",
                     "{StaticResource Icon.Warning}",
                     "{DynamicResource Brush.Text.Accent}",
                     "{DynamicResource Brush.Status.Caution.Foreground}",
                     "{DynamicResource Brush.Status.Caution.Background}",
                     "{DynamicResource Brush.Status.Caution.Fill}",
                     "{Binding SeverityLabel}",
                     "{Binding Message}",
                     "TextWrapping=\"Wrap\"",
                 })
        {
            Assert.Contains(expected, templateText, StringComparison.Ordinal);
        }

        var dismiss = template.Descendants()
            .Single(element =>
                element.Name.LocalName == "Button"
                && element.Attribute("Click")?.Value == "OnDismissFeedbackNoticeClick");
        Assert.Equal("{Binding DismissAccessibleName}", dismiss.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal("{Binding Message}", dismiss.Attribute("Tag")?.Value);
        Assert.Equal("Dismiss notice", dismiss.Attribute("ToolTip")?.Value);
        Assert.Equal("Dismiss this notice.", dismiss.Attribute("AutomationProperties.HelpText")?.Value);
        Assert.Contains(
            dismiss.Descendants(),
            element => element.Name.LocalName == "Path"
                && element.Attribute("Data")?.Value == "{StaticResource Icon.Close}");

        var code = TrackedFiles.ReadText(CodePath);
        var handler = MethodBody(Compact(code), "OnDismissFeedbackNoticeClick");
        Assert.Contains("if(senderisFrameworkElement{Tag:stringmessage})", handler, StringComparison.Ordinal);
        Assert.Contains("_viewModel?.DismissFeedbackNotice(message);", handler, StringComparison.Ordinal);
    }

    [Fact]
    public void RequiredCommandsAccessibleNamesAndNamedControlsRemainIntact()
    {
        var document = LoadXaml();
        var elements = document.Descendants().ToList();

        var accessibleNames = elements
            .Select(element => element.Attribute("AutomationProperties.Name")?.Value)
            .Where(value => !string.IsNullOrEmpty(value))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var expected in new[]
                 {
                     "BaboJUPulse Tray Popup",
                     "Open Settings",
                     "Close BaboJUPulse",
                     "Add account",
                     "Configured accounts",
                     "Refresh quota",
                     "Finish setup",
                     "Rename account alias",
                     "Disable quota monitoring",
                     "Enable quota monitoring",
                     "Rebind account",
                     "Replace account key",
                     "Remove account",
                 })
        {
            Assert.Contains(expected, accessibleNames);
        }

        Assert.DoesNotContain("More account actions", accessibleNames);
        Assert.DoesNotContain("Open notification settings", accessibleNames);
        Assert.DoesNotContain("Open startup settings", accessibleNames);

        var clickHandlers = elements
            .Select(element => element.Attribute("Click")?.Value)
            .Where(value => !string.IsNullOrEmpty(value))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var expected in new[]
                 {
                     "OnSettingsClick",
                     "OnCloseClick",
                     "OnAddAccountClick",
                     "OnRefreshQuotaClick",
                     "OnFinishSetupClick",
                     "OnRenameAccountClick",
                     "OnDisableAccountClick",
                     "OnEnableAccountClick",
                     "OnRebindAccountClick",
                     "OnReplaceKeyClick",
                     "OnRemoveAccountClick",
                 })
        {
            Assert.Contains(expected, clickHandlers);
        }

        Assert.DoesNotContain("OnNotifications" + "Click", clickHandlers);
        Assert.DoesNotContain("OnStartup" + "Click", clickHandlers);

        var namedElements = elements
            .Select(element => element.Attribute(XName.Get("Name", XamlNamespace))?.Value)
            .Where(value => !string.IsNullOrEmpty(value))
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("CloseButton", namedElements);
        Assert.DoesNotContain("MoreActionsToggle", namedElements);

        var toolTips = elements
            .Select(element => element.Attribute("ToolTip")?.Value)
            .Where(value => !string.IsNullOrEmpty(value))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var expected in new[]
                 {
                     "Settings",
                     "Close",
                     "Finish setup",
                     "Rename account",
                     "Disable monitoring",
                     "Enable monitoring",
                     "Rebind account",
                     "Replace account key",
                     "Remove account",
                 })
        {
            Assert.Contains(expected, toolTips);
        }

        var refreshButton = elements.Single(element =>
            element.Name.LocalName == "Button"
            && element.Attribute("AutomationProperties.Name")?.Value == "Refresh quota");
        Assert.Equal("{Binding RefreshTooltip}", refreshButton.Attribute("ToolTip")?.Value);
        Assert.Equal("True", refreshButton.Attribute("ToolTipService.ShowOnDisabled")?.Value);

        Assert.DoesNotContain("Display and account settings", toolTips);
        Assert.DoesNotContain("Notification settings", toolTips);
        Assert.DoesNotContain("Startup settings", toolTips);

        var actionNames = new[]
        {
            "Refresh quota",
            "Finish setup",
            "Rename account alias",
            "Disable quota monitoring",
            "Enable quota monitoring",
            "Rebind account",
            "Replace account key",
            "Remove account",
        };
        foreach (var actionName in actionNames)
        {
            var button = elements.Single(element =>
                element.Name.LocalName == "Button"
                && element.Attribute("AutomationProperties.Name")?.Value == actionName);
            Assert.Equal("{Binding}", button.Attribute("Tag")?.Value);
        }

        var finishSetup = elements.Single(element =>
            element.Name.LocalName == "Button"
            && element.Attribute("AutomationProperties.Name")?.Value == "Finish setup");
        Assert.Equal(
            "{Binding CanFinishSetup, Converter={StaticResource BooleanToVisibilityConverter}}",
            finishSetup.Attribute("Visibility")?.Value);
        Assert.Equal("{StaticResource PulseRowActionButton}", finishSetup.Attribute("Style")?.Value);

        Assert.Contains(
            elements,
            element => element.Name.LocalName == "Button"
                && element.Attribute("Style")?.Value == "{StaticResource PulseRowDangerActionButton}"
                && element.Attribute("AutomationProperties.Name")?.Value == "Remove account");
    }

    [Fact]
    public void PopupWindowForwardsEveryFactAndDetachesItsHandlers()
    {
        var source = TrackedFiles.ReadText(CodePath);
        var compact = Compact(source);

        Assert.DoesNotContain("Topmost", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Topmost", TrackedFiles.ReadText(XamlPath), StringComparison.Ordinal);
        foreach (var forbidden in new[]
                 {
                     "SetWindowsHookEx",
                     "GetForegroundWindow",
                     "WH_MOUSE_LL",
                     "WH_KEYBOARD_LL",
                     "LowLevelMouse",
                     "LowLevelKeyboard",
                 })
        {
            Assert.DoesNotContain(forbidden, compact, StringComparison.Ordinal);
        }

        Assert.Equal(1, Occurrences(compact, "ComponentDispatcher.LeaveThreadModal+="));
        Assert.Equal(1, Occurrences(compact, "ComponentDispatcher.LeaveThreadModal-="));
        foreach (var popupEvent in new[] { "Deactivated", "Closing", "Closed" })
        {
            Assert.Equal(1, Occurrences(compact, $"popup.{popupEvent}+="));
            Assert.Equal(1, Occurrences(compact, $"popup.{popupEvent}-="));
        }

        Assert.Equal(1, Occurrences(compact, "_guardTimer.Tick+="));
        Assert.Equal(1, Occurrences(compact, "_guardTimer.Tick-="));
        // A dialog deactivates the popup before WPF reports the modal loop, but WPF disables the
        // popup first, so the disabled window is what identifies an own dialog at that moment.
        Assert.Contains(
            "ComponentDispatcher.IsThreadModal||(handle!=IntPtr.Zero&&!NativeMethods.IsWindowEnabled(handle))",
            compact,
            StringComparison.Ordinal);
        // Every way an own dialog can end asks for a new decision, also when it closed before
        // its modal loop started.
        Assert.Contains(
            "if(message==NativeMethods.WindowMessageEnable){_dismissal.RequestSettle();}",
            compact,
            StringComparison.Ordinal);
        Assert.Contains("_windowController.WatchOwnDialogs();", MethodBody(compact, "OnSourceInitialized"), StringComparison.Ordinal);
        Assert.Contains("_dismissal.RequestSettle();", MethodBody(compact, "OnLeaveThreadModal"), StringComparison.Ordinal);
        Assert.Contains("_dismissal.RequestSettle();", MethodBody(compact, "OnViewModelPropertyChanged"), StringComparison.Ordinal);
        Assert.Contains("_pendingSettle=null;_dismissal.Settle();", MethodBody(compact, "RunSettle"), StringComparison.Ordinal);
        Assert.Contains("_dismissal.OnDeactivated(IsPointerButtonDown());", compact, StringComparison.Ordinal);
        Assert.Contains("NativeMethods.GetAsyncKeyState(virtualKey)", compact, StringComparison.Ordinal);
        Assert.Contains("(NativeMethods.GetAsyncKeyState(virtualKey)&0x8000)!=0", compact, StringComparison.Ordinal);
    }

    [Fact]
    public void HeaderExposesOnlySettingsAndCloseCommands()
    {
        var document = LoadXaml();
        var settingsButton = document.Descendants()
            .Single(element => element.Name.LocalName == "Button"
                && element.Attribute("Click")?.Value == "OnSettingsClick");
        var header = settingsButton.Ancestors()
            .First(ancestor => ancestor.Name.LocalName == "Border");
        var headerButtons = header.Descendants()
            .Where(element => element.Name.LocalName == "Button")
            .ToList();

        Assert.Equal(2, headerButtons.Count);
        Assert.Equal(
            HeaderClickHandlers,
            headerButtons.Select(button => button.Attribute("Click")?.Value).ToArray());
        Assert.Contains(
            headerButtons,
            button => Named(button) == "CloseButton"
                && button.Attribute("AutomationProperties.Name")?.Value == "Close BaboJUPulse");
        Assert.Contains(
            headerButtons,
            button => button.Attribute("AutomationProperties.Name")?.Value == "Open Settings");
        Assert.DoesNotContain(
            header.Descendants(),
            element => element.Attribute("Data")?.Value is "{StaticResource Icon.Notifications}" or "{StaticResource Icon.Startup}");
        Assert.DoesNotContain(
            document.Descendants().Where(element => element.Name.LocalName == "Button"),
            element => element.Attribute("Click")?.Value == "OnNotifications" + "Click"
                || element.Attribute("Click")?.Value == "OnStartup" + "Click");
    }

    [Fact]
    public void PopupCodeExposesOnlyTheSettingsRequestRoute()
    {
        var compact = Compact(TrackedFiles.ReadText(CodePath));

        Assert.Contains("publiceventEventHandler?SettingsRequested;", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("NotificationSettings" + "Requested", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("Startup" + "Requested", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("OnNotifications" + "Click", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("OnStartup" + "Click", compact, StringComparison.Ordinal);
        Assert.Contains("SettingsRequested?.Invoke(this,EventArgs.Empty);", compact, StringComparison.Ordinal);
    }

    [Fact]
    public void AccountListUsesInlineListBoxInsideSingleVerticalScrollViewer()
    {
        var document = LoadXaml();
        var accountList = Assert.Single(document.Descendants(), element => element.Name.LocalName == "ListBox");
        Assert.Equal(
            "{StaticResource PulseInlineListBox}",
            accountList.Attribute("Style")?.Value);
        Assert.Equal("{Binding AccountList.Items}", accountList.Attribute("ItemsSource")?.Value);
        Assert.Equal(
            "{Binding AccountList.SelectedAccount, Mode=TwoWay}",
            accountList.Attribute("SelectedItem")?.Value);
        Assert.Equal("36", accountList.Attribute("MinHeight")?.Value);
        Assert.Null(accountList.Attribute("MaxHeight"));
        Assert.Null(accountList.Attribute("ScrollViewer.VerticalScrollBarVisibility"));
        Assert.Null(accountList.Attribute("ScrollViewer.HorizontalScrollBarVisibility"));

        var scrollViewers = document.Descendants()
            .Where(element => element.Name.LocalName == "ScrollViewer")
            .ToList();
        var scrollViewer = Assert.Single(scrollViewers);
        Assert.Equal("Auto", scrollViewer.Attribute("VerticalScrollBarVisibility")?.Value);
        Assert.Equal("Disabled", scrollViewer.Attribute("HorizontalScrollBarVisibility")?.Value);

        var accountTemplate = accountList.Descendants()
            .First(element => element.Name.LocalName == "DataTemplate");
        var row = accountTemplate.Elements().First();
        Assert.Equal("Grid", row.Name.LocalName);
        Assert.Equal("36", row.Attribute("MinHeight")?.Value);
        Assert.Equal("Transparent", row.Attribute("Background")?.Value);
        Assert.Equal("{Binding TooltipText}", row.Attribute("ToolTip")?.Value);
        Assert.Equal("{Binding AccessibleName}", row.Attribute("AutomationProperties.Name")?.Value);

        var xaml = TrackedFiles.ReadText(XamlPath);
        Assert.DoesNotContain("ToolTip=\"{Binding DisplayAlias}\"", xaml, StringComparison.Ordinal);
        Assert.Contains("IsMouseOver, RelativeSource={RelativeSource AncestorType={x:Type ListBoxItem}}", xaml, StringComparison.Ordinal);
        Assert.Contains("IsKeyboardFocusWithin, RelativeSource={RelativeSource AncestorType={x:Type ListBoxItem}}", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Opacity", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFocusedAccountContainerExposesTheMonthlyHelpAndAccountName()
    {
        var accountList = Assert.Single(LoadXaml().Descendants(), element => element.Name.LocalName == "ListBox");
        var itemContainerStyle = Assert.Single(accountList.Elements(), element =>
            element.Name.LocalName == "ListBox.ItemContainerStyle");
        var style = Assert.Single(itemContainerStyle.Elements());
        Assert.Equal("{x:Type ListBoxItem}", style.Attribute("TargetType")?.Value);
        Assert.Equal("{StaticResource PulseListBoxItem}", style.Attribute("BasedOn")?.Value);
        Assert.Contains(style.Elements(), element =>
            element.Attribute("Property")?.Value == "AutomationProperties.Name"
            && element.Attribute("Value")?.Value == "{Binding AccessibleName}");
        Assert.Contains(style.Elements(), element =>
            element.Attribute("Property")?.Value == "AutomationProperties.HelpText"
            && element.Attribute("Value")?.Value == "{Binding AccessibleHelpText}");
    }

    [Fact]
    public void PopupCodeUsesCompactSizeRoutesAccountActionsByQuotaAccountIdAndUnsubscribesOnClosed()
    {
        var source = TrackedFiles.ReadText(CodePath);
        var compact = Compact(source);

        Assert.Contains("privateconstdoubleDesiredWidth=324;", compact, StringComparison.Ordinal);
        Assert.Contains("privateconstdoubleMaximumHeight=520;", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("MoreActionsToggle", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("CloseMoreActions", compact, StringComparison.Ordinal);

        var positionBody = MethodBody(compact, "PositionNearCursor");
        Assert.Contains(
            "maxBounds=TrayPopupPositioner.Calculate(DesiredWidth,MaximumHeight);",
            positionBody,
            StringComparison.Ordinal);
        Assert.Contains("Width=maxBounds.Width;", positionBody, StringComparison.Ordinal);
        Assert.Contains("MaxHeight=maxBounds.Height;", positionBody, StringComparison.Ordinal);
        Assert.Contains("ActualHeight>0", positionBody, StringComparison.Ordinal);
        Assert.Contains("Measure(newSize(maxBounds.Width,maxBounds.Height));", positionBody, StringComparison.Ordinal);
        Assert.Contains(
            "TrayPopupPositioner.ClampPopupHeight(DesiredSize.Height,maxBounds.Height)",
            positionBody,
            StringComparison.Ordinal);
        Assert.Contains(
            "TrayPopupPositioner.ClampPopupHeight(effectiveHeight,maxBounds.Height)",
            positionBody,
            StringComparison.Ordinal);
        Assert.Contains(
            "TrayPopupPositioner.Calculate(maxBounds.Width,effectiveHeight)",
            positionBody,
            StringComparison.Ordinal);
        Assert.DoesNotContain("MaxHeight=bounds.Height;", positionBody, StringComparison.Ordinal);
        Assert.Contains("Left=bounds.Left;", positionBody, StringComparison.Ordinal);
        Assert.Contains("Top=bounds.Top;", positionBody, StringComparison.Ordinal);

        var showBody = MethodBody(compact, "ShowAtCursor");
        var firstPosition = showBody.IndexOf("PositionNearCursor();", StringComparison.Ordinal);
        var showIndex = showBody.IndexOf("Show();", StringComparison.Ordinal);
        var updateLayout = showBody.IndexOf("UpdateLayout();", StringComparison.Ordinal);
        var secondPosition = showBody.IndexOf(
            "PositionNearCursor();",
            firstPosition + "PositionNearCursor();".Length,
            StringComparison.Ordinal);
        Assert.True(firstPosition >= 0, "ShowAtCursor must position before showing.");
        Assert.True(showIndex > firstPosition, "ShowAtCursor must show after initial positioning.");
        Assert.True(updateLayout > showIndex, "ShowAtCursor must update layout after showing.");
        Assert.True(secondPosition > updateLayout, "ShowAtCursor must reposition after the first layout pass.");

        var keyHandler = MethodBody(compact, "OnPreviewKeyDown");
        Assert.Contains("HidePopup();", keyHandler, StringComparison.Ordinal);
        Assert.Contains("e.Handled=true;", keyHandler, StringComparison.Ordinal);

        var hideBody = MethodBody(compact, "HidePopup");
        Assert.Contains("_windowController.Dismiss();", hideBody, StringComparison.Ordinal);

        foreach (var eventName in new[]
                 {
                     "RefreshQuotaRequested",
                     "FinishSetupRequested",
                     "DisableAccountRequested",
                     "EnableAccountRequested",
                     "RebindAccountRequested",
                     "ReplaceKeyRequested",
                     "RenameAccountRequested",
                     "RemoveAccountRequested",
                 })
        {
            Assert.Contains(
                $"EventHandler<AccountActionEventArgs>?{eventName};",
                compact,
                StringComparison.Ordinal);
            Assert.Contains($"On{eventName[..^"Requested".Length]}Click", compact, StringComparison.Ordinal);
        }

        var raiseBody = MethodBody(compact, "RaiseAccountAction");
        Assert.Contains("senderisFrameworkElement{Tag:AccountListItemViewModelrow}", raiseBody, StringComparison.Ordinal);
        Assert.Contains("_viewModel.AccountList.SelectedAccount=row;", raiseBody, StringComparison.Ordinal);
        Assert.Contains("newAccountActionEventArgs(row.AccountId)", raiseBody, StringComparison.Ordinal);

        Assert.Contains("publicsealedclassAccountActionEventArgs(QuotaAccountIdaccountId):EventArgs", compact, StringComparison.Ordinal);
        Assert.Contains("publicQuotaAccountIdAccountId{get;}=accountId;", compact, StringComparison.Ordinal);

        Assert.Contains("DataContextChanged+=OnDataContextChanged;", compact, StringComparison.Ordinal);
        Assert.Contains("SizeChanged+=OnSizeChanged;", compact, StringComparison.Ordinal);
        Assert.Contains("Closed+=OnClosed;", compact, StringComparison.Ordinal);
        Assert.Contains("DataContextChanged-=OnDataContextChanged;", compact, StringComparison.Ordinal);
        Assert.Contains("SizeChanged-=OnSizeChanged;", compact, StringComparison.Ordinal);
        Assert.Contains("Closed-=OnClosed;", compact, StringComparison.Ordinal);
        var sizeChangedBody = MethodBody(compact, "OnSizeChanged");
        Assert.Contains("IsVisible", sizeChangedBody, StringComparison.Ordinal);
        Assert.Contains("PositionNearCursor();", sizeChangedBody, StringComparison.Ordinal);
        Assert.Contains("DetachViewModel();", MethodBody(compact, "OnClosed"), StringComparison.Ordinal);
        Assert.Contains("SizeChanged-=OnSizeChanged;", MethodBody(compact, "OnClosed"), StringComparison.Ordinal);
    }

    [Fact]
    public void PopupAppliesNativeToolWindowStyleBeforeThemeAttachment()
    {
        var source = TrackedFiles.ReadText(CodePath);
        var compact = Compact(source);
        var initialization = MethodBody(compact, "OnSourceInitialized");
        var styling = MethodBody(compact, "ApplyToolWindow");

        var baseIndex = initialization.IndexOf("base.OnSourceInitialized(e);", StringComparison.Ordinal);
        var styleIndex = initialization.IndexOf(
            "TrayPopupWindowController.ApplyToolWindow(this);",
            StringComparison.Ordinal);
        var themeIndex = initialization.IndexOf(
            "ThemeHelper?.Attach(this,isFlyout:true);",
            StringComparison.Ordinal);
        Assert.True(baseIndex >= 0, "Source initialization must call the base implementation.");
        Assert.True(styleIndex > baseIndex, "Popup styling must follow base source initialization.");
        Assert.True(themeIndex > styleIndex, "Theme attachment must follow popup styling.");

        var handleIndex = styling.IndexOf(
            "varhandle=newSystem.Windows.Interop.WindowInteropHelper(window).Handle;",
            StringComparison.Ordinal);
        var guardIndex = styling.IndexOf(
            "if(handle==IntPtr.Zero){return;}",
            StringComparison.Ordinal);
        var nativeStyleIndex = styling.IndexOf(
            "NativeMethods.GetWindowLongPtr(",
            StringComparison.Ordinal);
        Assert.True(handleIndex >= 0, "Popup styling must read the existing popup HWND.");
        Assert.True(guardIndex > handleIndex, "Popup styling must guard a missing HWND.");
        Assert.True(nativeStyleIndex > guardIndex, "Native tool window styling must follow the handle guard.");
    }

    [Fact]
    public void OpenPopupRejectsReentryAndAlwaysReleasesItsGuard()
    {
        var compact = Compact(TrackedFiles.ReadText(AppCodePath));
        var body = MethodBody(compact, "OpenPopup");

        var guardIndex = body.IndexOf(
            "if(_isShuttingDown||_popupOpenInProgress||_popupisnot{}popup){return;}",
            StringComparison.Ordinal);
        var setIndex = body.IndexOf("_popupOpenInProgress=true;", StringComparison.Ordinal);
        var tryIndex = body.IndexOf("try{", StringComparison.Ordinal);
        var refreshIndex = body.IndexOf("_uiUpdater?.RefreshNow();", StringComparison.Ordinal);
        var requestIndex = body.IndexOf(
            "_accountUiController?.RequestPopupOpenRefresh();",
            StringComparison.Ordinal);
        var showIndex = body.IndexOf("popup.ShowNearCursor();", StringComparison.Ordinal);
        var finallyIndex = body.IndexOf("finally{", StringComparison.Ordinal);
        var clearIndex = body.IndexOf("_popupOpenInProgress=false;", StringComparison.Ordinal);

        Assert.True(guardIndex >= 0, "OpenPopup must guard against reentry and a missing popup.");
        Assert.True(setIndex > guardIndex, "The reentry guard must run before marking the popup open.");
        Assert.True(tryIndex > setIndex, "Popup opening work must run inside the guarded try block.");
        Assert.True(refreshIndex > tryIndex, "UI refresh must run inside the guarded try block.");
        Assert.True(requestIndex > refreshIndex, "Account refresh must follow the UI refresh.");
        Assert.True(showIndex > requestIndex, "The popup must open after both refresh calls.");
        Assert.DoesNotContain("popup.Activate();", body, StringComparison.Ordinal);
        Assert.True(finallyIndex > showIndex, "The open guard must be released from finally.");
        Assert.True(clearIndex > finallyIndex, "The finally block must clear the open guard.");
        Assert.DoesNotContain("catch", body, StringComparison.Ordinal);
        Assert.Contains("privatebool_popupOpenInProgress;", compact, StringComparison.Ordinal);
        Assert.Equal(4, compact.Split("_popupOpenInProgress", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public void ShutdownEndsThePopupSessionBeforeDialogsCloseOrAnythingIsAwaited()
    {
        var compact = Compact(TrackedFiles.ReadText(AppCodePath));
        var start = compact.IndexOf("Task<bool>StopSamplingAsync(){", StringComparison.Ordinal);
        Assert.True(start >= 0, "StopSamplingAsync was not found.");
        var body = compact[start..];

        var exitIndex = body.IndexOf("_popup?.BeginExit();", StringComparison.Ordinal);
        Assert.True(exitIndex >= 0, "Shutdown must tell the popup that exit started.");
        Assert.True(body.IndexOf("_accountUiController.StopAsync()", StringComparison.Ordinal) > exitIndex);
        Assert.True(body.IndexOf("await", StringComparison.Ordinal) > exitIndex);
        Assert.Contains(
            "internalvoidBeginExit()=>_dismissal.BeginExit();",
            Compact(TrackedFiles.ReadText(CodePath)),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AccountControllerRoutesEveryAccountActionByEventQuotaAccountId()
    {
        var source = TrackedFiles.ReadText(ControllerPath);
        var compact = Compact(source);

        Assert.Contains(
            "_viewModel.AccountList.Items.FirstOrDefault(item=>item.AccountId==e.AccountId)",
            compact,
            StringComparison.Ordinal);
        Assert.DoesNotContain("SelectedAccount()", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("AntigravityManualRefreshDialog", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("QuotaManualRefreshConfirmation", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("ManualRefreshAdmission", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("asyncvoidOnRefreshQuotaRequested", compact, StringComparison.Ordinal);
        Assert.Contains(
            "e.Admitted=_actions.Refresh(account.AccountId,outvarexplicitAdmission);",
            compact,
            StringComparison.Ordinal);
        Assert.Contains("TryRequestRowRefresh(accountId,outexplicitAdmission)", compact, StringComparison.Ordinal);

        foreach (var handler in new[]
                 {
                     "OnRefreshQuotaRequested",
                     "OnFinishSetupRequested",
                     "OnDisableAccountRequested",
                     "OnEnableAccountRequested",
                     "OnRebindAccountRequested",
                     "OnReplaceKeyRequested",
                     "OnRenameAccountRequested",
                     "OnRemoveAccountRequested",
                 })
        {
            var signature = $"{handler}(object?sender,AccountActionEventArgse)";
            Assert.Contains(signature, compact, StringComparison.Ordinal);
        }
    }

    private static XDocument LoadXaml() =>
        XDocument.Load(Path.Combine(RepositoryPaths.Root, XamlPath));

    private static string? Named(XElement element) =>
        element.Attribute(XName.Get("Name", XamlNamespace))?.Value;

    private static int Occurrences(string text, string value) =>
        text.Split(value, StringSplitOptions.None).Length - 1;

    private static string Compact(string text) =>
        string.Concat(text.Where(character => !char.IsWhiteSpace(character)));

    private static string MethodBody(string compactSource, string methodName)
    {
        var signature = "void" + methodName + "(";
        var start = compactSource.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{methodName} was not found in the popup code-behind.");
        var openBrace = compactSource.IndexOf('{', start);
        Assert.True(openBrace >= 0, $"{methodName} does not have a body.");

        var depth = 0;
        for (var index = openBrace; index < compactSource.Length; index++)
        {
            if (compactSource[index] == '{')
            {
                depth++;
            }
            else if (compactSource[index] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return compactSource[(openBrace + 1)..index];
                }
            }
        }

        throw new InvalidOperationException($"{methodName} body was not terminated.");
    }
}
