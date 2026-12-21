using System.Globalization;
using System.Text.RegularExpressions;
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
    public void StartupRepairStagesVisiblyAnnouncesOnceAndMovesFocusFromDisabledButton()
    {
        var controllers = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogControllers.cs");
        var handler = MethodBody(controllers, "OnStartupRepairClick");
        Assert.Contains(
            "var moveFocus = _dialog.StartupRepairButton.IsKeyboardFocused;",
            handler,
            StringComparison.Ordinal);
        Assert.Contains("if (_draft.Startup.RequestRepair())", handler, StringComparison.Ordinal);
        Assert.Contains("if (moveFocus)", handler, StringComparison.Ordinal);
        Assert.Contains("_ = _dialog.StartupToggle.Focus();", handler, StringComparison.Ordinal);
        Assert.Contains("Repair pending", handler, StringComparison.Ordinal);
        Assert.Contains("Apply to confirm.", handler, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(handler, "_announce("));
    }

    [Fact]
    public void StartupToggleAnnouncesRemovalAndCancellationOnlyForUserChanges()
    {
        var controllers = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogControllers.cs");
        var toggle = MethodBody(controllers, "OnStartupToggleChanged");
        Assert.Contains("if (_syncing || sender is not ToggleButton toggle)", toggle, StringComparison.Ordinal);
        Assert.Contains("var wasRemovalStaged = _draft.Startup.IsRemovalStaged;", toggle, StringComparison.Ordinal);
        Assert.Contains("var changed = _draft.Startup.SetEnabled(toggle.IsChecked == true);", toggle, StringComparison.Ordinal);
        AssertOrdered(toggle, "var changed = _draft.Startup.SetEnabled(toggle.IsChecked == true);", "SyncAll();");
        AssertOrdered(toggle, "SyncAll();", "if (!changed)");
        Assert.Contains("if (announcement is not null)", toggle, StringComparison.Ordinal);
        Assert.Contains("Removal pending. Apply to confirm.", toggle, StringComparison.Ordinal);
        Assert.Contains("Removal canceled.", toggle, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(toggle, "_announce("));

        var draftChanged = SettingsContractSyntax.MethodText(controllers, "OnDraftPropertyChanged");
        Assert.DoesNotContain("_announce", draftChanged, StringComparison.Ordinal);
        Assert.Contains("SyncAll()", draftChanged, StringComparison.Ordinal);

        var resetClick = MethodBody(controllers, "OnResetClick");
        Assert.Equal(1, CountOccurrences(resetClick, "_announce("));
        Assert.Contains("Defaults staged. Apply to save.", resetClick, StringComparison.Ordinal);
    }

    [Fact]
    public void StagedStartupActionSlotsUseFlatClockTemplatesAndLocalMiniButtonStyle()
    {
        var styles = LoadSettingsStyles();
        AssertStagedStartupActionButtonStyle(styles);
        AssertStagedStartupActionTemplate(styles);
        AssertStagedStartupActionSlotStyle(styles);
        Assert.Contains(
            styles.Descendants(),
            element => element.Name.LocalName == "Geometry"
                && element.Attribute(XName.Get("Key", XamlNamespace))?.Value == "Geometry.StagedClock");
    }

    private static void AssertStagedStartupActionButtonStyle(XDocument styles)
    {
        var buttonStyle = FindStyle(styles, "SettingsStartupActionButton");
        Assert.Equal("{StaticResource SettingsMiniButton}", buttonStyle.Attribute("BasedOn")?.Value);
        Assert.Contains(
            buttonStyle.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "MinWidth"
                && setter.Attribute("Value")?.Value == "84");
        Assert.Contains(
            buttonStyle.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "Height"
                && setter.Attribute("Value")?.Value == "26");
        var trigger = buttonStyle.Elements()
            .Single(element => element.Name.LocalName == "Style.Triggers")
            .Elements()
            .Single();
        Assert.Equal("DataTrigger", trigger.Name.LocalName);
        Assert.Equal("{Binding Startup.IsRepairStaged}", trigger.Attribute("Binding")?.Value);
        Assert.Equal("True", trigger.Attribute("Value")?.Value);
        AssertHasSetter(trigger, null, "Template", "{StaticResource SettingsStagedActionTemplate}");
    }

    private static void AssertStagedStartupActionTemplate(XDocument styles)
    {
        var template = styles.Descendants().Single(element =>
            element.Name.LocalName == "ControlTemplate"
            && element.Attribute(XName.Get("Key", XamlNamespace))?.Value == "SettingsStagedActionTemplate");
        Assert.Equal("{x:Type Button}", template.Attribute("TargetType")?.Value);
        Assert.DoesNotContain(
            template.Descendants(),
            element => element.Name.LocalName is
                "ControlTemplate.Triggers" or "Trigger" or "MultiDataTrigger" or
                "DataTrigger" or "EventTrigger" or "Storyboard" or "DoubleAnimation" or
                "Button" or "ToggleButton");
        var border = template.Elements().Single(element => element.Name.LocalName == "Border");
        Assert.Equal("{DynamicResource Brush.Surface.CardSelected}", border.Attribute("Background")?.Value);
        Assert.Equal("{DynamicResource Brush.Border.Hairline}", border.Attribute("BorderBrush")?.Value);
        Assert.Equal("{StaticResource Radius.Control}", border.Attribute("CornerRadius")?.Value);
        var clock = template.Descendants().Single(element => element.Name.LocalName == "Path");
        Assert.Equal("{StaticResource Geometry.StagedClock}", clock.Attribute("Data")?.Value);
        Assert.Equal("14", clock.Attribute("Width")?.Value);
        Assert.Equal("14", clock.Attribute("Height")?.Value);
        Assert.Equal("False", clock.Attribute("Focusable")?.Value);
        Assert.Equal("False", clock.Attribute("IsHitTestVisible")?.Value);
        Assert.Equal("{DynamicResource Brush.Text.Selected}", clock.Attribute("Stroke")?.Value);
        var label = template.Descendants().Single(element => element.Name.LocalName == "TextBlock");
        Assert.Equal("Repair", label.Attribute("Text")?.Value);
        Assert.Equal("{DynamicResource Brush.Text.Selected}", label.Attribute("Foreground")?.Value);
    }

    private static void AssertStagedStartupActionSlotStyle(XDocument styles)
    {
        var slot = FindStyle(styles, "SettingsStagedActionSlot");
        foreach (var (property, value) in new[]
                 {
                     ("MinWidth", "84"),
                     ("Height", "26"),
                     ("Padding", "10,2"),
                     ("Background", "{DynamicResource Brush.Surface.CardSelected}"),
                     ("BorderBrush", "{DynamicResource Brush.Border.Hairline}"),
                     ("BorderThickness", "1"),
                     ("CornerRadius", "{StaticResource Radius.Control}"),
                     ("SnapsToDevicePixels", "True"),
                 })
        {
            Assert.Contains(
                slot.Elements().Where(element => element.Name.LocalName == "Setter"),
                setter => setter.Attribute("Property")?.Value == property
                    && setter.Attribute("Value")?.Value == value);
        }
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
        var focusInitial = MethodBody(interaction, "FocusInitialControl");
        Assert.Contains("if (up is { IsEnabled: true })", focusInitial, StringComparison.Ordinal);
        Assert.Contains("if (down is { IsEnabled: true })", focusInitial, StringComparison.Ordinal);
        AssertOrdered(
            focusInitial,
            "var up = SettingsVisualTree.FindDescendant<Button>(row, \"MoveUpButton\");",
            "var down = SettingsVisualTree.FindDescendant<Button>(row, \"MoveDownButton\");");
        AssertOrdered(
            focusInitial,
            "var down = SettingsVisualTree.FindDescendant<Button>(row, \"MoveDownButton\");",
            "return row.Focus();");
        var focusControl = MethodBody(interaction, "FocusAccountControl");
        Assert.Contains("if (primary is { IsEnabled: true })", focusControl, StringComparison.Ordinal);
        Assert.Contains("if (secondary is { IsEnabled: true })", focusControl, StringComparison.Ordinal);
        ActionDispatchContractSyntax.AssertActionDispatchAndEnabledFocus(interaction);
        var listClick = MethodBody(interaction, "OnListClick");
        Assert.Contains("MoveUpButton", listClick, StringComparison.Ordinal);
        Assert.Contains("MoveDownButton", listClick, StringComparison.Ordinal);
        Assert.Contains("_ = MoveFromButton(button, \"up\");", listClick, StringComparison.Ordinal);
        Assert.Contains("_ = MoveFromButton(button, \"down\");", listClick, StringComparison.Ordinal);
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
        Assert.Contains("if (source.CaptureMouse())", drag, StringComparison.Ordinal);
        Assert.Contains("source.ReleaseMouseCapture();", drag, StringComparison.Ordinal);
        Assert.Contains(
            "if (source is not null && source.IsMouseCaptured)",
            drag,
            StringComparison.Ordinal);
        Assert.Contains("if (_pendingSource is null)", drag, StringComparison.Ordinal);

        var beginDrag = MethodBody(drag, "BeginDragAttempt");
        Assert.Contains("ClearPendingAttempt();", beginDrag, StringComparison.Ordinal);
        Assert.Contains("return false;", beginDrag, StringComparison.Ordinal);
        var mouseDown = MethodBody(drag, "OnPreviewMouseLeftButtonDown");
        AssertOrdered(
            mouseDown,
            "ClearPendingAttempt();",
            "FindAncestor<Border>(source)");
        var move = MethodBody(drag, "OnPreviewMouseMove");
        Assert.Contains("ClearPendingAttempt();", move, StringComparison.Ordinal);
        Assert.Contains("if (_pendingSource is null)", move, StringComparison.Ordinal);
        var up = MethodBody(drag, "OnPreviewMouseLeftButtonUp");
        Assert.Contains("ClearPendingAttempt();", up, StringComparison.Ordinal);
        var lost = MethodBody(drag, "OnLostMouseCapture");
        Assert.Contains("ClearPendingAttempt();", lost, StringComparison.Ordinal);
        var continueDrag = MethodBody(drag, "ContinueDragAttempt");
        AssertOrdered(
            continueDrag,
            "ClearPendingAttempt();",
            "DragDrop.DoDragDrop(source");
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
    public void SettingsCoordinatorClearsAccountOrderPreviewOnFailureAndDialogClose()
    {
        var coordinator = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogRunCoordinator.cs");
        Assert.Contains("if (!result.AccountApplied)", coordinator, StringComparison.Ordinal);
        Assert.Contains("_viewModel.AccountList.ClearAccountOrderPreview();", coordinator, StringComparison.Ordinal);
        Assert.Contains("_viewModel.AccountList.PreviewAccountOrder(accountOrder);", coordinator, StringComparison.Ordinal);
        Assert.DoesNotContain("RestoreAccountOrderPreview", coordinator, StringComparison.Ordinal);
        var showDialog = MethodBody(coordinator, "ShowDialogAsync");
        Assert.Contains(
            "newSettingsDialog(draft,PreviewAccountOrder,promptHost)",
            Compact(showDialog),
            StringComparison.Ordinal);
        AssertOrdered(showDialog, "finally", "_viewModel.AccountList.ClearAccountOrderPreview();");
    }

    [Fact]
    public void ExplicitCancelAndWindowDismissUseDistinctSafePathsAndStageDefaults()
    {
        AssertCancelAndDismissControllers();
        AssertWindowDismissInputAndView();
        AssertHeaderCloseAndCancelCopy();

        var dialogXaml = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialog.xaml");
        Assert.DoesNotContain("IsCancel=", dialogXaml, StringComparison.Ordinal);
    }

    private static void AssertCancelAndDismissControllers()
    {
        var controllers = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogControllers.cs");
        var closeClick = SettingsContractSyntax.MethodText(controllers, "OnCloseClick");
        var cancelClick = SettingsContractSyntax.MethodText(controllers, "OnCancelClick");
        Assert.Contains("_dialog.Close()", closeClick, StringComparison.Ordinal);
        Assert.DoesNotContain("RequestExplicitCancel", closeClick, StringComparison.Ordinal);
        Assert.Contains("_dialog.RequestExplicitCancel()", cancelClick, StringComparison.Ordinal);
        Assert.DoesNotContain("CloseDialog", controllers, StringComparison.Ordinal);
        SettingsBindingSyntax.AssertSingleEventSubscription(
            controllers,
            "SettingsDialogActionController",
            "SettingsDialogActionController",
            "dialog.CloseButton.Click",
            "OnCloseClick");
        SettingsBindingSyntax.AssertSingleEventSubscription(
            controllers,
            "SettingsDialogActionController",
            "SettingsDialogActionController",
            "dialog.CancelButton.Click",
            "OnCancelClick");
        Assert.DoesNotContain("RevertToApplied", controllers, StringComparison.Ordinal);
        Assert.DoesNotContain("_restoreAccountOrderPreview", controllers, StringComparison.Ordinal);
        Assert.DoesNotContain("Changes discarded.", controllers, StringComparison.Ordinal);

        var resetClick = MethodBody(controllers, "OnResetClick");
        Assert.Contains("_account.ResetDrag();", resetClick, StringComparison.Ordinal);
        Assert.Contains("_thresholds.RunWithoutSync(_draft.ResetToDefaults);", resetClick, StringComparison.Ordinal);
        Assert.Contains("_previewAccountOrder(_draft.AccountOrderIds);", resetClick, StringComparison.Ordinal);
        Assert.Contains("_account.ScheduleUpdate();", resetClick, StringComparison.Ordinal);
        Assert.Contains("Defaults staged. Apply to save.", resetClick, StringComparison.Ordinal);
        Assert.DoesNotContain("Startup.RequestRepair", resetClick, StringComparison.Ordinal);
    }

    private static void AssertWindowDismissInputAndView()
    {
        var input = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogWindowInput.cs");
        CloseContractSyntax.AssertSettingsWindowEscFlow(input);
        Assert.DoesNotContain("if (!_isBusy())", MethodBody(input, "OnWindowPreviewKeyDown"), StringComparison.Ordinal);
        SettingsBindingSyntax.AssertSingleEventSubscription(
            input,
            "SettingsDialogWindowInput",
            "Attach",
            "dialog.PreviewKeyDown",
            "handler.OnWindowPreviewKeyDown");

        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        SettingsBindingSyntax.AssertSingleEventSubscription(
            view,
            "SettingsDialogView",
            "AttachWindow",
            "dialog.Closing",
            "OnClosing");
        SettingsWiringSyntax.AssertConstructorInvokes(
            view,
            "SettingsDialogView",
            "AttachWindow",
            "dialog");
        var closing = MethodBody(view, "OnClosing");
        AssertOrdered(closing, "_account.ResetDrag();", "_thresholds.CancelActivePointerGesture();");
        AssertOrdered(closing, "_thresholds.CancelActivePointerGesture();", "e.Cancel = _close.RequestWindowDismiss();");
        Assert.DoesNotContain("if (!_shutdownClose && _busy)", closing, StringComparison.Ordinal);
        Assert.DoesNotContain("e.Cancel = true;", closing, StringComparison.Ordinal);
        var shutdown = MethodBody(view, "CloseForShutdown");
        AssertOrdered(shutdown, "_account.ResetDrag();", "_thresholds.CancelActivePointerGesture();");
        AssertOrdered(shutdown, "_thresholds.CancelActivePointerGesture();", "_close.BeginShutdown();");
        Assert.DoesNotContain("_dialog.Close();", shutdown, StringComparison.Ordinal);
        var closed = MethodBody(view, "OnClosed");
        AssertOrdered(closed, "_close.OnClosed();", "_account.Detach();");
        var loaded = MethodBody(view, "OnLoaded");
        AssertOrdered(loaded, "if (_close.CompleteDeferredClose())", "_layout.Update(");
    }

    private static void AssertHeaderCloseAndCancelCopy()
    {
        var document = LoadSettingsDialog();
        var close = document.Descendants().Single(element => Named(element) == "CloseButton");
        Assert.Equal("Close Settings", close.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal(
            "Close Settings. You'll be asked before unsaved changes are discarded.",
            close.Attribute("AutomationProperties.HelpText")?.Value);
        Assert.Equal(
            "Close Settings. You'll be asked before unsaved changes are discarded.",
            ToolTipContent(close));
    }

    [Fact]
    public void StartupDraftAndConfirmationAreMappedBeforeAnySectionWrites()
    {
        var controllers = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogControllers.cs");
        Assert.Contains(
            "_draft.Startup.SetEnabled(toggle.IsChecked == true);",
            controllers,
            StringComparison.Ordinal);
        Assert.Contains("_draft.Startup.RequestRepair()", controllers, StringComparison.Ordinal);

        var coordinator = TrackedFiles.ReadText("src/BaboJUPulse.Core/Presentation/SettingsApplyCoordinator.cs");
        SettingsContractSyntax.AssertDeclinedPreflightGatesAllWrites(coordinator);
        var core = MethodBody(coordinator, "ApplyCoreAsync");
        AssertOrdered(
            core,
            "var preflight = ConfirmStartupIfReady(",
            "var earlyResult = await ApplyAccountAsync(");
        AssertOrdered(
            core,
            "var earlyResult = await ApplyAccountAsync(",
            "var earlyResult = await ApplyNotificationsAsync(");
        AssertOrdered(
            core,
            "var earlyResult = await ApplyNotificationsAsync(",
            "var earlyResult = await _startupApply.ApplyAsync(");
        var preflight = MethodBody(coordinator, "ConfirmStartupIfReady");
        Assert.Contains(
            "if (!_startupApply.Confirm(startupPlan))",
            preflight,
            StringComparison.Ordinal);
        Assert.Contains("SettingsApplyOutcome.Declined", preflight, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyAccountAsync", preflight, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyNotificationsAsync", preflight, StringComparison.Ordinal);
        Assert.DoesNotContain("_startupApply.ApplyAsync", preflight, StringComparison.Ordinal);
        Assert.Equal(1, CountOccurrences(coordinator, "_startupApply.Confirm("));

        var prompt = TrackedFiles.ReadText("src/BaboJUPulse/Tray/StartupConfirmationPrompt.cs");
        var runCoordinator = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogRunCoordinator.cs");
        PromptContractSyntax.AssertStartupConfirmationUsesSharedPrompt(
            prompt,
            TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsCoordinatorContext.cs"),
            runCoordinator,
            TrackedFiles.ReadText("src/BaboJUPulse.Core/Presentation/SettingsStartupApply.cs"));
        Assert.Contains(
            "StartupConfirmationMessages.For(request)",
            prompt,
            StringComparison.Ordinal);

        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        Assert.Contains("_dialog.RootGrid.IsEnabled = false;", view, StringComparison.Ordinal);
        var onApply = MethodBody(runCoordinator, "OnApplyRequested");
        AssertOrdered(
            onApply,
            "!dialog.TryBeginBusy()",
            "var result = await _applyCoordinator");
    }

    [Fact]
    public void ApplyStaysOpenGuardsCleanDraftAndDoesNotClearErrorsOnStaleNoOp()
    {
        var coordinator = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogRunCoordinator.cs");
        var onApply = MethodBody(coordinator, "OnApplyRequested");
        Assert.Contains("draft = _activeDraft;", onApply, StringComparison.Ordinal);
        SettingsGuardSyntax.AssertDirectGuardDominatesEffects(
            coordinator,
            "OnApplyRequested",
            "draft=_activeDraft",
            "!draft.CanApply",
            "dialog=_activeDialog",
            "_applyActive=true",
            "_workGate.TryEnter()",
            "dialog.TryBeginBusy()");
        Assert.DoesNotContain("dialog.Close()", onApply, StringComparison.Ordinal);
        Assert.DoesNotContain("Close()", onApply, StringComparison.Ordinal);
        Assert.Contains("if (busy && !_workGate.IsStopping && IsActiveDialog(dialog))", onApply, StringComparison.Ordinal);
        AssertOrdered(onApply, "var result = await _applyCoordinator", "announcement = result.Announcement;");
        AssertOrdered(onApply, "announcement = result.Announcement;", "dialog.EndBusy(announcement);");
        Assert.DoesNotContain("_announce", onApply, StringComparison.Ordinal);

        var controllers = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogControllers.cs");
        var onApplyClick = SettingsContractSyntax.MethodText(controllers, "OnApplyClick");
        Assert.Contains("_dialog.RaiseApplyRequested()", onApplyClick, StringComparison.Ordinal);
        Assert.DoesNotContain("Close", onApplyClick, StringComparison.Ordinal);
        Assert.DoesNotContain("Revert", onApplyClick, StringComparison.Ordinal);
    }

    [Fact]
    public void ApplyFocusIsCapturedBeforeFreezeAndRestoredOnceWhenSafe()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        var begin = MethodBody(view, "TryBeginBusy");
        Assert.Contains("_close.CaptureApplyFocus();", begin, StringComparison.Ordinal);
        AssertOrdered(begin, "_close.CaptureApplyFocus();", "_busy = true;");
        AssertOrdered(begin, "_close.CaptureApplyFocus();", "_dialog.RootGrid.IsEnabled = false;");

        var end = MethodBody(view, "EndBusy");
        AssertOrdered(end, "_dialog.RootGrid.IsEnabled = true;", "_account.UpdateRows();");
        AssertOrdered(end, "_account.UpdateRows();", "_close.RestoreFocusAfterBusy();");
        AssertOrdered(end, "_close.RestoreFocusAfterBusy();", "Announce(announcement);");

        var close = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogCloseController.cs");
        Assert.Contains(
            "_restoreApplyFocus = _dialog.ApplyButton.IsKeyboardFocused",
            SettingsContractSyntax.MethodText(close, "CaptureApplyFocus"),
            StringComparison.Ordinal);
        var restore = MethodBody(close, "RestoreFocusAfterBusy");
        Assert.Contains("var restore = _restoreApplyFocus;", restore, StringComparison.Ordinal);
        Assert.Contains("_restoreApplyFocus = false;", restore, StringComparison.Ordinal);
        AssertOrdered(restore, "var restore = _restoreApplyFocus;", "_restoreApplyFocus = false;");
        AssertRestoreFocusGuards(restore);
        Assert.Contains(
            "var target = _dialog.ApplyButton is { IsEnabled: true, IsVisible: true }",
            restore,
            StringComparison.Ordinal);
        Assert.Contains("_dialog.CancelButton", restore, StringComparison.Ordinal);
        Assert.Contains("_ = target.Focus();", restore, StringComparison.Ordinal);
        Assert.DoesNotContain("SettingsFocusCues", restore, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowCues", restore, StringComparison.Ordinal);
        Assert.DoesNotContain("Dispatcher.InvokeAsync", restore, StringComparison.Ordinal);

        var valid = MethodBody(close, "HasValidKeyboardFocus");
        Assert.Contains("Keyboard.FocusedElement is not DependencyObject focused", valid, StringComparison.Ordinal);
        Assert.Contains("ReferenceEquals(focused, _dialog)", valid, StringComparison.Ordinal);
        Assert.Contains("focused is UIElement { IsEnabled: true, IsVisible: true }", valid, StringComparison.Ordinal);
        Assert.Contains("_dialog.RootGrid.IsAncestorOf(focused)", valid, StringComparison.Ordinal);
    }

    private static void AssertRestoreFocusGuards(string restore)
    {
        Assert.Contains("if (!restore ||", restore, StringComparison.Ordinal);
        foreach (var guard in new[]
                 {
                     "_isBusy()",
                     "_stopping",
                     "_workflow.State != SettingsCloseState.Idle",
                     "!_dialog.IsLoaded",
                     "!_dialog.IsVisible",
                     "!_dialog.IsActive",
                     "_dialog.Dispatcher.HasShutdownStarted",
                     "HasValidKeyboardFocus()",
                 })
        {
            Assert.Contains(guard, restore, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void SettingsCloseControllerUsesWorkflowPolicyAndGuardsQueuedEdits()
    {
        var close = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogCloseController.cs");
        Assert.Contains("new SettingsCloseWorkflow(", close, StringComparison.Ordinal);
        Assert.Contains("internal bool CanBeginBusy => _workflow.CanBeginBusy;", close, StringComparison.Ordinal);

        var dismiss = SettingsContractSyntax.MethodText(close, "RequestWindowDismiss");
        AssertOrdered(dismiss, "!_workflow.ConsumeAuthorizedClose()", "!_workflow.IsStoppingOrClosed");
        AssertOrdered(dismiss, "!_workflow.IsStoppingOrClosed", "_workflow.RequestWindowDismiss(_draft.IsDirty, _isBusy())");
        Assert.Contains(
            "_workflow.RequestExplicitCancel(_draft.IsDirty, _isBusy())",
            SettingsContractSyntax.MethodText(close, "RequestExplicitCancel"),
            StringComparison.Ordinal);

        var shutdown = MethodBody(close, "BeginShutdown");
        AssertOrdered(shutdown, "_stopping = true;", "_workflow.BeginShutdown();");
        var closed = MethodBody(close, "OnClosed");
        AssertOrdered(closed, "_workflow.MarkClosed();", "_promptHost.DismissWithoutConsent();");

        var post = MethodBody(close, "PostPrompt");
        AssertOrdered(post, "if (_dialog.Dispatcher.HasShutdownStarted)", "_dialog.Dispatcher.InvokeAsync(action, DispatcherPriority.Normal)");
        Assert.Contains("catch (InvalidOperationException)", post, StringComparison.Ordinal);
        Assert.Contains(
            "_promptHost.TryShow(_dialog)",
            SettingsContractSyntax.MethodText(close, "ShowDiscardPrompt"),
            StringComparison.Ordinal);
        AssertContainsAll(
            SettingsContractSyntax.MethodText(close, "CanShowDiscardPrompt"),
            "!_stopping",
            "!_promptHost.IsStopping",
            "!_isBusy()",
            "_draft.IsDirty",
            "_dialog.IsLoaded",
            "_dialog.IsVisible",
            "_dialog.IsActive",
            "_workflow.State == SettingsCloseState.PromptQueued");
    }

    [Fact]
    public void SettingsClosePromptBlocksEditsRestoresFocusAndDismissesOnShutdown()
    {
        var close = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogCloseController.cs");
        var queued = MethodBody(close, "OnPromptQueued");
        AssertOrdered(queued, "_prePromptFocus = _pendingDismissFocus ?? Keyboard.FocusedElement;", "_pendingDismissFocus = null;");
        AssertOrdered(queued, "_pendingDismissFocus = null;", "_promptInputEpoch = _inputEpoch;");
        AssertOrdered(queued, "_promptInputEpoch = _inputEpoch;", "_dialog.RootGrid.IsEnabled = false;");
        Assert.Contains("_inputEpoch++", MethodBody(close, "OnWindowInput"), StringComparison.Ordinal);

        var ended = MethodBody(close, "OnPromptEnded");
        Assert.Contains("if (_stopping || _promptHost.IsStopping || _workflow.IsStoppingOrClosed)", ended, StringComparison.Ordinal);
        AssertOrdered(ended, "_dialog.RootGrid.IsEnabled = true;", "if (!consent)");
        AssertOrdered(ended, "if (!consent)", "RestoreFocusAfterPrompt();");

        var restore = MethodBody(close, "RestoreFocusAfterPrompt");
        AssertContainsAll(
            restore,
            "_stopping",
            "_promptHost.IsStopping",
            "_workflow.State != SettingsCloseState.Idle",
            "_isBusy()",
            "_inputEpoch != _promptInputEpoch",
            "!_dialog.IsLoaded",
            "!_dialog.IsVisible",
            "!_dialog.IsActive",
            "_dialog.Dispatcher.HasShutdownStarted");
        Assert.Contains(
            "if (_prePromptFocus is UIElement { IsEnabled: true, IsVisible: true } previous &&",
            restore,
            StringComparison.Ordinal);
        AssertOrdered(restore, "_ = previous.Focus();", "if (_dialog.ApplyButton is { IsEnabled: true, IsVisible: true })");
        AssertOrdered(restore, "_ = _dialog.ApplyButton.Focus();", "if (_dialog.CancelButton is { IsEnabled: true, IsVisible: true })");
        AssertOrdered(restore, "_ = _dialog.CancelButton.Focus();", "_ = _dialog.Focus();");
        Assert.DoesNotContain("SettingsFocusCues", restore, StringComparison.Ordinal);
        Assert.DoesNotContain("ShowCues", restore, StringComparison.Ordinal);
        Assert.DoesNotContain("SettingsFocusCues", ended, StringComparison.Ordinal);

        var owner = MethodBody(close, "CloseOwnerWindow");
        AssertOrdered(owner, "if (!_dialog.IsLoaded)", "_closeOwnerWhenLoaded = true;");
        Assert.Contains("_dialog.Close();", owner, StringComparison.Ordinal);
        Assert.Contains("catch (InvalidOperationException)", owner, StringComparison.Ordinal);
        var deferred = MethodBody(close, "CompleteDeferredClose");
        AssertOrdered(deferred, "if (!_closeOwnerWhenLoaded)", "return false;");
        AssertOrdered(deferred, "_closeOwnerWhenLoaded = false;", "CloseOwnerWindow();");
    }

    [Fact]
    public void DismissalFocusLossSkipsThresholdNormalizationWhileExplicitLossNormalizes()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        Assert.Contains(
            "newSettingsDialogThresholdController(dialog,draft,()=>_close.IsWindowDismissalPending)",
            Compact(view),
            StringComparison.Ordinal);

        var close = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogCloseController.cs");
        Assert.DoesNotContain("NormalizeThreshold", close, StringComparison.Ordinal);
        Assert.DoesNotContain("SetThresholdText", close, StringComparison.Ordinal);
        Assert.DoesNotContain("NormalizeThreshold", view, StringComparison.Ordinal);
        Assert.Contains("internal bool IsWindowDismissalPending =>", close, StringComparison.Ordinal);
        AssertContainsAll(
            close,
            "_stopping ||",
            "_workflow.State is SettingsCloseState.PromptQueued or",
            "SettingsCloseState.PromptOpen or",
            "SettingsCloseState.AuthorizedClose or",
            "SettingsCloseState.Stopping or",
            "SettingsCloseState.Closed");
        SettingsBindingSyntax.AssertSingleEventSubscription(
            close,
            "SettingsDialogCloseController",
            "SettingsDialogCloseController",
            "dialog.PreviewKeyDown",
            "OnWindowInput",
            expectedHandlerTotal: 2);
        SettingsBindingSyntax.AssertSingleEventSubscription(
            close,
            "SettingsDialogCloseController",
            "SettingsDialogCloseController",
            "dialog.PreviewMouseDown",
            "OnWindowInput",
            expectedHandlerTotal: 2);
        var input = MethodBody(close, "OnWindowInput");
        Assert.Contains("_inputEpoch++;", input, StringComparison.Ordinal);
        Assert.Contains("ChangedButton: MouseButton.Left", input, StringComparison.Ordinal);
        Assert.Contains("IsCloseButtonSource(mouse.OriginalSource)", input, StringComparison.Ordinal);
        Assert.Contains("_pendingDismissFocus =", input, StringComparison.Ordinal);
        Assert.Contains("Keyboard.FocusedElement", input, StringComparison.Ordinal);
        var source = SettingsContractSyntax.MethodText(close, "IsCloseButtonSource");
        Assert.Contains("SettingsVisualTree.FindAncestor<Button>(dependency)", source, StringComparison.Ordinal);
        Assert.Contains("_dialog.CloseButton", source, StringComparison.Ordinal);

        var interaction = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogInteraction.cs");
        var lost = MethodBody(interaction, "HandleLostKeyboardFocus");
        Assert.Contains("IsDismissalFocusLoss(e)", lost, StringComparison.Ordinal);
        AssertOrdered(lost, "IsDismissalFocusLoss(e)", "Normalize(threshold);");
        Assert.Equal(1, CountOccurrences(lost, "Normalize(threshold);"));
        var guard = MethodBody(interaction, "IsDismissalFocusLoss");
        Assert.Contains("_isWindowDismissalPending()", guard, StringComparison.Ordinal);
        Assert.Contains("e.NewFocus is DependencyObject focused", guard, StringComparison.Ordinal);
        Assert.Contains(
            "ReferenceEquals(SettingsVisualTree.FindAncestor<Button>(focused), _dialog.CloseButton)",
            guard,
            StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsCoordinatorOwnsPromptHostFocusAndShutdownPreviewCleanup()
    {
        var view = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogView.cs");
        var compactView = Compact(view);
        Assert.Contains("newSettingsDialogCloseController(dialog,draft,promptHost,()=>_busy)", compactView, StringComparison.Ordinal);
        Assert.Contains("if(_busy||!_close.CanBeginBusy)", compactView, StringComparison.Ordinal);
        Assert.Contains("_close.RequestExplicitCancel()", compactView, StringComparison.Ordinal);
        SettingsWiringSyntax.AssertConstructorCreatesObject(
            view,
            "SettingsDialogView",
            "SettingsDialogCloseController",
            "_close",
            "dialog");
        SettingsWiringSyntax.AssertConstructorCreatesObject(
            view,
            "SettingsDialogView",
            "SettingsDialogThresholdController",
            "_thresholds",
            "dialog");
        SettingsWiringSyntax.AssertConstructorCreatesObject(
            view,
            "SettingsDialogView",
            "SettingsDialogActionController",
            "_",
            "dialog");
        SettingsWiringSyntax.AssertConstructorInvokes(
            view,
            "SettingsDialogView",
            "SettingsDialogWindowInput.Attach",
            "dialog");

        var dialog = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialog.xaml.cs");
        Assert.Contains("ArgumentNullException.ThrowIfNull(promptHost);", dialog, StringComparison.Ordinal);
        Assert.Contains(
            "newSettingsDialogView(this,draft,previewAccountOrder,promptHost)",
            Compact(dialog),
            StringComparison.Ordinal);
        Assert.Contains("internal void RequestExplicitCancel() => _view.RequestExplicitCancel();", dialog, StringComparison.Ordinal);

        var coordinator = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialogRunCoordinator.cs");
        var showDialog = Compact(MethodBody(coordinator, "ShowDialogAsync"));
        Assert.Contains("newSettingsDiscardPromptHost(_attachDialogTheme,()=>_workGate.IsStopping)", showDialog, StringComparison.Ordinal);
        AssertOrdered(
            showDialog,
            "newSettingsDiscardPromptHost(_attachDialogTheme,()=>_workGate.IsStopping)",
            "newSettingsDialog(draft,PreviewAccountOrder,promptHost)");
        Assert.Contains("_activePromptHost=promptHost;", showDialog, StringComparison.Ordinal);
        Assert.Contains("_activePromptHost=null;", showDialog, StringComparison.Ordinal);
        AssertOrdered(showDialog, "_attachDialogTheme(dialog);", "dialog.ShowDialog()");

        var focus = MethodBody(coordinator, "FocusActiveDialog");
        Assert.Contains("lock (_gate)", focus, StringComparison.Ordinal);
        Assert.Contains("promptHost.FocusActivePrompt()", focus, StringComparison.Ordinal);
        AssertOrdered(focus, "promptHost.FocusActivePrompt()", "SettingsDialogWindowInput.Focus(dialog)");
        SettingsGuardSyntax.AssertInvocationNotInsideLock(coordinator, "FocusActiveDialog", "FocusActivePrompt");
        SettingsGuardSyntax.AssertInvocationNotInsideLock(coordinator, "FocusActiveDialog", "Focus");

        var shutdown = MethodBody(coordinator, "CloseDialogForShutdown");
        AssertOrdered(shutdown, "_viewModel.AccountList.ClearAccountOrderPreview();", "dialog.CloseForShutdown();");
    }

    [Fact]
    public void SettingsDiscardPromptHostShowsThemeAttachedOwnedModalAndFocusesChild()
    {
        var host = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDiscardPromptHost.cs");
        var show = MethodBody(host, "TryShow");
        Assert.Contains("new SettingsDiscardDialog", show, StringComparison.Ordinal);
        Assert.Contains("Owner = owner", show, StringComparison.Ordinal);
        AssertOrdered(show, "new SettingsDiscardDialog", "_attachDialogTheme(prompt);");
        AssertOrdered(show, "_attachDialogTheme(prompt);", "return prompt.ShowDialog();");
        AssertOrdered(show, "_activePrompt = prompt;", "try");
        AssertOrdered(show, "return prompt.ShowDialog();", "_activePrompt = null;");
        Assert.Contains("finally", show, StringComparison.Ordinal);
        SettingsGuardSyntax.AssertInvocationNotInsideLock(host, "TryShow", "ShowDialog");

        var focus = MethodBody(host, "FocusActivePrompt");
        Assert.Contains("prompt is null || !prompt.IsVisible || prompt.Dispatcher.HasShutdownStarted", focus, StringComparison.Ordinal);
        AssertOrdered(focus, "prompt.Activate();", "_ = prompt.FocusDefaultAction();");

        var dismiss = MethodBody(host, "DismissWithoutConsent");
        Assert.Contains("prompt.Dispatcher.CheckAccess()", dismiss, StringComparison.Ordinal);
        Assert.Contains("prompt.Dispatcher.InvokeAsync", dismiss, StringComparison.Ordinal);
        Assert.Contains("ClosePrompt(prompt);", dismiss, StringComparison.Ordinal);
        var close = MethodBody(host, "ClosePrompt");
        Assert.Contains("prompt.Close();", close, StringComparison.Ordinal);
        Assert.Contains("catch (InvalidOperationException)", close, StringComparison.Ordinal);
    }

    private static void AssertContainsAll(string text, params string[] expected)
    {
        foreach (var value in expected)
        {
            Assert.Contains(value, text, StringComparison.Ordinal);
        }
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

        var gate = TrackedFiles.ReadText("src/BaboJUPulse.Core/Presentation/CoordinatorWorkGate.cs");
        Assert.Contains(
            "var deadline = grace > TimeSpan.Zero ? Task.Delay(grace) : Task.CompletedTask;",
            gate,
            StringComparison.Ordinal);
        Assert.Contains("requestClose();", gate, StringComparison.Ordinal);
        Assert.Contains("StartCancellation();", gate, StringComparison.Ordinal);
        Assert.Contains("_lifetime.CancelAsync()", gate, StringComparison.Ordinal);
        Assert.DoesNotContain("await _lifetime.CancelAsync()", gate, StringComparison.Ordinal);
        Assert.DoesNotContain("if (!cancellation.IsCompleted)", gate, StringComparison.Ordinal);
        Assert.Contains("OnCancellationCompleted", gate, StringComparison.Ordinal);
        Assert.Contains("ExecuteSynchronously", gate, StringComparison.Ordinal);
        Assert.DoesNotContain("_lifetime.Cancel()", gate, StringComparison.Ordinal);
        var stop = MethodBody(gate, "StopAsync");
        AssertOrdered(stop, "try", "requestClose();");
        AssertOrdered(stop, "requestClose();", "finally");
        AssertOrdered(stop, "finally", "StartCancellation();");
        Assert.Contains(".WhenAny(drained, deadline)", stop, StringComparison.Ordinal);
        var dispose = MethodBody(gate, "Dispose");
        Assert.Contains("_cancellationPending = true;", dispose, StringComparison.Ordinal);
        Assert.DoesNotContain("_cancellationPending = false;", dispose, StringComparison.Ordinal);
        AssertOrdered(dispose, "StartCancellation();", "finally");
        Assert.Contains("DisposeResources();", dispose, StringComparison.Ordinal);
    }

    [Fact]
    public void SwitchTemplateUsesAnimatedEndpointStatesAndRestrainedFocus()
    {
        var style = FindStyle(LoadSettingsStyles(), "SettingsSwitchStyle");
        var template = style.Descendants()
            .Single(element => element.Name.LocalName == "ControlTemplate");
        var root = template.Elements().First(element => element.Name.LocalName == "Grid");

        AssertSwitchBoundsAndThumb(style, root);
        AssertSwitchVisualStates(root);
        AssertSwitchTriggers(template, root);
        AssertSwitchFocusIndicator(root);
    }

    [Fact]
    public void SwitchVisualStateManagerHonorsReducedMotionWithoutSubscriptionsOrDisabledGate()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsSwitchVisualStateManager.cs");
        var compact = Compact(source);

        Assert.Contains("SettingsSwitchVisualStateManager:VisualStateManager", compact, StringComparison.Ordinal);
        Assert.Contains("GoToStateCore(", compact, StringComparison.Ordinal);
        Assert.Contains("base.GoToStateCore(", compact, StringComparison.Ordinal);
        Assert.Contains("SystemParameters.ClientAreaAnimation", compact, StringComparison.Ordinal);
        Assert.Contains("control.IsLoaded", compact, StringComparison.Ordinal);
        Assert.Contains("control.IsVisible", compact, StringComparison.Ordinal);
        Assert.Contains("stateGroupsRoot.IsLoaded", compact, StringComparison.Ordinal);
        Assert.Contains("stateGroupsRoot.IsVisible", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("StaticPropertyChanged", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("IsEnabled", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("+=", source, StringComparison.Ordinal);
        Assert.DoesNotContain("-=", source, StringComparison.Ordinal);
        SwitchMotionContractSyntax.AssertMotionGateControlsBaseCall(source);
    }

    [Fact]
    public void SettingsStylesResolveSameDictionaryStaticResourcesBeforeUse()
    {
        var root = LoadSettingsStyles().Root;
        Assert.NotNull(root);
        var resources = root.Elements().ToArray();
        var keys = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < resources.Length; index++)
        {
            var key = resources[index].Attribute(XName.Get("Key", XamlNamespace))?.Value;
            if (!string.IsNullOrEmpty(key))
            {
                keys[key] = index;
            }
        }

        for (var index = 0; index < resources.Length; index++)
        {
            foreach (var attribute in resources[index].DescendantsAndSelf().Attributes())
            {
                foreach (var reference in StaticResourceKeys(attribute.Value))
                {
                    if (keys.TryGetValue(reference, out var definitionIndex))
                    {
                        Assert.True(
                            definitionIndex < index,
                            $"StaticResource {reference} is declared at resource {definitionIndex} "
                            + $"but used by resource {index}.");
                    }
                }
            }
        }

        Assert.True(keys["SettingsThresholdUnit"] < keys["SettingsThresholdTextBox"]);
    }

    [Fact]
    public void ThresholdTemplateUsesOneChromeIntegratedUnitAndInsetFocus()
    {
        var style = FindStyle(LoadSettingsStyles(), "SettingsThresholdTextBox");
        var template = StyleTemplate(style);

        AssertThresholdStyle(style);
        var chrome = AssertThresholdChrome(template);
        AssertThresholdSuffix(chrome, template);
        AssertThresholdFocus(template, chrome);
    }

    [Fact]
    public void ThresholdRowsUseStarLabelAutoEditorAndNoNestedUnitBox()
    {
        var document = LoadSettingsDialog();
        var xaml = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialog.xaml");
        Assert.DoesNotContain("SettingsThresholdUnit", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"%\"", xaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"% left\"", xaml, StringComparison.Ordinal);

        Assert.Equal(4, document.Descendants().Count(element =>
            element.Name.LocalName == "TextBox"
            && (element.Attribute("Style")?.Value.Contains("SettingsThresholdTextBox", StringComparison.Ordinal) ?? false)));
        foreach (var name in new[]
                 {
                     "ResourceHighTextBox",
                     "ResourceClearTextBox",
                     "QuotaLowTextBox",
                     "QuotaClearTextBox",
                 })
        {
            AssertThresholdRow(document, name);
        }
    }

    [Fact]
    public void SettingsStylesReplaceProtrudingFocusRingsWithInBoundsGeometry()
    {
        var styles = LoadSettingsStyles();
        var text = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsStyles.xaml");

        Assert.DoesNotContain("FocusRing", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Margin=\"-", text, StringComparison.Ordinal);
        Assert.All(
            styles.Descendants().Attributes("Margin"),
            attribute => Assert.False(attribute.Value.StartsWith('-')));
        Assert.Contains(
            "IsHitTestVisible=\"False\"",
            text,
            StringComparison.Ordinal);
    }

    [Fact]
    public void FocusCuesRequireShowCuesAndEnabledOnTheOwnerAndHoverStaysNeutral()
    {
        var styles = LoadSettingsStyles();
        var dialog = LoadSettingsDialog();
        Assert.Equal(5, CountFocusCueTriggers(styles));
        Assert.Equal(1, CountFocusCueTriggers(dialog));
        foreach (var document in new[] { styles, dialog })
        {
            foreach (var trigger in FocusCueTriggers(document))
            {
                AssertConditionContains(trigger, "ShowCues");
                AssertConditionContains(trigger, "IsEnabled");
            }

            Assert.DoesNotContain(
                document.Descendants(),
                element => element.Name.LocalName == "Trigger"
                    && element.Attribute("Property")?.Value == "IsKeyboardFocused");
            Assert.DoesNotContain(
                document.Descendants(),
                element => element.Name.LocalName == "DataTrigger"
                    && (element.Attribute("Binding")?.Value ?? string.Empty)
                        .Contains("IsKeyboardFocused", StringComparison.Ordinal));
        }

        AssertPointerHoverUsesNoFocusBrush(styles);
        AssertNoTemplatedParentTriggerBindings(styles);
        AssertNoTemplatedParentTriggerBindings(dialog);
    }

    [Fact]
    public void SettingsButtonsUseOneLocalTemplateAndSettingsOnlyStyles()
    {
        var styles = LoadSettingsStyles();
        var template = styles.Descendants().Single(element =>
            element.Name.LocalName == "ControlTemplate"
            && element.Attribute(XName.Get("Key", XamlNamespace))?.Value == "SettingsButtonTemplate");
        var chrome = template.Descendants().Single(element => Named(element) == "Chrome");
        Assert.Equal("{TemplateBinding Background}", chrome.Attribute("Background")?.Value);
        Assert.Equal("{TemplateBinding BorderBrush}", chrome.Attribute("BorderBrush")?.Value);
        Assert.Equal("{TemplateBinding BorderThickness}", chrome.Attribute("BorderThickness")?.Value);

        var presenter = chrome.Elements().Single(element => element.Name.LocalName == "ContentPresenter");
        Assert.Equal("{TemplateBinding Padding}", presenter.Attribute("Margin")?.Value);
        Assert.Equal("{TemplateBinding HorizontalContentAlignment}", presenter.Attribute("HorizontalAlignment")?.Value);
        Assert.Equal("{TemplateBinding VerticalContentAlignment}", presenter.Attribute("VerticalAlignment")?.Value);
        Assert.Equal("True", presenter.Attribute("RecognizesAccessKey")?.Value);

        var focusLine = template.Descendants().Single(element => Named(element) == "FocusLine");
        Assert.Equal("2", focusLine.Attribute("Height")?.Value);
        Assert.Equal("Bottom", focusLine.Attribute("VerticalAlignment")?.Value);
        Assert.Equal("{TemplateBinding Foreground}", focusLine.Attribute("Fill")?.Value);
        Assert.Equal("Collapsed", focusLine.Attribute("Visibility")?.Value);
        Assert.Equal("False", focusLine.Attribute("IsHitTestVisible")?.Value);
        Assert.DoesNotContain("-", focusLine.Attribute("Margin")?.Value ?? string.Empty, StringComparison.Ordinal);
        var triggers = template.Elements()
            .Single(element => element.Name.LocalName == "ControlTemplate.Triggers")
            .Elements().ToArray();
        var focusTrigger = triggers.Single(trigger =>
            trigger.Name.LocalName == "MultiDataTrigger"
            && HasCondition(
                trigger,
                "{Binding IsKeyboardFocused, RelativeSource={RelativeSource Self}}",
                "True"));
        AssertCondition(
            focusTrigger,
            "{Binding Path=(local:SettingsFocusCues.ShowCues), RelativeSource={RelativeSource Self}}",
            "True");
        AssertCondition(
            focusTrigger,
            "{Binding IsEnabled, RelativeSource={RelativeSource Self}}",
            "True");
        AssertHasSetter(focusTrigger, "FocusLine", "Visibility", "Visible");
        var disabled = triggers.Last();
        Assert.Equal("IsEnabled", disabled.Attribute("Property")?.Value);
        AssertHasSetter(disabled, "FocusLine", "Visibility", "Collapsed");

        AssertLocalButtonStyle(styles, "SettingsStandardButton", "PulseStandardButton");
        AssertLocalButtonStyle(styles, "SettingsPrimaryButton", "PulsePrimaryButton");
        AssertLocalButtonStyle(styles, "SettingsDangerButton", "PulseDangerButton");
        AssertLocalButtonStyle(styles, "SettingsIconButton", "PulseIconButton");
        AssertLocalButtonStyle(styles, "SettingsRowActionButton", "PulseRowActionButton");
        var mini = FindStyle(styles, "SettingsMiniButton");
        Assert.Equal("{StaticResource SettingsStandardButton}", mini.Attribute("BasedOn")?.Value);
        Assert.Contains(
            mini.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "FocusVisualStyle"
                && setter.Attribute("Value")?.Value == "{x:Null}");
    }

    [Fact]
    public void SettingsDialogAppliesLocalButtonStylesToEveryButton()
    {
        var document = LoadSettingsDialog();
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["CloseButton"] = "SettingsIconButton",
            ["MoveUpButton"] = "SettingsRowActionButton",
            ["MoveDownButton"] = "SettingsRowActionButton",
            ["StartupRepairButton"] = "SettingsStartupActionButton",
            ["ResetButton"] = "SettingsStandardButton",
            ["CancelButton"] = "SettingsStandardButton",
            ["ApplyButton"] = "SettingsPrimaryButton",
        };
        foreach (var (name, styleKey) in expected)
        {
            var button = document.Descendants().Single(element => Named(element) == name);
            Assert.Equal($"{{StaticResource {styleKey}}}", button.Attribute("Style")?.Value);
        }

        Assert.All(
            document.Descendants().Where(element => element.Name.LocalName == "Button"),
            button => Assert.StartsWith(
                "{StaticResource Settings",
                button.Attribute("Style")?.Value ?? string.Empty,
                StringComparison.Ordinal));
    }

    [Fact]
    public void SettingsSliderTrackBindsFixedScaleAndEffectiveValue()
    {
        var styles = LoadSettingsStyles();
        var template = StyleTemplate(FindStyle(styles, "SettingsSliderStyle"));
        var track = template.Descendants().Single(element => Named(element) == "PART_Track");

        Assert.Equal("Horizontal", track.Attribute("Orientation")?.Value);
        Assert.Equal(
            "{Binding DataContext.TrackMinimum, RelativeSource={RelativeSource TemplatedParent}, Mode=OneWay}",
            track.Attribute("Minimum")?.Value);
        Assert.Equal(
            "{Binding DataContext.TrackMaximum, RelativeSource={RelativeSource TemplatedParent}, Mode=OneWay}",
            track.Attribute("Maximum")?.Value);
        Assert.Equal(
            "{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=OneWay}",
            track.Attribute("Value")?.Value);
        Assert.Equal(
            "{Binding IsDirectionReversed, RelativeSource={RelativeSource TemplatedParent}, Mode=OneWay}",
            track.Attribute("IsDirectionReversed")?.Value);
        Assert.Contains(
            track.Descendants().Where(element => element.Name.LocalName == "Thumb"),
            thumb => thumb.Attribute("Style")?.Value == "{StaticResource SettingsSliderThumbStyle}");
    }

    [Fact]
    public void SettingsSliderUsesInsetThumbFocusMarkAndKeepsParts()
    {
        var styles = LoadSettingsStyles();
        var thumbStyle = FindStyle(styles, "SettingsSliderThumbStyle");
        Assert.Equal("False", thumbStyle.Elements()
            .Single(element => element.Name.LocalName == "Setter"
                && element.Attribute("Property")?.Value == "Focusable")
            .Attribute("Value")?.Value);
        var focusDot = thumbStyle.Descendants().Single(element => Named(element) == "FocusDot");
        Assert.Equal("False", focusDot.Attribute("IsHitTestVisible")?.Value);
        Assert.Equal("{DynamicResource Brush.Text.OnAccent}", focusDot.Attribute("Fill")?.Value);
        var focusTrigger = thumbStyle.Descendants()
            .Single(element => element.Name.LocalName == "MultiDataTrigger");
        AssertCondition(
            focusTrigger,
            "{Binding IsKeyboardFocused, RelativeSource={RelativeSource AncestorType={x:Type Slider}}}",
            "True");
        AssertCondition(
            focusTrigger,
            "{Binding Path=(local:SettingsFocusCues.ShowCues), RelativeSource={RelativeSource AncestorType={x:Type Slider}}}",
            "True");
        AssertCondition(
            focusTrigger,
            "{Binding IsEnabled, RelativeSource={RelativeSource AncestorType={x:Type Slider}}}",
            "True");
        AssertHasSetter(focusTrigger, "FocusDot", "Visibility", "Visible");
        var hover = thumbStyle.Descendants()
            .Single(element => element.Name.LocalName == "Trigger"
                && element.Attribute("Property")?.Value == "IsMouseOver");
        Assert.DoesNotContain(
            hover.Descendants().Where(element => element.Name.LocalName == "Setter"),
            setter => (setter.Attribute("Value")?.Value ?? string.Empty)
                .Contains("Brush.Border.Focus", StringComparison.Ordinal));

        var sliderStyle = FindStyle(styles, "SettingsSliderStyle");
        var template = StyleTemplate(sliderStyle);
        Assert.DoesNotContain(template.Descendants(), element => Named(element) == "FocusRing");
        Assert.Contains(template.Descendants(), element => Named(element) == "PART_Track");
        Assert.Equal(2, template.Descendants()
            .Count(element => element.Name.LocalName == "RepeatButton"));
        Assert.Contains(
            template.Descendants(),
            element => element.Attribute("Command")?.Value == "{x:Static Slider.DecreaseLarge}");
        Assert.Contains(
            template.Descendants(),
            element => element.Attribute("Command")?.Value == "{x:Static Slider.IncreaseLarge}");
    }

    [Fact]
    public void FooterShowsNeutralPendingChangesLabelWithoutTheOldDot()
    {
        var document = LoadSettingsDialog();
        var reset = document.Descendants().Single(element => Named(element) == "ResetButton");
        var footer = reset.Ancestors().First(element =>
            element.Name.LocalName == "Border" && element.Attribute("Grid.Row")?.Value == "2");
        var pending = AssertFooterGeometryAndLabel(document, footer);
        Assert.Equal("Restore defaults", reset.Attribute("Content")?.Value);
        Assert.Equal("Restore default settings", reset.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal(
            "Restore defaults: account order reset, notifications off; resource 90 / 85; quota 10 / 15; Start with Windows off. Apply removes saved overrides where available.",
            ToolTipContent(reset));
        var actions = AssertFooterActions(document, footer, reset, pending);
        Assert.Equal(
            1,
            document.Descendants().Count(element =>
                element.Attribute("AutomationProperties.LiveSetting")?.Value == "Polite"));
        Assert.Null(pending.Attribute("AutomationProperties.LiveSetting"));
        Assert.Equal("StackPanel", actions.Name.LocalName);
        AssertNoRetiredDotName();
    }

    private static XElement AssertFooterGeometryAndLabel(XDocument document, XElement footer)
    {
        Assert.Equal("56", footer.Attribute("Height")?.Value);
        Assert.Equal("18,0", footer.Attribute("Padding")?.Value);
        Assert.DoesNotContain(footer.Descendants(), element => element.Name.LocalName == "Ellipse");
        Assert.DoesNotContain(
            document.Descendants(),
            element => Named(element) == "Dirty" + "Indicator");

        var footerGrid = footer.Elements().Single(element => element.Name.LocalName == "Grid");
        var columns = footerGrid.Elements()
            .Single(element => element.Name.LocalName == "Grid.ColumnDefinitions")
            .Elements().ToArray();
        Assert.Equal(3, columns.Length);
        Assert.Equal("Auto", columns[0].Attribute("Width")?.Value);
        Assert.Equal("*", columns[1].Attribute("Width")?.Value);
        Assert.Equal("Auto", columns[2].Attribute("Width")?.Value);

        var pending = document.Descendants().Single(element => Named(element) == "PendingChangesText");
        Assert.Equal("1", pending.Attribute("Grid.Column")?.Value);
        Assert.Equal("Unsaved changes", pending.Attribute("Text")?.Value);
        Assert.Equal("{StaticResource PulseCaptionText}", pending.Attribute("Style")?.Value);
        Assert.Equal("12", pending.Attribute("FontSize")?.Value);
        Assert.Equal("Normal", pending.Attribute("FontWeight")?.Value);
        Assert.Equal("{DynamicResource Brush.Text.Secondary}", pending.Attribute("Foreground")?.Value);
        Assert.Equal("Right", pending.Attribute("HorizontalAlignment")?.Value);
        Assert.Equal("Center", pending.Attribute("VerticalAlignment")?.Value);
        Assert.Equal("12,0,16,0", pending.Attribute("Margin")?.Value);
        Assert.Equal("NoWrap", pending.Attribute("TextWrapping")?.Value);
        Assert.Equal("CharacterEllipsis", pending.Attribute("TextTrimming")?.Value);
        Assert.Equal("False", pending.Attribute("Focusable")?.Value);
        Assert.Equal("Unsaved changes", ToolTipContent(pending));
        Assert.Equal("Unsaved changes", pending.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal(
            "{Binding IsDirty, Converter={StaticResource BooleanToVisibilityConverter}}",
            pending.Attribute("Visibility")?.Value);
        return pending;
    }

    private static XElement AssertFooterActions(
        XDocument document,
        XElement footer,
        XElement reset,
        XElement pending)
    {
        Assert.Equal("0", reset.Attribute("Grid.Column")?.Value);
        var footerGrid = footer.Elements().Single(element => element.Name.LocalName == "Grid");
        var actions = footerGrid.Elements().Single(element => element.Name.LocalName == "StackPanel");
        Assert.Equal("2", actions.Attribute("Grid.Column")?.Value);
        Assert.NotNull(pending);

        var apply = actions.Elements().Single(element => Named(element) == "ApplyButton");
        Assert.Equal("{StaticResource SettingsPrimaryButton}", apply.Attribute("Style")?.Value);
        Assert.Equal("Apply", apply.Attribute("Content")?.Value);
        Assert.Equal("{Binding CanApply}", apply.Attribute("IsEnabled")?.Value);
        Assert.Equal(
            "{Binding PlacementTarget.DataContext.ApplyTooltip, RelativeSource={RelativeSource Self}}",
            ToolTipContent(apply));
        Assert.Equal("True", apply.Attribute("ToolTipService.ShowOnDisabled")?.Value);
        Assert.Equal("Apply settings", apply.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal("{Binding ApplyTooltip}", apply.Attribute("AutomationProperties.HelpText")?.Value);
        var cancel = actions.Elements().Single(element => Named(element) == "CancelButton");
        Assert.Equal("{StaticResource SettingsStandardButton}", cancel.Attribute("Style")?.Value);
        Assert.Equal("Cancel", cancel.Attribute("Content")?.Value);
        Assert.Equal("0,0,8,0", cancel.Attribute("Margin")?.Value);
        Assert.Equal(
            "Discard unsaved changes and close Settings without asking.",
            ToolTipContent(cancel));
        Assert.Equal(
            "Discard unsaved changes and close Settings without asking.",
            cancel.Attribute("AutomationProperties.HelpText")?.Value);
        Assert.Equal(
            "Cancel and close Settings without asking",
            cancel.Attribute("AutomationProperties.Name")?.Value);
        Assert.Equal("CancelButton", Named(cancel));
        Assert.Equal("ApplyButton", Named(apply));
        Assert.Equal(2, document.Descendants().Count(element => element.Name.LocalName == "Button"
            && (Named(element) == "CancelButton" || Named(element) == "ApplyButton")));
        return actions;
    }

    private static void AssertNoRetiredDotName()
    {
        var retired = "Dirty" + "Indicator";
        foreach (var file in TrackedFiles.All().Where(path =>
                     path.EndsWith(".cs", StringComparison.Ordinal) ||
                     path.EndsWith(".xaml", StringComparison.Ordinal) ||
                     path.EndsWith(".md", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain(retired, TrackedFiles.ReadText(file), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AccountRowUsesInsetMarkerOnlyForItsOwnKeyboardFocus()
    {
        var document = LoadSettingsDialog();
        var row = document.Descendants().Single(element => Named(element) == "AccountRow");
        Assert.Equal("True", row.Attribute("Focusable")?.Value);
        Assert.Equal("False", row.Attribute("KeyboardNavigation.IsTabStop")?.Value);
        var marker = row.Descendants().Single(element => Named(element) == "AccountRowFocusMarker");
        Assert.Equal("False", marker.Attribute("IsHitTestVisible")?.Value);
        Assert.Equal("{DynamicResource Brush.Border.Focus}", marker.Attribute("Fill")?.Value);
        Assert.DoesNotContain("-", marker.Attribute("Margin")?.Value ?? string.Empty, StringComparison.Ordinal);
        var trigger = marker.Descendants()
            .Single(element => element.Name.LocalName == "MultiDataTrigger");
        AssertCondition(
            trigger,
            "{Binding IsKeyboardFocused, RelativeSource={RelativeSource AncestorType={x:Type Border}}}",
            "True");
        AssertCondition(
            trigger,
            "{Binding Path=(local:SettingsFocusCues.ShowCues), RelativeSource={RelativeSource AncestorType={x:Type Border}}}",
            "True");
        AssertCondition(
            trigger,
            "{Binding IsEnabled, RelativeSource={RelativeSource AncestorType={x:Type Border}}}",
            "True");
        AssertHasSetter(trigger, null, "Visibility", "Visible");

        var rowStyle = FindStyle(LoadSettingsStyles(), "SettingsAccountRow");
        Assert.DoesNotContain(
            rowStyle.Descendants().Where(element => element.Name.LocalName == "Trigger"),
            element => element.Attribute("Property")?.Value == "IsKeyboardFocused");
        Assert.DoesNotContain(
            "IsKeyboardFocusWithin, RelativeSource={RelativeSource AncestorType={x:Type Border}}",
            TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialog.xaml"),
            StringComparison.Ordinal);
    }

    private static void AssertThresholdStyle(XElement style)
    {
        Assert.Contains(
            style.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "FocusVisualStyle"
                && setter.Attribute("Value")?.Value == "{x:Null}");
        Assert.DoesNotContain(
            style.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "Width");
        Assert.Contains(
            style.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "Height"
                && setter.Attribute("Value")?.Value == "26");
        Assert.Contains(
            style.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "MinHeight"
                && setter.Attribute("Value")?.Value == "26");
        var invalid = style.Elements()
            .Single(element => element.Name.LocalName == "Style.Triggers")
            .Elements().Single(element => element.Name.LocalName == "DataTrigger");
        Assert.Equal("{Binding IsInvalid}", invalid.Attribute("Binding")?.Value);
        AssertHasSetter(invalid, null, "BorderBrush", "{DynamicResource Brush.Status.Caution.Fill}");
        AssertHasSetter(invalid, null, "Background", "{DynamicResource Brush.Status.Caution.Background}");
        AssertHasSetter(invalid, null, "Foreground", "{DynamicResource Brush.Status.Caution.Foreground}");
    }

    private static XElement AssertThresholdChrome(XElement template)
    {
        var border = Assert.Single(template.Descendants()
, element => element.Name.LocalName == "Border");
        Assert.Equal("Chrome", Named(border));
        Assert.Equal("{StaticResource Radius.Control}", border.Attribute("CornerRadius")?.Value);
        Assert.Equal("{TemplateBinding Background}", border.Attribute("Background")?.Value);
        Assert.Equal("{TemplateBinding BorderBrush}", border.Attribute("BorderBrush")?.Value);
        Assert.Equal("{TemplateBinding BorderThickness}", border.Attribute("BorderThickness")?.Value);
        Assert.DoesNotContain(
            template.Descendants(),
            element => element.Name.LocalName == "StackPanel");

        var grid = border.Elements().Single(element => element.Name.LocalName == "Grid");
        var columns = grid.Elements()
            .Single(element => element.Name.LocalName == "Grid.ColumnDefinitions")
            .Elements().ToArray();
        Assert.Equal(2, columns.Length);
        Assert.Equal("*", columns[0].Attribute("Width")?.Value);
        var minWidth = int.Parse(columns[0].Attribute("MinWidth")?.Value ?? "0", CultureInfo.InvariantCulture);
        Assert.InRange(minWidth, 34, 40);
        Assert.Equal("Auto", columns[1].Attribute("Width")?.Value);

        var host = grid.Elements().Single(element => Named(element) == "PART_ContentHost");
        Assert.Equal("ScrollViewer", host.Name.LocalName);
        Assert.Equal("0", host.Attribute("Grid.Column")?.Value);
        Assert.Equal("False", host.Attribute("Focusable")?.Value);
        Assert.Equal("Hidden", host.Attribute("HorizontalScrollBarVisibility")?.Value);
        Assert.Equal("Hidden", host.Attribute("VerticalScrollBarVisibility")?.Value);
        Assert.Empty(host.Elements());
        return border;
    }

    private static void AssertThresholdSuffix(XElement chrome, XElement template)
    {
        var grid = chrome.Elements().Single(element => element.Name.LocalName == "Grid");
        var suffix = grid.Elements().Single(element => Named(element) == "UnitSuffix");
        Assert.Equal("TextBlock", suffix.Name.LocalName);
        Assert.Equal("1", suffix.Attribute("Grid.Column")?.Value);
        Assert.Equal("False", suffix.Attribute("IsHitTestVisible")?.Value);
        Assert.Equal("False", suffix.Attribute("Focusable")?.Value);
        Assert.Null(suffix.Attribute("AutomationProperties.Name"));
        var suffixStyle = suffix.Elements()
            .Single(element => element.Name.LocalName == "TextBlock.Style")
            .Elements().Single(element => element.Name.LocalName == "Style");
        var setters = suffixStyle.Elements()
            .Where(element => element.Name.LocalName == "Setter")
            .ToArray();
        Assert.Contains(setters, setter => setter.Attribute("Property")?.Value == "Text"
            && setter.Attribute("Value")?.Value == "%");
        var triggers = suffixStyle.Elements()
            .Single(element => element.Name.LocalName == "Style.Triggers")
            .Elements().Where(element => element.Name.LocalName == "DataTrigger").ToArray();
        var kindTriggers = triggers
            .Where(trigger => trigger.Attribute("Binding")?.Value == "{Binding Kind}")
            .ToArray();
        Assert.Equal(2, kindTriggers.Length);
        foreach (var kind in new[] { "QuotaLow", "QuotaClear" })
        {
            var trigger = Assert.Single(kindTriggers, candidate =>
                candidate.Attribute("Value")?.Value == kind);
            Assert.Contains(
                trigger.Elements().Where(element => element.Name.LocalName == "Setter"),
                setter => setter.Attribute("Property")?.Value == "Text"
                    && setter.Attribute("Value")?.Value == "% left");
        }

        Assert.DoesNotContain(
            triggers,
            trigger => (trigger.Attribute("Binding")?.Value ?? string.Empty)
                .Contains("RawText", StringComparison.Ordinal));
        Assert.DoesNotContain(
            template.Descendants().Where(element => element.Name.LocalName == "Setter"),
            setter => (setter.Attribute("Property")?.Value ?? string.Empty)
                == "Text" && setter.Attribute("TargetName")?.Value == "PART_ContentHost");
    }

    private static void AssertThresholdFocus(XElement template, XElement chrome)
    {
        var templateRoot = template.Elements().First(element => element.Name.LocalName == "Grid");
        var baseline = templateRoot.Elements().Single(element => Named(element) == "FocusBaseline");
        Assert.Equal("False", baseline.Attribute("IsHitTestVisible")?.Value);
        Assert.Equal("Collapsed", baseline.Attribute("Visibility")?.Value);
        Assert.Equal("{DynamicResource Brush.Border.Focus}", baseline.Attribute("Fill")?.Value);
        Assert.DoesNotContain("-", baseline.Attribute("Margin")?.Value ?? string.Empty, StringComparison.Ordinal);

        var triggers = template.Elements()
            .Single(element => element.Name.LocalName == "ControlTemplate.Triggers")
            .Elements().ToArray();
        var baselineTrigger = triggers.Single(trigger =>
            trigger.Name.LocalName == "MultiDataTrigger"
            && HasSetter(trigger, "FocusBaseline", "Visibility", "Visible"));
        AssertCondition(
            baselineTrigger,
            "{Binding IsKeyboardFocused, RelativeSource={RelativeSource Self}}",
            "True");
        AssertCondition(
            baselineTrigger,
            "{Binding Path=(local:SettingsFocusCues.ShowCues), RelativeSource={RelativeSource Self}}",
            "True");
        AssertCondition(
            baselineTrigger,
            "{Binding IsEnabled, RelativeSource={RelativeSource Self}}",
            "True");
        Assert.DoesNotContain(
            baselineTrigger.Descendants().Where(element => element.Name.LocalName == "Condition"),
            condition => (condition.Attribute("Binding")?.Value ?? string.Empty)
                .Contains("IsInvalid", StringComparison.Ordinal));

        var chromeFocusTrigger = triggers.Single(trigger =>
            trigger.Name.LocalName == "MultiDataTrigger"
            && HasSetter(trigger, "Chrome", "BorderBrush", "{DynamicResource Brush.Border.Focus}"));
        AssertCondition(
            chromeFocusTrigger,
            "{Binding IsKeyboardFocused, RelativeSource={RelativeSource Self}}",
            "True");
        AssertCondition(
            chromeFocusTrigger,
            "{Binding Path=(local:SettingsFocusCues.ShowCues), RelativeSource={RelativeSource Self}}",
            "True");
        AssertCondition(chromeFocusTrigger, "{Binding IsInvalid}", "False");
        AssertCondition(
            chromeFocusTrigger,
            "{Binding IsEnabled, RelativeSource={RelativeSource Self}}",
            "True");
        var hoverTrigger = triggers.Single(trigger =>
            trigger.Name.LocalName == "MultiDataTrigger"
            && HasSetter(trigger, "Chrome", "Background", "{DynamicResource Brush.Surface.CardHover}"));
        AssertCondition(
            hoverTrigger,
            "{Binding IsMouseOver, RelativeSource={RelativeSource Self}}",
            "True");
        AssertCondition(hoverTrigger, "{Binding IsInvalid}", "False");
        AssertCondition(
            hoverTrigger,
            "{Binding IsEnabled, RelativeSource={RelativeSource Self}}",
            "True");

        var disabled = triggers.Last();
        Assert.Equal("Trigger", disabled.Name.LocalName);
        Assert.Equal("IsEnabled", disabled.Attribute("Property")?.Value);
        AssertHasSetter(disabled, "Chrome", "Background", "{DynamicResource Brush.Surface.SubtleFill}");
        AssertHasSetter(disabled, "Chrome", "BorderBrush", "{DynamicResource Brush.Border.Hairline}");
        AssertHasSetter(disabled, "FocusBaseline", "Visibility", "Collapsed");
        Assert.Equal("{TemplateBinding Background}", chrome.Attribute("Background")?.Value);
    }

    private static void AssertThresholdRow(XDocument document, string textBoxName)
    {
        var textBox = document.Descendants().Single(element => Named(element) == textBoxName);
        Assert.Null(textBox.Attribute("Width"));
        Assert.Contains("RawText", textBox.Attribute("Text")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("AccessibleName", textBox.Attribute("AutomationProperties.Name")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains("HelpText", textBox.Attribute("AutomationProperties.HelpText")?.Value ?? string.Empty, StringComparison.Ordinal);

        var editor = textBox.Parent;
        Assert.NotNull(editor);
        Assert.Equal("StackPanel", editor.Name.LocalName);
        Assert.Equal("1", editor.Attribute("Grid.Column")?.Value);
        Assert.Contains("6,0,0,0", editor.Attribute("Margin")?.Value ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain(
            editor.Descendants(),
            element => element.Name.LocalName == "TextBlock");
        Assert.Contains(
            editor.Elements(),
            element => element.Name.LocalName == "Path"
                && element.Attribute("Visibility")?.Value
                    == "{Binding IsInvalid, Converter={StaticResource BooleanToVisibilityConverter}}");

        var row = editor.Parent;
        Assert.NotNull(row);
        Assert.Equal("Grid", row.Name.LocalName);
        var columns = row.Elements()
            .Single(element => element.Name.LocalName == "Grid.ColumnDefinitions")
            .Elements().ToArray();
        Assert.Equal(2, columns.Length);
        Assert.Equal("*", columns[0].Attribute("Width")?.Value);
        Assert.Equal("Auto", columns[1].Attribute("Width")?.Value);
        var label = row.Elements().Single(element => element.Name.LocalName == "TextBlock");
        Assert.Equal("0", label.Attribute("Grid.Column")?.Value);
        Assert.Equal(
            "{Binding PlacementTarget.DataContext.TooltipText, RelativeSource={RelativeSource Self}}",
            ToolTipContent(label));
    }

    private static IEnumerable<XElement> FocusCueTriggers(XDocument document) =>
        document.Descendants()
            .Where(element => element.Name.LocalName == "MultiDataTrigger")
            .Where(trigger => trigger.Descendants().Any(condition =>
                (condition.Attribute("Binding")?.Value ?? string.Empty)
                    .Contains("IsKeyboardFocused", StringComparison.Ordinal)));

    private static int CountFocusCueTriggers(XDocument document) =>
        FocusCueTriggers(document).Count();

    private static void AssertConditionContains(XElement trigger, string propertyName) =>
        Assert.Contains(
            trigger.Descendants().Where(element => element.Name.LocalName == "Condition"),
            condition => (condition.Attribute("Binding")?.Value ?? string.Empty)
                .Contains(propertyName, StringComparison.Ordinal)
                && condition.Attribute("Value")?.Value == "True");

    private static void AssertNoTemplatedParentTriggerBindings(XDocument document)
    {
        foreach (var triggers in document.Descendants()
                     .Where(element => element.Name.LocalName == "ControlTemplate.Triggers"))
        {
            Assert.DoesNotContain(
                triggers.Descendants(),
                element => (element.Attribute("Binding")?.Value ?? string.Empty)
                    .Contains("TemplatedParent", StringComparison.Ordinal));
        }
    }

    private static void AssertPointerHoverUsesNoFocusBrush(XDocument styles)
    {
        var hoverTriggers = styles.Descendants().Where(element =>
            (element.Name.LocalName == "Trigger"
                && element.Attribute("Property")?.Value == "IsMouseOver") ||
            (element.Name.LocalName == "MultiTrigger"
                && element.Descendants().Any(condition =>
                    condition.Name.LocalName == "Condition"
                    && condition.Attribute("Property")?.Value == "IsMouseOver")) ||
            (element.Name.LocalName == "MultiDataTrigger"
                && element.Descendants().Any(condition =>
                    condition.Name.LocalName == "Condition"
                    && (condition.Attribute("Binding")?.Value ?? string.Empty)
                        .Contains("IsMouseOver", StringComparison.Ordinal))));
        foreach (var hover in hoverTriggers)
        {
            Assert.DoesNotContain(
                hover.Descendants().Where(element => element.Name.LocalName == "Setter"),
                setter => (setter.Attribute("Value")?.Value ?? string.Empty)
                    .Contains("Brush.Border.Focus", StringComparison.Ordinal));
        }
    }

    private static void AssertSwitchBoundsAndThumb(XElement style, XElement root)
    {
        Assert.Equal("38", root.Attribute("Width")?.Value);
        Assert.Equal("20", root.Attribute("Height")?.Value);
        Assert.Equal("Transparent", root.Attribute("Background")?.Value);
        var track = root.Elements().Single(element => Named(element) == "Track");
        Assert.Equal("1", track.Attribute("BorderThickness")?.Value);
        var thumb = root.Descendants().Single(element => Named(element) == "Thumb");
        Assert.Equal("14", thumb.Attribute("Width")?.Value);
        Assert.Equal("14", thumb.Attribute("Height")?.Value);
        Assert.Equal("Left", thumb.Attribute("HorizontalAlignment")?.Value);
        Assert.Equal("3,0,0,0", thumb.Attribute("Margin")?.Value);
        var transform = thumb.Elements()
            .Single(element => element.Name.LocalName == "Border.RenderTransform")
            .Elements().Single(element => element.Name.LocalName == "TranslateTransform");
        Assert.Equal("0", transform.Attribute("X")?.Value);
    }

    private static void AssertSwitchVisualStates(XElement root)
    {
        var manager = root.Elements()
            .Single(element => element.Name.LocalName == "VisualStateManager.CustomVisualStateManager");
        Assert.Equal("SettingsSwitchVisualStateManager", manager.Elements().Single().Name.LocalName);

        var group = root.Descendants()
            .Single(element => element.Name.LocalName == "VisualStateGroup");
        Assert.Equal("CheckStates", Named(group));
        var states = group.Elements()
            .Where(element => element.Name.LocalName == "VisualState")
            .ToArray();
        Assert.Equal(2, states.Length);
        Assert.Equal("16", StateEndpoint(states, "Checked"));
        Assert.Equal("0", StateEndpoint(states, "Unchecked"));
        Assert.All(
            states,
            state => AssertSwitchAnimation(
                state.Descendants().Single(element => element.Name.LocalName == "DoubleAnimation")));

        var transitions = group.Descendants()
            .Where(element => element.Name.LocalName == "VisualTransition")
            .ToArray();
        Assert.Equal(2, transitions.Length);
        Assert.All(transitions, AssertSwitchTransition);
        Assert.Contains(
            transitions,
            transition => transition.Attribute("From")?.Value == "Checked"
                && transition.Attribute("To")?.Value == "Unchecked");
        Assert.Contains(
            transitions,
            transition => transition.Attribute("From")?.Value == "Unchecked"
                && transition.Attribute("To")?.Value == "Checked");
    }

    private static string StateEndpoint(IEnumerable<XElement> states, string stateName)
    {
        var state = states.Single(element => Named(element) == stateName);
        return state.Descendants()
            .Single(element => element.Name.LocalName == "DoubleAnimation")
            .Attribute("To")?.Value ?? string.Empty;
    }

    private static void AssertSwitchAnimation(XElement animation)
    {
        Assert.Equal("Thumb", animation.Attribute("Storyboard.TargetName")?.Value);
        Assert.Equal(
            "(UIElement.RenderTransform).(TranslateTransform.X)",
            animation.Attribute("Storyboard.TargetProperty")?.Value);
        Assert.Null(animation.Attribute("From"));
        var duration = animation.Attribute("Duration")?.Value ?? string.Empty;
        Assert.True(
            TimeSpan.TryParse(duration, CultureInfo.InvariantCulture, out var parsed) && parsed == TimeSpan.Zero,
            $"Switch endpoint animation duration must be zero, but was {duration}.");
    }

    private static void AssertSwitchTransition(XElement transition)
    {
        Assert.False(string.IsNullOrEmpty(transition.Attribute("From")?.Value));
        Assert.False(string.IsNullOrEmpty(transition.Attribute("To")?.Value));
        var generated = transition.Attribute("GeneratedDuration")?.Value ?? string.Empty;
        Assert.True(
            TimeSpan.TryParse(generated, CultureInfo.InvariantCulture, out var duration) && duration > TimeSpan.Zero,
            $"Switch transition duration must be positive, but was {generated}.");
        var easing = transition.Descendants()
            .Single(element => element.Name.LocalName == "QuadraticEase");
        Assert.Equal("EaseOut", easing.Attribute("EasingMode")?.Value);
    }

    private static void AssertSwitchTriggers(XElement template, XElement root)
    {
        AssertSwitchStoryboardsAndLayout(template);
        var triggers = template.Elements()
            .Single(element => element.Name.LocalName == "ControlTemplate.Triggers")
            .Elements().ToArray();
        AssertSwitchCheckedAndDisabled(triggers);
        AssertSwitchKeyboardFocus(triggers);
        Assert.NotNull(root);
    }

    private static void AssertSwitchStoryboardsAndLayout(XElement template)
    {
        Assert.DoesNotContain(
            template.Descendants(),
            element => element.Name.LocalName == "EventTrigger");
        var storyboards = template.Descendants()
            .Where(element => element.Name.LocalName == "Storyboard");
        Assert.All(
            storyboards.SelectMany(storyboard => storyboard.Descendants()),
            element => Assert.Equal(
                "(UIElement.RenderTransform).(TranslateTransform.X)",
                element.Attribute("Storyboard.TargetProperty")?.Value));
        Assert.DoesNotContain(
            template.Descendants().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("TargetName")?.Value == "Thumb"
                && (setter.Attribute("Property")?.Value ?? string.Empty)
                is "HorizontalAlignment" or "Margin" or "Width" or "Height" or "IsChecked");
    }

    private static void AssertSwitchCheckedAndDisabled(XElement[] triggers)
    {
        var checkedTrigger = triggers.Single(trigger =>
            trigger.Name.LocalName == "Trigger"
            && trigger.Attribute("Property")?.Value == "IsChecked"
            && trigger.Attribute("Value")?.Value == "True");
        AssertHasSetter(checkedTrigger, "Thumb", "Background", "{DynamicResource Brush.Text.OnAccent}");

        var disabled = triggers.Last();
        Assert.Equal("Trigger", disabled.Name.LocalName);
        Assert.Equal("IsEnabled", disabled.Attribute("Property")?.Value);
        Assert.Equal("False", disabled.Attribute("Value")?.Value);
        AssertHasSetter(disabled, "Thumb", "Background", "{DynamicResource Brush.Surface.Card}");
    }

    private static void AssertSwitchKeyboardFocus(XElement[] triggers)
    {
        var focusTrigger = triggers.Single(trigger =>
            trigger.Name.LocalName == "MultiDataTrigger"
            && HasCondition(
                trigger,
                "{Binding IsKeyboardFocused, RelativeSource={RelativeSource Self}}",
                "True"));
        AssertCondition(
            focusTrigger,
            "{Binding Path=(local:SettingsFocusCues.ShowCues), RelativeSource={RelativeSource Self}}",
            "True");
        AssertCondition(
            focusTrigger,
            "{Binding IsEnabled, RelativeSource={RelativeSource Self}}",
            "True");
        AssertHasSetter(focusTrigger, "FocusIndicator", "Visibility", "Visible");
    }

    private static bool HasCondition(XElement trigger, string binding, string value) =>
        trigger.Descendants()
            .Where(element => element.Name.LocalName == "Condition")
            .Any(condition => condition.Attribute("Binding")?.Value == binding
                && condition.Attribute("Value")?.Value == value);

    private static void AssertCondition(XElement trigger, string binding, string value) =>
        Assert.True(
            HasCondition(trigger, binding, value),
            $"Expected condition {binding} == {value} in {trigger.Name.LocalName}.");

    private static bool HasSetter(XElement scope, string? targetName, string property, string value) =>
        scope.Descendants()
            .Where(element => element.Name.LocalName == "Setter")
            .Any(setter => setter.Attribute("TargetName")?.Value == targetName
                && setter.Attribute("Property")?.Value == property
                && setter.Attribute("Value")?.Value == value);

    private static void AssertHasSetter(
        XElement scope,
        string? targetName,
        string property,
        string value)
    {
        Assert.Contains(
            scope.Descendants().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("TargetName")?.Value == targetName
                && setter.Attribute("Property")?.Value == property
                && setter.Attribute("Value")?.Value == value);
    }

    private static void AssertLocalButtonStyle(XDocument styles, string styleKey, string sharedKey)
    {
        var style = FindStyle(styles, styleKey);
        Assert.Equal($"{{StaticResource {sharedKey}}}", style.Attribute("BasedOn")?.Value);
        Assert.Contains(
            style.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "Template"
                && setter.Attribute("Value")?.Value == "{StaticResource SettingsButtonTemplate}");
        Assert.Contains(
            style.Elements().Where(element => element.Name.LocalName == "Setter"),
            setter => setter.Attribute("Property")?.Value == "FocusVisualStyle"
                && setter.Attribute("Value")?.Value == "{x:Null}");
    }

    private static void AssertSwitchFocusIndicator(XElement root)
    {
        var focusIndicator = root.Elements()
            .Single(element => Named(element) == "FocusIndicator");
        Assert.Equal("False", focusIndicator.Attribute("IsHitTestVisible")?.Value);
        Assert.Equal("Collapsed", focusIndicator.Attribute("Visibility")?.Value);
        Assert.DoesNotContain(
            "-",
            focusIndicator.Attribute("Margin")?.Value ?? string.Empty,
            StringComparison.Ordinal);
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
        Assert.Equal("{Binding RawText, Mode=OneWay}", textBox.Attribute("Text")?.Value);
        Assert.Equal("{Binding SliderValue, Mode=OneWay}", slider.Attribute("Value")?.Value);
        Assert.Equal("{Binding Minimum, Mode=OneWay}", slider.Attribute("Minimum")?.Value);
        Assert.Equal("{Binding Maximum, Mode=OneWay}", slider.Attribute("Maximum")?.Value);
    }

    private static string? NearestThresholdDataContext(XElement element) =>
        element.AncestorsAndSelf()
            .Select(ancestor => ancestor.Attribute("DataContext")?.Value)
            .FirstOrDefault(value => !string.IsNullOrEmpty(value));

    private static void AssertToggleBinding(
        XDocument document,
        string toggleName,
        string expectedBinding)
    {
        var toggle = document.Descendants().Single(element => Named(element) == toggleName);
        Assert.Equal(expectedBinding, toggle.Attribute("IsChecked")?.Value);
    }

    private static string? ToolTipContent(XElement owner) =>
        owner.Elements()
            .FirstOrDefault(element => element.Name.LocalName.EndsWith(".ToolTip", StringComparison.Ordinal))
            ?.Elements()
            .SingleOrDefault(element => element.Name.LocalName == "ToolTip")
            ?.Attribute("Content")
            ?.Value;

    private static XDocument LoadSettingsDialog() =>
        XDocument.Parse(TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsDialog.xaml"));

    private static XDocument LoadSettingsStyles() =>
        XDocument.Parse(TrackedFiles.ReadText("src/BaboJUPulse/Tray/SettingsStyles.xaml"));

    private static XElement StyleTemplate(XElement style) =>
        style.Elements()
            .Single(element => element.Name.LocalName == "Setter"
                && element.Attribute("Property")?.Value == "Template")
            .Elements().Single(element => element.Name.LocalName == "Setter.Value")
            .Elements().Single(element => element.Name.LocalName == "ControlTemplate");

    private static IEnumerable<string> StaticResourceKeys(string attributeValue)
    {
        foreach (Match match in Regex.Matches(attributeValue, @"\{StaticResource\s+([^}\s]+)\}"))
        {
            yield return match.Groups[1].Value;
        }
    }

    private static XElement FindStyle(XDocument document, string key) =>
        document.Descendants().Single(element =>
            element.Name.LocalName == "Style"
            && element.Attribute(XName.Get("Key", XamlNamespace))?.Value == key);

    private static string Compact(string text) =>
        string.Concat(text.Where(character => !char.IsWhiteSpace(character)));

    private static string? Named(XElement element) =>
        element.Attribute(XName.Get("Name", XamlNamespace))?.Value;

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

    private static string MethodBody(string source, string methodName) =>
        SettingsContractSyntax.MethodBody(source, methodName);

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
