using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class SettingsSurfaceContractTests
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void ThresholdPairsPinTheirDataContextsAndCorrectionsPreserveBindings()
    {
        var document = LoadSettingsDialog();
        AssertThresholdPair(
            document,
            "ResourceHighTextBox",
            "ResourceHighSlider",
            "{Binding Notifications.ResourceHigh}");
        AssertThresholdPair(
            document,
            "ResourceClearTextBox",
            "ResourceClearSlider",
            "{Binding Notifications.ResourceClear}");
        AssertThresholdPair(
            document,
            "QuotaLowTextBox",
            "QuotaLowSlider",
            "{Binding Notifications.QuotaLow}");
        AssertThresholdPair(
            document,
            "QuotaClearTextBox",
            "QuotaClearSlider",
            "{Binding Notifications.QuotaClear}");

        var interaction = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogInteraction.cs");
        Assert.Contains(
            "box.SetCurrentValue(TextBox.TextProperty, threshold.RawText);",
            interaction,
            StringComparison.Ordinal);
        Assert.Contains(
            "slider.SetCurrentValue(",
            interaction,
            StringComparison.Ordinal);
        Assert.Contains(
            "RangeBase.ValueProperty",
            interaction,
            StringComparison.Ordinal);
        Assert.DoesNotContain("box.Text =", interaction, StringComparison.Ordinal);
        Assert.DoesNotContain("slider.Value =", interaction, StringComparison.Ordinal);
        Assert.Equal(2, CountOccurrences(interaction, "SetCurrentValue(TextBox.TextProperty"));
    }

    [Fact]
    public void AccountOrderArrowsAndKeyboardShortcutsRespectBoundariesAndFocusFallback()
    {
        var interaction = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogInteraction.cs");
        Assert.Contains(
            "if (string.Equals(button.Name, \"MoveUpButton\", StringComparison.Ordinal))",
            interaction,
            StringComparison.Ordinal);
        Assert.Contains("_ = MoveFromButton(button, \"up\");", interaction, StringComparison.Ordinal);
        Assert.Contains("_ = MoveFromButton(button, \"down\");", interaction, StringComparison.Ordinal);
        Assert.Contains(
            "var slot = action == \"up\" ? index - 1 : index + 2;",
            interaction,
            StringComparison.Ordinal);
        Assert.Contains(
            "UpdateRowButton(row, \"MoveUpButton\", \"up\", entry, index, count, index > 0);",
            interaction,
            StringComparison.Ordinal);
        Assert.Contains(
            "UpdateRowButton(row, \"MoveDownButton\", \"down\", entry, index, count, index < count - 1);",
            interaction,
            StringComparison.Ordinal);
        Assert.Contains("already first.", interaction, StringComparison.Ordinal);
        Assert.Contains("already last.", interaction, StringComparison.Ordinal);
        Assert.Contains(
            "var slot = offset < 0 ? index - 1 : index + 2;",
            interaction,
            StringComparison.Ordinal);
        Assert.Contains("FocusAccountRow(entry.AccountId);", interaction, StringComparison.Ordinal);
        Assert.True(
            interaction.IndexOf("var up = SettingsVisualTree.FindDescendant<Button>(row, \"MoveUpButton\");", StringComparison.Ordinal) <
            interaction.IndexOf("var down = SettingsVisualTree.FindDescendant<Button>(row, \"MoveDownButton\");", StringComparison.Ordinal));
        Assert.True(
            interaction.IndexOf("var down = SettingsVisualTree.FindDescendant<Button>(row, \"MoveDownButton\");", StringComparison.Ordinal) <
            interaction.IndexOf("return row.Focus();", StringComparison.Ordinal));
        Assert.DoesNotContain("MoveUpButton\") ??", interaction, StringComparison.Ordinal);

        var input = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogWindowInput.cs");
        Assert.Contains("Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)", input, StringComparison.Ordinal);
        Assert.Contains("key is Key.Up or Key.Down", input, StringComparison.Ordinal);
        Assert.Contains(
            "_account.HandleKeyboardMove(entry, key == Key.Up ? -1 : 1);",
            input,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AccountOrderDragClearsPendingGestureOnReleaseNewPressAndBeforeNativeDrag()
    {
        var drag = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountOrderDragBehavior.cs");
        Assert.Contains(
            "dialog.PreviewMouseLeftButtonUp += OnPreviewMouseLeftButtonUp;",
            drag,
            StringComparison.Ordinal);
        Assert.Contains(
            "dialog.LostMouseCapture += OnLostMouseCapture;",
            drag,
            StringComparison.Ordinal);
        Assert.Contains("_ = source.CaptureMouse();", drag, StringComparison.Ordinal);
        Assert.Contains("source.ReleaseMouseCapture();", drag, StringComparison.Ordinal);
        Assert.Contains(
            "if (source is not null && source.IsMouseCaptured)",
            drag,
            StringComparison.Ordinal);
        Assert.Contains("if (_pendingSource is null)", drag, StringComparison.Ordinal);

        var mouseDown = MethodBody(drag, "OnPreviewMouseLeftButtonDown");
        Assert.True(
            mouseDown.IndexOf("ClearPendingAttempt();", StringComparison.Ordinal) <
            mouseDown.IndexOf("FindAncestor<Border>(source)", StringComparison.Ordinal));
        var move = MethodBody(drag, "OnPreviewMouseMove");
        Assert.Contains("ClearPendingAttempt();", move, StringComparison.Ordinal);
        var up = MethodBody(drag, "OnPreviewMouseLeftButtonUp");
        Assert.Contains("ClearPendingAttempt();", up, StringComparison.Ordinal);
        var lost = MethodBody(drag, "OnLostMouseCapture");
        Assert.Contains("ClearPendingAttempt();", lost, StringComparison.Ordinal);
        var continueDrag = MethodBody(drag, "ContinueDragAttempt");
        Assert.True(
            continueDrag.IndexOf("ClearPendingAttempt();", StringComparison.Ordinal) <
            continueDrag.IndexOf("DragDrop.DoDragDrop(source", StringComparison.Ordinal));
        Assert.Contains("ClearDragState();", continueDrag, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsTogglesUseCheckedUncheckedGuardAndNonReplacingSync()
    {
        var document = LoadSettingsDialog();
        AssertToggleBinding(document, "NotificationsMasterToggle", "{Binding Notifications.IsEnabled, Mode=OneWay}");
        AssertToggleBinding(document, "ResourceAlertsToggle", "{Binding Notifications.ResourceAlertsEnabled, Mode=OneWay}");
        AssertToggleBinding(document, "QuotaAlertsToggle", "{Binding Notifications.QuotaAlertsEnabled, Mode=OneWay}");
        AssertToggleBinding(document, "StartupToggle", "{Binding Startup.IsToggleOn, Mode=OneWay}");

        var controllers = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogControllers.cs");
        foreach (var toggle in new[]
                 {
                     "NotificationsMasterToggle",
                     "ResourceAlertsToggle",
                     "QuotaAlertsToggle",
                     "StartupToggle",
                 })
        {
            Assert.Contains($"dialog.{toggle}.Checked +=", controllers, StringComparison.Ordinal);
            Assert.Contains($"dialog.{toggle}.Unchecked +=", controllers, StringComparison.Ordinal);
            Assert.DoesNotContain($"dialog.{toggle}.Click +=", controllers, StringComparison.Ordinal);
        }

        Assert.Contains("_draft.PropertyChanged += OnDraftPropertyChanged;", controllers, StringComparison.Ordinal);
        Assert.Contains("if (_syncing || sender is not ToggleButton toggle)", controllers, StringComparison.Ordinal);
        Assert.Contains("SyncAll();", controllers, StringComparison.Ordinal);
        Assert.Contains("toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, value);", controllers, StringComparison.Ordinal);
        Assert.DoesNotContain("toggle.IsChecked = value;", controllers, StringComparison.Ordinal);
        Assert.Contains("_draft.Startup.RequestRepair()", controllers, StringComparison.Ordinal);
        Assert.Contains(
            "dialog.StartupRepairButton.Click += OnStartupRepairClick;",
            controllers,
            StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsCoordinatorRestoresAccountOrderPreviewOnFailureAndClose()
    {
        var coordinator = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogRunCoordinator.cs");
        Assert.Contains("if (!result.AccountApplied)", coordinator, StringComparison.Ordinal);
        Assert.Contains("_viewModel.AccountList.ClearAccountOrderPreview();", coordinator, StringComparison.Ordinal);
        Assert.Contains("_viewModel.AccountList.PreviewAccountOrder(accountOrder);", coordinator, StringComparison.Ordinal);
        Assert.Contains("RestoreAccountOrderPreview", coordinator, StringComparison.Ordinal);
    }

    [Fact]
    public void StartupDraftAndConfirmationAreMappedBeforeAnySectionWrites()
    {
        var controllers = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogControllers.cs");
        Assert.Contains(
            "_ = _draft.Startup.SetEnabled(toggle.IsChecked == true);",
            controllers,
            StringComparison.Ordinal);
        Assert.Contains("_draft.Startup.RequestRepair()", controllers, StringComparison.Ordinal);

        var coordinator = TrackedFiles.ReadText("src/BaboJUPulse.Core/Presentation/SettingsApplyCoordinator.cs");
        var preflight = coordinator.IndexOf("var preflight = ConfirmStartupIfReady(", StringComparison.Ordinal);
        var accountWrite = coordinator.IndexOf("var earlyResult = await ApplyAccountAsync(", StringComparison.Ordinal);
        var startupWrite = coordinator.IndexOf("var earlyResult = await _startupApply.ApplyAsync(", StringComparison.Ordinal);
        Assert.True(preflight >= 0);
        Assert.True(accountWrite > preflight);
        Assert.True(startupWrite > accountWrite);
        Assert.Contains("_startupApply.Confirm(startupPlan)", coordinator, StringComparison.Ordinal);

        var prompt = TrackedFiles.ReadText("src/BaboJUPulse/Tray/StartupConfirmationPrompt.cs");
        Assert.Contains("MessageBoxButton.YesNo", prompt, StringComparison.Ordinal);
        Assert.Contains("MessageBoxResult.No", prompt, StringComparison.Ordinal);
        Assert.Contains("StartupConfirmationMessages.For(request)", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void CanceledInitialLoadsAreEvictedAndShutdownTracksCancellationSeparately()
    {
        var initialLoad = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsInitialLoadCoordinator.cs");
        Assert.Contains(
            "_loadTask is null || _loadTask.IsCanceled || _loadTask.IsFaulted",
            initialLoad,
            StringComparison.Ordinal);
        Assert.Contains("EvictFailedLoad(load);", initialLoad, StringComparison.Ordinal);

        var displaySession = TrackedFiles.ReadText(
            "src/BaboJUPulse.Core/Preferences/DisplayPreferencesSessionController.cs");
        Assert.Contains(
            "_loadTask is null || _loadTask.IsCanceled || _loadTask.IsFaulted",
            displaySession,
            StringComparison.Ordinal);
        Assert.Contains("ClearFailedLoad(load);", displaySession, StringComparison.Ordinal);

        var notificationSession = TrackedFiles.ReadText(
            "src/BaboJUPulse.Core/Notifications/NotificationPreferencesSession.cs");
        Assert.Contains(
            "_loadTask is null || _loadTask.IsCanceled || _loadTask.IsFaulted",
            notificationSession,
            StringComparison.Ordinal);
        Assert.Contains("ClearFailedLoad(load);", notificationSession, StringComparison.Ordinal);

        var gate = TrackedFiles.ReadText("src/BaboJUPulse/Tray/CoordinatorWorkGate.cs");
        Assert.Contains(
            "var deadline = grace > TimeSpan.Zero ? Task.Delay(grace) : Task.CompletedTask;",
            gate,
            StringComparison.Ordinal);
        Assert.Contains("requestClose();", gate, StringComparison.Ordinal);
        Assert.Contains("StartCancellation();", gate, StringComparison.Ordinal);
        Assert.Contains("_lifetime.CancelAsync()", gate, StringComparison.Ordinal);
        Assert.DoesNotContain("await _lifetime.CancelAsync()", gate, StringComparison.Ordinal);
        Assert.Contains("OnCancellationCompleted", gate, StringComparison.Ordinal);
        var stop = MethodBody(gate, "StopAsync");
        Assert.True(
            stop.IndexOf("requestClose();", StringComparison.Ordinal) <
            stop.IndexOf("StartCancellation();", StringComparison.Ordinal));
        Assert.Contains(".WhenAny(drained, deadline)", stop, StringComparison.Ordinal);
    }

    [Fact]
    public void NotificationDimmingUsesSingleOpacityOwnersAndDimsCategoryChrome()
    {
        var styles = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsStyles.xaml");
        Assert.DoesNotContain("Property=\"Opacity\"", styles, StringComparison.Ordinal);

        var document = LoadSettingsDialog();
        Assert.True(HasTriggerWithSetter(
            document,
            "{Binding Notifications.IsEnabled}",
            "False",
            "Opacity",
            "0.44"));
        Assert.True(HasTriggerWithSetter(
            document,
            "{Binding Notifications.ResourceBodyDimmed}",
            "True",
            "Opacity",
            "0.44"));
        Assert.True(HasTriggerWithSetter(
            document,
            "{Binding Notifications.QuotaBodyDimmed}",
            "True",
            "Opacity",
            "0.44"));
        Assert.True(HasTriggerWithSetter(
            document,
            "{Binding Notifications.ResourceBodyDimmed}",
            "True",
            "Stroke",
            "{DynamicResource Brush.Text.Tertiary}"));
        Assert.True(HasTriggerWithSetter(
            document,
            "{Binding Notifications.QuotaBodyDimmed}",
            "True",
            "Stroke",
            "{DynamicResource Brush.Text.Tertiary}"));
    }

    private static bool HasTriggerWithSetter(
        XDocument document,
        string binding,
        string value,
        string property,
        string setterValue)
    {
        foreach (var trigger in document.Descendants()
                     .Where(element => element.Name.LocalName == "DataTrigger"))
        {
            if (!string.Equals(trigger.Attribute("Binding")?.Value, binding, StringComparison.Ordinal) ||
                !string.Equals(trigger.Attribute("Value")?.Value, value, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var setter in trigger.Descendants()
                         .Where(element => element.Name.LocalName == "Setter"))
            {
                if (string.Equals(setter.Attribute("Property")?.Value, property, StringComparison.Ordinal) &&
                    string.Equals(setter.Attribute("Value")?.Value, setterValue, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static void AssertThresholdPair(
        XDocument document,
        string textBoxName,
        string sliderName,
        string expectedDataContext)
    {
        var textBox = document.Descendants().Single(element => Named(element) == textBoxName);
        var slider = document.Descendants().Single(element => Named(element) == sliderName);
        Assert.Equal(expectedDataContext, NearestThresholdDataContext(textBox));
        Assert.Equal(expectedDataContext, NearestThresholdDataContext(slider));
        Assert.Contains("RawText", textBox.Attribute("Text")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("Mode=OneWay", textBox.Attribute("Text")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("SliderValue", slider.Attribute("Value")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("Mode=OneWay", slider.Attribute("Value")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("Minimum", slider.Attribute("Minimum")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("Maximum", slider.Attribute("Maximum")?.Value ?? string.Empty, StringComparison.Ordinal);
    }

    private static string? NearestThresholdDataContext(XElement element) =>
        element.Ancestors()
            .Select(ancestor => ancestor.Attribute("DataContext")?.Value)
            .FirstOrDefault(value =>
                !string.IsNullOrEmpty(value) &&
                value.StartsWith("{Binding Notifications.", StringComparison.Ordinal));

    private static void AssertToggleBinding(
        XDocument document,
        string toggleName,
        string expectedBinding)
    {
        var toggle = document.Descendants().Single(element => Named(element) == toggleName);
        Assert.Equal(expectedBinding, toggle.Attribute("IsChecked")?.Value);
    }

    private static XDocument LoadSettingsDialog() =>
        XDocument.Parse(TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialog.xaml"));

    private static string? Named(XElement element) =>
        element.Attribute(XName.Get("Name", XamlNamespace))?.Value;

    private static string MethodBody(string source, string methodName)
    {
        var start = source.IndexOf($"{methodName}(", StringComparison.Ordinal);
        while (start >= 0)
        {
            var lineStart = source.LastIndexOf('\n', start) + 1;
            var prefix = source[lineStart..start];
            if (prefix.Contains("void ", StringComparison.Ordinal) ||
                prefix.Contains("Task", StringComparison.Ordinal))
            {
                break;
            }

            start = source.IndexOf($"{methodName}(", start + 1, StringComparison.Ordinal);
        }

        Assert.True(start >= 0, $"Method {methodName} was not found.");
        var brace = source.IndexOf('{', start);
        Assert.True(brace >= 0, $"Method {methodName} has no body.");
        var depth = 0;
        for (var index = brace; index < source.Length; index++)
        {
            if (source[index] == '{')
            {
                depth++;
            }
            else if (source[index] == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return source[brace..(index + 1)];
                }
            }
        }

        throw new InvalidOperationException($"Method {methodName} body was not closed.");
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
