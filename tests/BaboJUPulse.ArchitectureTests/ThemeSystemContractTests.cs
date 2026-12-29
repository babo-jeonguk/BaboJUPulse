using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

/// <summary>
/// Source-contract checks for the WPF design system. The Windows application assembly
/// cannot run in the portable test process, so these protect the dictionary keys,
/// template parts, and interop boundaries that later UI slices depend on.
/// </summary>
[Trait("Category", "RepositoryPolicy")]
public sealed class ThemeSystemContractTests
{
    private static readonly string[] BrushKeys =
    [
        "Brush.Surface.Base",
        "Brush.Surface.Layer",
        "Brush.Surface.Card",
        "Brush.Surface.CardHover",
        "Brush.Surface.CardSelected",
        "Brush.Surface.SubtleFill",
        "Brush.Border.Hairline",
        "Brush.Border.Control",
        "Brush.Border.Focus",
        "Brush.Border.FocusOnSelected",
        "Brush.Text.Primary",
        "Brush.Text.Secondary",
        "Brush.Text.Tertiary",
        "Brush.Text.Accent",
        "Brush.Text.OnAccent",
        "Brush.Text.Selected",
        "Brush.Text.Disabled",
        "Brush.Text.OnControl",
        "Brush.Action.Primary",
        "Brush.Action.PrimaryHover",
        "Brush.Action.PrimaryPressed",
        "Brush.Meter.Track",
        "Brush.Status.Normal.Background",
        "Brush.Status.Normal.Foreground",
        "Brush.Status.Normal.Fill",
        "Brush.Status.Healthy.Background",
        "Brush.Status.Healthy.Foreground",
        "Brush.Status.Healthy.Fill",
        "Brush.Status.Caution.Background",
        "Brush.Status.Caution.Foreground",
        "Brush.Status.Caution.Fill",
        "Brush.Status.Critical.Background",
        "Brush.Status.Critical.Foreground",
        "Brush.Status.Critical.Fill",
        "Brush.Status.Stale.Background",
        "Brush.Status.Stale.Foreground",
        "Brush.Status.Stale.Fill",
    ];

    private static readonly string[] ControlStyleKeys =
    [
        "PulseWindow",
        "PulseTitleText",
        "PulseSectionText",
        "PulseLabelText",
        "PulseBodyText",
        "PulseCaptionText",
        "PulseValueText",
        "PulseQuotaValueText",
        "PulseCard",
        "PulseSectionCard",
        "PulseDivider",
        "PulseStatusPill",
        "PulseCallout",
        "PulseErrorCallout",
        "PulseStandardButton",
        "PulsePrimaryButton",
        "PulseDangerButton",
        "PulseIconButton",
        "PulseRowActionButton",
        "PulseRowDangerActionButton",
        "PulseTextBox",
        "PulsePasswordBox",
        "PulseCheckBox",
        "PulseComboBox",
        "PulseListBox",
        "PulseInlineListBox",
        "PulseListBoxItem",
        "PulseScrollViewer",
        "PulseScrollBar",
        "PulseMetricMeter",
        "PulseQuotaMeter",
        "PulseTwinTrackMeter",
        "PulseContextMenu",
        "PulseMenuItem",
        "PulseSeparator",
        "PulseToolTip",
    ];

    private static readonly string[] IconKeys =
    [
        "Icon.Settings",
        "Icon.Startup",
        "Icon.Notifications",
        "Icon.Refresh",
        "Icon.Add",
        "Icon.Close",
        "Icon.More",
        "Icon.Info",
        "Icon.Warning",
        "Icon.Error",
        "Icon.Chevron",
        "Icon.CPU",
        "Icon.RAM",
        "Icon.GPU",
        "Icon.Rename",
        "Icon.Key",
        "Icon.Remove",
        "Icon.Enable",
    ];

    [Fact]
    public void ThemeDictionariesCoverEverySemanticKey()
    {
        foreach (var theme in new[] { "LightTheme.xaml", "DarkTheme.xaml", "HighContrastTheme.xaml" })
        {
            var dictionary = LoadXml($"src/BaboJUPulse/SharedPlatform/Themes/{theme}");
            var keys = KeyedElements(dictionary).ToDictionary(
                element => element.Attribute(XName.Get("Key", XamlNamespace))?.Value ?? string.Empty);

            foreach (var brushKey in BrushKeys)
            {
                Assert.True(keys.ContainsKey(brushKey), $"{theme} is missing {brushKey}.");
            }

            if (theme == "HighContrastTheme.xaml")
            {
                foreach (var brushKey in BrushKeys)
                {
                    var color = keys[brushKey].Attribute("Color")?.Value ?? string.Empty;
                    Assert.Contains("DynamicResource", color, StringComparison.Ordinal);
                    Assert.Contains("SystemColors.", color, StringComparison.Ordinal);
                }
            }
        }

        var colors = LoadXml("src/BaboJUPulse/SharedPlatform/Themes/ThemeColors.xaml");
        var merged = colors.Root?.Elements().Single().Elements().ToList() ?? [];
        var palette = Assert.Single(merged);
        Assert.Equal("LightTheme.xaml", palette.Attribute("Source")?.Value);
    }

    [Fact]
    public void TokenAndIconDictionariesExposeRequiredResources()
    {
        var tokens = LoadXml("src/BaboJUPulse/SharedPlatform/Themes/Tokens.xaml");
        var tokenValues = KeyedElements(tokens).ToDictionary(
            element => element.Attribute(XName.Get("Key", XamlNamespace))?.Value ?? string.Empty,
            element => element.Value.Trim());

        Assert.Equal("Segoe UI Variable, Segoe UI", tokenValues["Font.UI"]);
        Assert.Equal("4", tokenValues["Space.1"]);
        Assert.Equal("24", tokenValues["Space.6"]);
        Assert.Equal("8", tokenValues["Radius.Flyout"]);
        Assert.Equal("2", tokenValues["Radius.Meter"]);

        var icons = LoadXml("src/BaboJUPulse/SharedPlatform/Themes/Icons.xaml");
        var iconKeySet = KeyedElements(icons)
            .Select(element => element.Attribute(XName.Get("Key", XamlNamespace))?.Value ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var iconKey in IconKeys)
        {
            Assert.Contains(iconKey, iconKeySet);
        }

        Assert.Contains("PulseIconPath", iconKeySet);
        Assert.Contains("PulseMoreIconPath", iconKeySet);
    }

    [Fact]
    public void ControlStylesAreKeyedAndPreserveControlParts()
    {
        var controls = LoadXml("src/BaboJUPulse/SharedPlatform/Themes/Controls.xaml");
        var styles = controls.Root?.Descendants()
            .Where(element => element.Name.LocalName == "Style")
            .ToList() ?? [];
        Assert.NotEmpty(styles);
        Assert.All(styles, style => Assert.NotNull(style.Attribute(XName.Get("Key", XamlNamespace))));

        var styleKeys = styles
            .Select(style => style.Attribute(XName.Get("Key", XamlNamespace))?.Value ?? string.Empty)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var key in ControlStyleKeys)
        {
            Assert.Contains(key, styleKeys);
        }

        var text = TrackedFiles.ReadText("src/BaboJUPulse/SharedPlatform/Themes/Controls.xaml");
        foreach (var part in new[]
                 {
                     "PART_ContentHost",
                     "PART_Popup",
                     "PART_Track",
                     "PART_Indicator",
                     "PART_ScrollContentPresenter",
                     "RecognizesAccessKey=\"True\"",
                 })
        {
            Assert.Contains(part, text, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("StaticResource Brush.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Opacity", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ItemTemplatesRenderFocusOutlineAboveChrome()
    {
        var controls = LoadXml("src/BaboJUPulse/SharedPlatform/Themes/Controls.xaml");
        foreach (var styleKey in new[] { "PulseComboBoxItem", "PulseListBoxItem" })
        {
            var style = FindStyle(controls, styleKey);
            var template = style.Descendants().Single(element => element.Name.LocalName == "ControlTemplate");
            var grid = template.Descendants().First(element => element.Name.LocalName == "Grid");
            var children = grid.Elements().ToList();
            var chromeIndex = children.FindIndex(element => Named(element) == "Chrome");
            var focusIndex = children.FindIndex(element => Named(element) == "FocusOutline");

            Assert.True(chromeIndex >= 0, $"{styleKey} must declare Chrome.");
            Assert.True(focusIndex > chromeIndex, $"{styleKey} must render FocusOutline above Chrome.");
            var focusOutline = children[focusIndex];
            Assert.Equal("False", focusOutline.Attribute("IsHitTestVisible")?.Value);
            Assert.Equal("{x:Null}", focusOutline.Attribute("Background")?.Value);
            Assert.Equal("2", focusOutline.Attribute("BorderThickness")?.Value);
            Assert.Equal(
                "{DynamicResource Brush.Border.Focus}",
                focusOutline.Attribute("BorderBrush")?.Value);

            var selectedBorder = template.Descendants()
                .Where(element => element.Name.LocalName == "Setter")
                .Single(element =>
                    element.Attribute("TargetName")?.Value == "FocusOutline"
                    && element.Attribute("Property")?.Value == "BorderBrush");
            Assert.Equal(
                "{DynamicResource Brush.Border.FocusOnSelected}",
                selectedBorder.Attribute("Value")?.Value);
            Assert.Contains(
                selectedBorder.Ancestors(),
                ancestor =>
                    ancestor.Name.LocalName == "Trigger"
                    && ancestor.Attribute("Property")?.Value == "IsSelected"
                    && ancestor.Attribute("Value")?.Value == "True");
        }
    }

    [Fact]
    public void InlineListBoxTemplateHasNoNestedScrollViewer()
    {
        var controls = LoadXml("src/BaboJUPulse/SharedPlatform/Themes/Controls.xaml");
        var inlineStyle = FindStyle(controls, "PulseInlineListBox");
        var inlineTemplate = inlineStyle.Descendants()
            .Single(element => element.Name.LocalName == "ControlTemplate");
        Assert.DoesNotContain(
            inlineTemplate.Descendants(),
            element => element.Name.LocalName == "ScrollViewer");
        Assert.Contains(
            inlineTemplate.Descendants(),
            element => element.Name.LocalName == "ItemsPresenter");

        var scrollingStyle = FindStyle(controls, "PulseListBox");
        Assert.Contains(
            scrollingStyle.Descendants(),
            element => element.Name.LocalName == "ScrollViewer");
    }

    [Fact]
    public void MeterTrackRemainsVisibleWithHairlineBorder()
    {
        var controls = LoadXml("src/BaboJUPulse/SharedPlatform/Themes/Controls.xaml");
        var metricStyle = FindStyle(controls, "PulseMetricMeter");
        var track = metricStyle.Descendants()
            .Single(element => Named(element) == "PART_Track");
        Assert.Equal(
            "{DynamicResource Brush.Border.Hairline}",
            track.Attribute("BorderBrush")?.Value);
        Assert.Equal("1", track.Attribute("BorderThickness")?.Value);

        var quotaStyle = FindStyle(controls, "PulseQuotaMeter");
        Assert.Contains(
            "PulseMetricMeter",
            quotaStyle.Attribute("BasedOn")?.Value ?? string.Empty,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            quotaStyle.Descendants(),
            element => element.Name.LocalName == "ControlTemplate");
    }

    [Fact]
    public void AppAndTrayWireThemeLifetimeAndDwmChrome()
    {
        var appXaml = TrackedFiles.ReadText("src/BaboJUPulse/App.xaml");
        Assert.Contains("\"SharedPlatform/Themes/ThemeColors.xaml\"", appXaml, StringComparison.Ordinal);
        Assert.Contains("\"SharedPlatform/Themes/Tokens.xaml\"", appXaml, StringComparison.Ordinal);
        Assert.Contains("\"SharedPlatform/Themes/Icons.xaml\"", appXaml, StringComparison.Ordinal);
        Assert.Contains("\"SharedPlatform/Themes/Controls.xaml\"", appXaml, StringComparison.Ordinal);

        var native = Compact(TrackedFiles.ReadText("src/BaboJUPulse/SharedPlatform/NativeMethods.cs"));
        Assert.Contains("internalconstintWindowMessageSettingChange=0x001A;", native, StringComparison.Ordinal);
        Assert.Contains("internalconstintWindowMessageThemeChanged=0x031A;", native, StringComparison.Ordinal);
        Assert.Contains("DwmSetWindowAttribute(ninthwnd,uintattribute,inuintvalue,uintsize)", native, StringComparison.Ordinal);
        Assert.Contains("internalconstuintDwmAttributeUseImmersiveDarkMode=20;", native, StringComparison.Ordinal);
        Assert.Contains("internalconstuintDwmAttributeBorderColor=34;", native, StringComparison.Ordinal);

        var monitor = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SystemThemeMonitor.cs");
        Assert.Contains("AppsUseLightTheme", monitor, StringComparison.Ordinal);
        Assert.Contains("StaticPropertyChanged", monitor, StringComparison.Ordinal);
        Assert.Contains("EventHandler<AppVisualTheme>? ThemeChanged", monitor, StringComparison.Ordinal);
        Assert.Contains("HighContrast", monitor, StringComparison.Ordinal);

        var host = Compact(TrackedFiles.ReadText("src/BaboJUPulse/Tray/TrayIconHost.cs"));
        Assert.Contains("Action?onThemeChanged=null", host, StringComparison.Ordinal);
        Assert.Contains(
            "messageisNativeMethods.WindowMessageSettingChangeorNativeMethods.WindowMessageThemeChanged",
            host,
            StringComparison.Ordinal);
        Assert.Contains("PulseContextMenu", host, StringComparison.Ordinal);
        Assert.Contains("PulseMenuItem", host, StringComparison.Ordinal);
        Assert.Contains("PulseSeparator", host, StringComparison.Ordinal);

        var helper = TrackedFiles.ReadText("src/BaboJUPulse/Tray/WindowThemeHelper.cs");
        Assert.Contains("OperatingSystem.IsWindowsVersionAtLeast", helper, StringComparison.Ordinal);
        Assert.Contains("DwmAttributeUseImmersiveDarkMode", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("DialogWorkArea", helper, StringComparison.Ordinal);
        Assert.DoesNotContain("RegisterDialogHost", helper, StringComparison.Ordinal);
        Assert.Contains("window.SourceInitialized += OnWindowSourceInitialized", helper, StringComparison.Ordinal);
        Assert.Contains("window.SourceInitialized -= OnWindowSourceInitialized", helper, StringComparison.Ordinal);

        var workArea = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SharedUi/DialogWorkArea.cs");
        Assert.DoesNotContain("ThemeHelper", workArea, StringComparison.Ordinal);
        Assert.DoesNotContain("static WindowThemeHelper", workArea, StringComparison.Ordinal);
    }

    [Fact]
    public void SystemThemeMonitorReplacesTopLevelPaletteAndReadsInitialThemeSynchronously()
    {
        var monitor = Compact(
            TrackedFiles.ReadText("src/BaboJUPulse/Tray/SystemThemeMonitor.cs"));

        Assert.Contains(
            "varinitialTheme=ReadThemeFromRegistry();ApplyTheme(initialTheme);",
            monitor,
            StringComparison.Ordinal);
        Assert.Contains(
            "dictionaries[paletteIndex]=palette;",
            monitor,
            StringComparison.Ordinal);
        Assert.Contains(
            "dictionaries.Insert(0,palette);",
            monitor,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "dictionary.MergedDictionaries[0]=",
            monitor,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "dictionary.MergedDictionaries.Clear()",
            monitor,
            StringComparison.Ordinal);
    }

    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XElement FindStyle(XDocument document, string key) =>
        document.Root?.Descendants()
            .Single(element =>
                element.Name.LocalName == "Style"
                && element.Attribute(XName.Get("Key", XamlNamespace))?.Value == key)
        ?? throw new InvalidOperationException($"Style {key} was not found.");

    private static string? Named(XElement element) =>
        element.Attribute(XName.Get("Name", XamlNamespace))?.Value;

    private static IEnumerable<XElement> KeyedElements(XDocument document) =>
        document.Root?.Elements()
            .Where(element => element.Attribute(XName.Get("Key", XamlNamespace)) is not null)
        ?? [];

    private static XDocument LoadXml(string relativePath) =>
        XDocument.Load(Path.Combine(RepositoryPaths.Root, relativePath));

    private static string Compact(string text) =>
        string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
}
