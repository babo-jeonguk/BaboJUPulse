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
        "PulseTextBox",
        "PulsePasswordBox",
        "PulseCheckBox",
        "PulseComboBox",
        "PulseListBox",
        "PulseListBoxItem",
        "PulseScrollViewer",
        "PulseScrollBar",
        "PulseMetricMeter",
        "PulseQuotaMeter",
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
    ];

    [Fact]
    public void ThemeDictionariesCoverEverySemanticKey()
    {
        foreach (var theme in new[] { "LightTheme.xaml", "DarkTheme.xaml", "HighContrastTheme.xaml" })
        {
            var dictionary = LoadXml($"src/BaboJUPulse/Themes/{theme}");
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

        var colors = LoadXml("src/BaboJUPulse/Themes/ThemeColors.xaml");
        var merged = colors.Root?.Elements().Single().Elements().ToList() ?? [];
        var palette = Assert.Single(merged);
        Assert.Equal("LightTheme.xaml", palette.Attribute("Source")?.Value);
    }

    [Fact]
    public void TokenAndIconDictionariesExposeRequiredResources()
    {
        var tokens = LoadXml("src/BaboJUPulse/Themes/Tokens.xaml");
        var tokenValues = KeyedElements(tokens).ToDictionary(
            element => element.Attribute(XName.Get("Key", XamlNamespace))?.Value ?? string.Empty,
            element => element.Value.Trim());

        Assert.Equal("Segoe UI Variable, Segoe UI", tokenValues["Font.UI"]);
        Assert.Equal("4", tokenValues["Space.1"]);
        Assert.Equal("24", tokenValues["Space.6"]);
        Assert.Equal("8", tokenValues["Radius.Flyout"]);
        Assert.Equal("2", tokenValues["Radius.Meter"]);

        var icons = LoadXml("src/BaboJUPulse/Themes/Icons.xaml");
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
        var controls = LoadXml("src/BaboJUPulse/Themes/Controls.xaml");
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

        var text = TrackedFiles.ReadText("src/BaboJUPulse/Themes/Controls.xaml");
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
    public void AppAndTrayWireThemeLifetimeAndDwmChrome()
    {
        var appXaml = TrackedFiles.ReadText("src/BaboJUPulse/App.xaml");
        Assert.Contains("Themes/ThemeColors.xaml", appXaml, StringComparison.Ordinal);
        Assert.Contains("Themes/Tokens.xaml", appXaml, StringComparison.Ordinal);
        Assert.Contains("Themes/Icons.xaml", appXaml, StringComparison.Ordinal);
        Assert.Contains("Themes/Controls.xaml", appXaml, StringComparison.Ordinal);

        var native = Compact(TrackedFiles.ReadText("src/BaboJUPulse/Infrastructure/NativeMethods.cs"));
        Assert.Contains("internalconstintWindowMessageSettingChange=0x001A;", native, StringComparison.Ordinal);
        Assert.Contains("internalconstintWindowMessageThemeChanged=0x031A;", native, StringComparison.Ordinal);
        Assert.Contains("DwmSetWindowAttribute(ninthwnd,uintattribute,inuintvalue,uintsize)", native, StringComparison.Ordinal);
        Assert.Contains("internalconstuintDwmAttributeUseImmersiveDarkMode=20;", native, StringComparison.Ordinal);
        Assert.Contains("internalconstuintDwmAttributeBorderColor=34;", native, StringComparison.Ordinal);

        var monitor = TrackedFiles.ReadText("src/BaboJUPulse/Infrastructure/SystemThemeMonitor.cs");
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
        Assert.Contains("DialogWorkArea.ThemeHelper", helper, StringComparison.Ordinal);
    }

    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static IEnumerable<XElement> KeyedElements(XDocument document) =>
        document.Root?.Elements()
            .Where(element => element.Attribute(XName.Get("Key", XamlNamespace)) is not null)
        ?? [];

    private static XDocument LoadXml(string relativePath) =>
        XDocument.Load(Path.Combine(RepositoryPaths.Root, relativePath));

    private static string Compact(string text) =>
        string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
}
