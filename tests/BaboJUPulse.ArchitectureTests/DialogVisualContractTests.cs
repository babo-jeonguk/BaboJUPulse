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
    ];

    private static readonly string[] ErrorDialogNames =
    [
        "CodexAccountDialog",
        "OpenCodeGoAccountDialog",
        "ClaudeCodeAccountDialog",
        "AntigravityAccountDialog",
        "AntigravityManualRefreshDialog",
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
            "StartupWarningIcon",
            "StartupRepairButton",
            "StartupToggle",
            "ResetButton",
            "DirtyIndicator",
            "CancelButton",
            "ApplyButton",
            "LiveRegion",
        ],
        ["ProviderChooserDialog"] = ["ProviderComboBox"],
        ["CodexAccountDialog"] =
        [
            "HeadingText",
            "ExecutablePathTextBox",
            "BrowseExecutableButton",
            "CodexHomeTextBox",
            "BrowseHomeButton",
            "AliasTextBox",
            "ConsentCheckBox",
            "ConsentText",
            "ErrorTextBlock",
            "ConfirmButton",
        ],
        ["OpenCodeGoAccountDialog"] =
        [
            "AliasTextBox",
            "KeyPasswordBox",
            "ConsentCheckBox",
            "ErrorTextBlock",
            "ConfirmButton",
        ],
        ["ClaudeCodeAccountDialog"] =
        [
            "ConfigDirectoryTextBox",
            "BrowseDirectoryButton",
            "AliasTextBox",
            "ConsentCheckBox",
            "ErrorTextBlock",
            "ConfirmButton",
        ],
        ["AntigravityAccountDialog"] =
        [
            "AliasTextBox",
            "ExecutablePathTextBox",
            "ConsentCheckBox",
            "ErrorTextBlock",
            "ConfirmButton",
        ],
        ["AccountAliasDialog"] = ["AliasTextBox"],
        ["AntigravityManualRefreshDialog"] =
        [
            "SessionsClosedCheckBox",
            "ErrorTextBlock",
        ],
    };

    [Fact]
    public void EveryDialogUsesSemanticWindowThemeAndNoSystemColorKeys()
    {
        foreach (var dialogName in DialogNames)
        {
            var xaml = ReadDialogXaml(dialogName);
            Assert.Contains("Style=\"{StaticResource PulseWindow}\"", xaml, StringComparison.Ordinal);
            Assert.Contains("BasedOn=\"{StaticResource PulseToolTip}\"", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("SystemColors.", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("HighlightTextBrushKey", xaml, StringComparison.Ordinal);
            Assert.DoesNotContain("StaticResource Brush.", xaml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryDialogScrollsWithPulseScrollViewer()
    {
        foreach (var dialogName in DialogNames)
        {
            var document = LoadDialogXaml(dialogName);
            var scrollViewer = document.Descendants()
                .Single(element =>
                    element.Name.LocalName == "ScrollViewer"
                    && (element.Attribute("Style")?.Value.Contains("PulseScrollViewer", StringComparison.Ordinal) ?? false));

            Assert.Equal("Auto", scrollViewer.Attribute("VerticalScrollBarVisibility")?.Value);
            Assert.Equal("Disabled", scrollViewer.Attribute("HorizontalScrollBarVisibility")?.Value);
        }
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
        foreach (var dialogName in DialogNames)
        {
            var source = TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{dialogName}.xaml.cs");
            Assert.Equal(1, CountOccurrences(source, "DialogWorkArea.Attach(this);"));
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
                     "AccountAddFlow",
                     "ProviderEnrollmentFlow",
                     "SettingsDialogRunCoordinator",
                 })
        {
            var source = TrackedFiles.ReadText($"src/BaboJUPulse/Tray/{hostName}.cs");
            Assert.DoesNotContain("DialogWorkArea.ThemeHelper", source, StringComparison.Ordinal);
            var attachPending = false;
            var shows = 0;
            foreach (var line in source.Split('\n'))
            {
                if (line.Contains("attachDialogTheme(dialog);", StringComparison.OrdinalIgnoreCase))
                {
                    attachPending = true;
                }

                if (line.Contains(".ShowDialog()", StringComparison.Ordinal))
                {
                    Assert.True(
                        attachPending,
                        $"{hostName} must attach the dialog theme before calling ShowDialog on the same path.");
                    attachPending = false;
                    shows++;
                }
            }

            Assert.True(shows > 0, $"{hostName} must show at least one dialog.");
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
    public void UnifiedSettingsIsTheOnlyCenterScreenDialogAndHasTheApprovedFixedSize()
    {
        Assert.Equal(8, DialogNames.Length);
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

        var centerScreenCount = DialogNames
            .Select(ReadDialogXaml)
            .Count(xaml => xaml.Contains("WindowStartupLocation=\"CenterScreen\"", StringComparison.Ordinal));
        Assert.Equal(1, centerScreenCount);
        foreach (var dialogName in DialogNames.Where(name => name != "SettingsDialog"))
        {
            Assert.Contains(
                "WindowStartupLocation=\"CenterOwner\"",
                ReadDialogXaml(dialogName),
                StringComparison.Ordinal);
        }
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
        Assert.Contains(
            elements,
            element => element.Name.LocalName == "Button"
                && element.Attribute("Content")?.Value == "Repair"
                && element.Attribute("AutomationProperties.Name")?.Value == "Repair startup registration");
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
        Assert.Contains("ToolTip=", xaml, StringComparison.Ordinal);
        Assert.Contains("Source=\"/BaboJUPulse;component/Tray/SettingsStyles.xaml\"", xaml, StringComparison.Ordinal);

        var styles = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsStyles.xaml");
        Assert.DoesNotContain("StaticResource Brush.", styles, StringComparison.Ordinal);
        Assert.DoesNotContain("SystemColors.", styles, StringComparison.Ordinal);
        Assert.Contains("SettingsSwitchStyle", styles, StringComparison.Ordinal);
        Assert.Contains("SettingsSliderStyle", styles, StringComparison.Ordinal);
        Assert.Contains("SettingsThresholdTextBox", styles, StringComparison.Ordinal);
    }

    [Fact]
    public void TraySecondarySettingsHostIsTheSingleSubscriberForAllThreePopupEntries()
    {
        var hostPath = "src/BaboJUPulse/Tray/TraySecondarySettingsHost.cs";
        var source = TrackedFiles.ReadText(hostPath);
        var popup = TrackedFiles.ReadText("src/BaboJUPulse/Tray/TrayPopup.xaml.cs");
        foreach (var eventName in new[]
                 {
                     "SettingsRequested",
                     "NotificationSettingsRequested",
                     "StartupRequested",
                 })
        {
            Assert.Equal(1, CountExactEventAssignment(source, eventName, "+="));
            Assert.Equal(1, CountExactEventAssignment(source, eventName, "-="));
            Assert.Equal(1, CountExactInvocation(popup, eventName));
            foreach (var file in TrackedFiles.All().Where(path =>
                         path.EndsWith(".cs", StringComparison.Ordinal) &&
                         path.StartsWith("src/BaboJUPulse/", StringComparison.Ordinal)))
            {
                if (string.Equals(file, hostPath, StringComparison.Ordinal))
                {
                    continue;
                }

                var text = TrackedFiles.ReadText(file);
                Assert.Equal(0, CountExactEventAssignment(text, eventName, "+="));
                Assert.Equal(0, CountExactEventAssignment(text, eventName, "-="));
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

    private static int CountExactEventAssignment(
        string source,
        string eventName,
        string operation)
    {
        var count = 0;
        var search = 0;
        while (search < source.Length)
        {
            var index = source.IndexOf(eventName, search, StringComparison.Ordinal);
            if (index < 0)
            {
                break;
            }

            var before = index == 0 ? '\0' : source[index - 1];
            var after = index + eventName.Length < source.Length
                ? source[index + eventName.Length]
                : '\0';
            if (!IsIdentifierCharacter(before) && !IsIdentifierCharacter(after))
            {
                var rest = source[(index + eventName.Length)..].TrimStart();
                if (rest.StartsWith(operation, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            search = index + eventName.Length;
        }

        return count;
    }

    private static int CountExactInvocation(string source, string eventName)
    {
        var token = $"{eventName}?.Invoke(this, EventArgs.Empty)";
        var count = 0;
        var search = 0;
        while (search < source.Length)
        {
            var index = source.IndexOf(token, search, StringComparison.Ordinal);
            if (index < 0)
            {
                break;
            }

            var before = index == 0 ? '\0' : source[index - 1];
            if (!IsIdentifierCharacter(before))
            {
                count++;
            }

            search = index + token.Length;
        }

        return count;
    }

    private static bool IsIdentifierCharacter(char value) =>
        char.IsLetterOrDigit(value) || value == '_';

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
