using System.Xml.Linq;

namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class SettingsSliderPointerContractTests
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void ThresholdSlidersDisableNativeMoveToPointAndAttachOnePointerBehaviorEach()
    {
        var document = XDocument.Parse(TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialog.xaml"));
        foreach (var sliderName in new[]
                 {
                     "ResourceHighSlider",
                     "ResourceClearSlider",
                     "QuotaLowSlider",
                     "QuotaClearSlider",
                 })
        {
            var slider = document.Descendants().Single(element =>
                element.Name.LocalName == "Slider" && Named(element) == sliderName);
            Assert.Equal("False", slider.Attribute("IsMoveToPointEnabled")?.Value);
            Assert.Equal("{StaticResource SettingsSliderStyle}", slider.Attribute("Style")?.Value);
            Assert.Equal("{Binding Minimum, Mode=OneWay}", slider.Attribute("Minimum")?.Value);
            Assert.Equal("{Binding Maximum, Mode=OneWay}", slider.Attribute("Maximum")?.Value);
            Assert.Equal("{Binding SliderValue, Mode=OneWay}", slider.Attribute("Value")?.Value);
            Assert.Equal("1", slider.Attribute("TickFrequency")?.Value);
            Assert.Equal("True", slider.Attribute("IsSnapToTickEnabled")?.Value);
        }

        var controller = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogInteraction.cs");
        Assert.Equal(4, CountOccurrences(controller, "Attach(_"));
        Assert.Equal(
            1,
            CountOccurrences(
                controller,
                "_sliderDrags.Add(new SettingsSliderPointerDragBehavior(_dialog, slider));"));
        Assert.Contains("internal bool CancelActivePointerGesture()", controller, StringComparison.Ordinal);
        Assert.Contains("internal void Detach()", controller, StringComparison.Ordinal);
        Assert.Contains("drag.CancelActivePointerDrag();", controller, StringComparison.Ordinal);
        Assert.Contains("drag.Dispose();", controller, StringComparison.Ordinal);
    }

    [Fact]
    public void ThresholdSliderPointerBehaviorUsesTrackPressFallbackAndSingleFocus()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsSliderPointerDragBehavior.cs");
        var down = MethodBody(source, "OnPreviewMouseLeftButtonDown");
        var start = MethodBody(source, "TryGetArrangeGeometry");

        Assert.Contains("e.ChangedButton != MouseButton.Left", down, StringComparison.Ordinal);
        Assert.Contains("e.LeftButton != MouseButtonState.Pressed", down, StringComparison.Ordinal);
        Assert.Contains("!_dialog.RootGrid.IsEnabled", down, StringComparison.Ordinal);
        Assert.Contains("!_slider.IsEnabled", down, StringComparison.Ordinal);
        Assert.Contains("Mouse.Captured is not null", down, StringComparison.Ordinal);
        Assert.Contains("IsThumbSource(e.OriginalSource, thumb)", down, StringComparison.Ordinal);
        Assert.Contains("PART_Track", start, StringComparison.Ordinal);
        Assert.Contains("track.ActualWidth > 0d", start, StringComparison.Ordinal);
        Assert.Contains("thumb.ActualWidth > 0d", start, StringComparison.Ordinal);
        Assert.Contains("track.ActualWidth > thumb.ActualWidth", start, StringComparison.Ordinal);
        AssertOrdered(down, "IsThumbSource(e.OriginalSource, thumb)", "_slider.CaptureMouse()");
        AssertOrdered(down, "_slider.CaptureMouse()", "_activeDrag = true;");
        AssertOrdered(down, "_activeDrag = true;", "_slider.Focus();");
        AssertOrdered(down, "_slider.Focus();", "CanContinueDrag(out track, out thumb)");
        AssertOrdered(
            down,
            "CanContinueDrag(out track, out thumb)",
            "TryMapPointer(track, thumb, e.GetPosition(track).X, out var value)");
        AssertOrdered(down, "TryMapPointer(track, thumb, e.GetPosition(track).X, out var value)", "ApplyValue(value);");
        Assert.Contains("if (!_slider.IsKeyboardFocused)", down, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(source, "_slider.Focus()"));
        Assert.Equal(1, CountOccurrences(source, "_slider.CaptureMouse()"));
        Assert.DoesNotContain("IsMoveToPointEnabled", source, StringComparison.Ordinal);
        Assert.DoesNotContain("PreviewStylus", source, StringComparison.Ordinal);
        Assert.DoesNotContain("PreviewTouch", source, StringComparison.Ordinal);
        Assert.DoesNotContain("UpdateLayout", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Measure(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Dispatcher", source, StringComparison.Ordinal);
    }

    [Fact]
    public void ThresholdSliderPointerBehaviorSamplesMoveUpAndCancelsWithoutFinalSample()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsSliderPointerDragBehavior.cs");
        var move = MethodBody(source, "OnPreviewMouseMove");
        var up = MethodBody(source, "OnPreviewMouseLeftButtonUp");
        var cancel = MethodBody(source, "CancelActivePointerDrag");
        var apply = MethodBody(source, "ApplyValue");

        Assert.Contains("if (!_activeDrag)", move, StringComparison.Ordinal);
        Assert.Contains("e.LeftButton != MouseButtonState.Pressed", move, StringComparison.Ordinal);
        Assert.Contains("CanContinueDrag(out var track, out var thumb)", move, StringComparison.Ordinal);
        Assert.Contains("TryMapPointer(track, thumb, e.GetPosition(track).X, out var value)", move, StringComparison.Ordinal);
        Assert.Contains("ApplyValue(value);", move, StringComparison.Ordinal);
        Assert.Contains("e.Handled = true;", move, StringComparison.Ordinal);
        Assert.Contains("TryMapPointer(track, thumb, e.GetPosition(track).X, out var value)", up, StringComparison.Ordinal);
        Assert.Contains("ApplyValue(value);", up, StringComparison.Ordinal);
        Assert.Contains("CancelActivePointerDrag();", up, StringComparison.Ordinal);
        AssertOrdered(up, "ApplyValue(value);", "CancelActivePointerDrag();");

        AssertOrdered(cancel, "_activeDrag = false;", "_slider.IsMouseCaptured");
        AssertOrdered(cancel, "_slider.IsMouseCaptured", "_slider.ReleaseMouseCapture();");
        Assert.DoesNotContain("ApplyValue", cancel, StringComparison.Ordinal);
        Assert.DoesNotContain("TryMapPointer", cancel, StringComparison.Ordinal);
        Assert.Contains("if (!_activeDrag)", cancel, StringComparison.Ordinal);
        Assert.Contains("return false;", cancel, StringComparison.Ordinal);
        Assert.Contains("return true;", cancel, StringComparison.Ordinal);

        foreach (var lifecycleMethod in new[]
                 {
                     "OnLostMouseCapture",
                     "OnSliderUnloaded",
                     "OnDialogDeactivated",
                 })
        {
            var body = SettingsContractSyntax.MethodText(source, lifecycleMethod);
            Assert.Contains("CancelActivePointerDrag()", body, StringComparison.Ordinal);
            Assert.DoesNotContain("ApplyValue", body, StringComparison.Ordinal);
            Assert.DoesNotContain("TryMapPointer", body, StringComparison.Ordinal);
        }

        var disabled = MethodBody(source, "OnIsEnabledChanged");
        Assert.Contains("e.NewValue is false", disabled, StringComparison.Ordinal);
        Assert.Contains("CancelActivePointerDrag()", disabled, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyValue", disabled, StringComparison.Ordinal);

        Assert.Contains("Math.Abs(_slider.Value - value) > double.Epsilon", apply, StringComparison.Ordinal);
        Assert.Contains("_slider.SetCurrentValue(RangeBase.ValueProperty, value);", apply, StringComparison.Ordinal);
        Assert.DoesNotContain("_slider.Value =", source, StringComparison.Ordinal);
    }

    [Fact]
    public void ThresholdSliderPointerBehaviorUsesPureFixedTrackMappingAndDisposesHandlers()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsSliderPointerDragBehavior.cs");
        var map = SettingsContractSyntax.MethodText(source, "TryMapPointer");
        var dispose = MethodBody(source, "Dispose");

        Assert.Contains("SettingsSliderPointerMap.TryMapToValue", map, StringComparison.Ordinal);
        foreach (var token in new[]
                 {
                     "track.ActualWidth",
                     "thumb.ActualWidth",
                     "track.IsDirectionReversed",
                     "track.Minimum",
                     "track.Maximum",
                     "_slider.Minimum",
                     "_slider.Maximum",
                     "_slider.TickFrequency",
                     "_slider.IsSnapToTickEnabled",
                 })
        {
            Assert.Contains(token, map, StringComparison.Ordinal);
        }

        Assert.Contains("if (_disposed)", dispose, StringComparison.Ordinal);
        Assert.Contains("CancelActivePointerDrag();", dispose, StringComparison.Ordinal);
        foreach (var eventName in new[]
                 {
                     "PreviewMouseLeftButtonDown",
                     "PreviewMouseMove",
                     "PreviewMouseLeftButtonUp",
                     "LostMouseCapture",
                     "IsEnabledChanged",
                     "Unloaded",
                 })
        {
            Assert.Contains($"slider.{eventName} +=", source, StringComparison.Ordinal);
            Assert.Contains($"slider.{eventName} -=", source, StringComparison.Ordinal);
        }

        Assert.Contains("dialog.Deactivated +=", source, StringComparison.Ordinal);
        Assert.Contains("dialog.Deactivated -=", source, StringComparison.Ordinal);
    }

    [Fact]
    public void SliderPointerCancellationPrecedesResetBusyCloseAndEscape()
    {
        var controllers = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogControllers.cs");
        var reset = MethodBody(controllers, "OnResetClick");
        AssertOrdered(reset, "_account.ResetDrag();", "_thresholds.CancelActivePointerGesture();");
        AssertOrdered(reset, "_thresholds.CancelActivePointerGesture();", "_thresholds.RunWithoutSync(_draft.ResetToDefaults);");

        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        Assert.Contains("_thresholds.CancelActivePointerGesture();", MethodBody(view, "TryBeginBusy"), StringComparison.Ordinal);
        Assert.Contains("_thresholds.CancelActivePointerGesture();", MethodBody(view, "CloseForShutdown"), StringComparison.Ordinal);
        Assert.Contains("_thresholds.CancelActivePointerGesture();", MethodBody(view, "OnClosing"), StringComparison.Ordinal);
        Assert.Contains("_thresholds.Detach();", MethodBody(view, "OnClosed"), StringComparison.Ordinal);

        var input = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogWindowInput.cs");
        var keyHandler = MethodBody(input, "OnWindowPreviewKeyDown");
        Assert.Contains("if (e.Handled)", keyHandler, StringComparison.Ordinal);
        AssertOrdered(keyHandler, "e.Key == Key.Escape", "_thresholds.CancelActivePointerGesture()");
        AssertOrdered(keyHandler, "_thresholds.CancelActivePointerGesture()", "_account.CancelActiveGesture()");
        AssertOrdered(keyHandler, "_account.CancelActiveGesture()", "if (e.IsRepeat)");
        AssertOrdered(keyHandler, "if (e.IsRepeat)", "_dialog.Close();");
        Assert.DoesNotContain("if (!_isBusy())", keyHandler, StringComparison.Ordinal);
    }

    [Fact]
    public void EscapeCancelsPendingOrActiveAccountGestureBeforeClosing()
    {
        var drag = TrackedFiles.ReadText("src/BaboJUPulse/Tray/AccountOrderDragBehavior.cs");
        var cancel = MethodBody(drag, "CancelActiveGesture");
        Assert.Contains("var wasActive = _pendingSource is not null || _draggedEntryId is not null;", cancel, StringComparison.Ordinal);
        Assert.Contains("Reset();", cancel, StringComparison.Ordinal);
        Assert.Contains("return wasActive;", cancel, StringComparison.Ordinal);

        var interaction = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogInteraction.cs");
        Assert.Contains(
            "internal bool CancelActiveGesture() => _dragController.CancelActiveGesture();",
            interaction,
            StringComparison.Ordinal);
    }

    private static string? Named(XElement element) =>
        element.Attribute(XName.Get("Name", XamlNamespace))?.Value;

    private static string MethodBody(string source, string methodName) =>
        SettingsContractSyntax.MethodBody(source, methodName);

    private static void AssertOrdered(string scope, string first, string second)
    {
        var firstIndex = scope.IndexOf(first, StringComparison.Ordinal);
        var secondIndex = scope.IndexOf(second, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0, $"Expected to find first operand: {first}");
        Assert.True(secondIndex >= 0, $"Expected to find second operand: {second}");
        Assert.True(
            firstIndex < secondIndex,
            $"Expected '{first}' before '{second}', but found {firstIndex} and {secondIndex}.");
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
