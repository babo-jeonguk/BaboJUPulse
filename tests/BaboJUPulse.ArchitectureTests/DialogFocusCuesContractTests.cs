namespace BaboJUPulse.ArchitectureTests;

[Trait("Category", "RepositoryPolicy")]
public sealed class DialogFocusCuesContractTests
{
    [Fact]
    public void SettingsDialogInstallsFocusCuesBeforeViewAndSuppressesInitialProgrammaticFocus()
    {
        var dialogSource = TrackedFiles.ReadText("src/BaboJUPulse/Tray/Settings/SettingsDialog.xaml.cs");
        var initialize = dialogSource.IndexOf("InitializeComponent();", StringComparison.Ordinal);
        var attach = dialogSource.IndexOf("DialogFocusCues.Attach(this);", StringComparison.Ordinal);
        var view = dialogSource.IndexOf("new SettingsDialogView(", StringComparison.Ordinal);
        Assert.True(initialize >= 0);
        Assert.True(attach > initialize, "Focus cues must attach after InitializeComponent.");
        Assert.True(view > attach, "Focus cues must attach before creating SettingsDialogView.");
        Assert.Equal(1, CountOccurrences(dialogSource, "DialogFocusCues.Attach(this);"));

        var viewSource = TrackedFiles.ReadText("src/BaboJUPulse/Tray/Settings/SettingsDialogView.cs");
        var loaded = SettingsContractSyntax.MethodBody(viewSource, "OnLoaded");
        var suppress = loaded.IndexOf(
            "DialogFocusCues.SuppressForProgrammaticFocus(_dialog);",
            StringComparison.Ordinal);
        var focusInitial = loaded.IndexOf("_account.FocusInitialControl()", StringComparison.Ordinal);
        var focusDefault = loaded.IndexOf("_toggles.FocusDefaultToggle()", StringComparison.Ordinal);
        Assert.True(suppress >= 0, "OnLoaded must suppress unrelated initial programmatic focus.");
        Assert.True(focusInitial > suppress, "Initial focus must follow the programmatic suppression.");
        Assert.True(focusDefault > suppress, "Fallback focus must follow the programmatic suppression.");
    }

    [Fact]
    public void DialogFocusCuesAreWindowOwnedAndNeverStealInput()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SharedUi/DialogFocusCues.cs");
        var compact = Compact(source);

        Assert.Contains("ShowCuesProperty", compact, StringComparison.Ordinal);
        Assert.Contains("FrameworkPropertyMetadataOptions.Inherits", compact, StringComparison.Ordinal);
        Assert.Contains("SetResourceReference(HighContrastProperty,SystemParameters.HighContrastKey)", compact, StringComparison.Ordinal);
        Assert.Contains("SetShowCues(_dialog,_modality.ShowCues(highContrast))", compact, StringComparison.Ordinal);
        Assert.Contains("_modality.ResetForProgrammaticFocus()", compact, StringComparison.Ordinal);
        Assert.Contains("PreviewKeyDownEvent,_keyDownHandler,handledEventsToo:true", compact, StringComparison.Ordinal);
        Assert.Contains("PreviewMouseDownEvent,_mouseDownHandler,handledEventsToo:true", compact, StringComparison.Ordinal);
        Assert.Contains("PreviewStylusDownEvent,_stylusDownHandler,handledEventsToo:true", compact, StringComparison.Ordinal);
        Assert.Contains("PreviewTouchDownEvent,_touchDownHandler,handledEventsToo:true", compact, StringComparison.Ordinal);
        Assert.Contains("_dialog.Closed+=OnClosed;", compact, StringComparison.Ordinal);
        Assert.Contains("_dialog.RemoveHandler(UIElement.PreviewKeyDownEvent,_keyDownHandler);", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("Handled", source, StringComparison.Ordinal);
        Assert.DoesNotContain("CaptureMouse", source, StringComparison.Ordinal);
        Assert.DoesNotContain(".Focus(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("StaticPropertyChanged", source, StringComparison.Ordinal);
        Assert.DoesNotContain("DispatcherTimer", source, StringComparison.Ordinal);
        Assert.DoesNotContain("System.Threading.Timer", source, StringComparison.Ordinal);
        Assert.DoesNotContain("static readonly FocusCueModality", source, StringComparison.Ordinal);
    }

    [Fact]
    public void DialogFocusCuesClassifyKeysWithSystemKeyEditingContextAndModifierRules()
    {
        var source = TrackedFiles.ReadText("src/BaboJUPulse/Tray/SharedUi/DialogFocusCues.cs");
        var handler = Compact(SettingsContractSyntax.MethodText(source, "OnPreviewKeyDown"));
        var pointer = Compact(SettingsContractSyntax.MethodText(source, "NotePointerDown"));

        Assert.Contains("varsystemKey=e.Key==Key.System;", handler, StringComparison.Ordinal);
        Assert.Contains("varkey=systemKey?e.SystemKey:e.Key;", handler, StringComparison.Ordinal);
        Assert.Contains("if(IsModifierKey(key))", handler, StringComparison.Ordinal);
        Assert.Contains("FocusCueInput.ModifierOnly", handler, StringComparison.Ordinal);
        Assert.Contains("if(key==Key.Tab)", handler, StringComparison.Ordinal);
        Assert.Contains("FocusCueInput.KeyboardNavigation", handler, StringComparison.Ordinal);
        Assert.Contains("if(IsEditingControl(Keyboard.FocusedElement))", handler, StringComparison.Ordinal);
        Assert.Contains("FocusCueInput.KeyboardEditing", handler, StringComparison.Ordinal);
        Assert.Contains("if(systemKey||IsKeyboardCueKey(key))", handler, StringComparison.Ordinal);
        Assert.True(
            handler.IndexOf("if(key==Key.Tab)", StringComparison.Ordinal) <
            handler.IndexOf("if(IsEditingControl(Keyboard.FocusedElement))", StringComparison.Ordinal),
            "Tab must remain keyboard-visible even inside editors.");
        Assert.True(
            handler.IndexOf("if(IsEditingControl(Keyboard.FocusedElement))", StringComparison.Ordinal) <
            handler.IndexOf("if(systemKey||IsKeyboardCueKey(key))", StringComparison.Ordinal),
            "Editor keys must be classified before navigation keys.");
        Assert.Contains("_modality.Apply(FocusCueInput.PointerDown)", pointer, StringComparison.Ordinal);

        var modifiers = Compact(SettingsContractSyntax.MethodText(source, "IsModifierKey"));
        foreach (var modifier in new[]
                 {
                     "Key.LeftShift",
                     "Key.RightShift",
                     "Key.LeftCtrl",
                     "Key.RightCtrl",
                     "Key.LeftAlt",
                     "Key.RightAlt",
                     "Key.LWin",
                     "Key.RWin",
                 })
        {
            Assert.Contains(modifier, modifiers, StringComparison.Ordinal);
        }

        var cueKeys = Compact(SettingsContractSyntax.MethodText(source, "IsKeyboardCueKey"));
        foreach (var key in new[]
                 {
                     "Key.Left",
                     "Key.Right",
                     "Key.Up",
                     "Key.Down",
                     "Key.Home",
                     "Key.End",
                     "Key.PageUp",
                     "Key.PageDown",
                     "Key.Enter",
                     "Key.Space",
                 })
        {
            Assert.Contains(key, cueKeys, StringComparison.Ordinal);
        }

        var editing = Compact(SettingsContractSyntax.MethodText(source, "IsEditingControl"));
        Assert.Contains("elementisTextBoxBaseorPasswordBox", editing, StringComparison.Ordinal);
        Assert.Contains("FindAncestor<TextBoxBase>(element)", editing, StringComparison.Ordinal);
        Assert.Contains("FindAncestor<PasswordBox>(element)", editing, StringComparison.Ordinal);
    }

    [Fact]
    public void InteractionPathsDoNotOverrideWindowFocusModality()
    {
        foreach (var path in new[]
                 {
                     "src/BaboJUPulse/Tray/Settings/AccountOrderDragController.cs",
                     "src/BaboJUPulse/Tray/Settings/SettingsAccountOrderController.cs",
                     "src/BaboJUPulse/Tray/SharedUi/DialogAnnouncer.cs",
                     "src/BaboJUPulse/Tray/SharedUi/DialogVisualTree.cs",
                     "src/BaboJUPulse/Tray/Settings/SettingsDialogLayoutController.cs",
                     "src/BaboJUPulse/Tray/Settings/SettingsDialogThresholdController.cs",
                     "src/BaboJUPulse/Tray/Settings/SettingsDialogWindowInput.cs",
                 })
        {
            var source = TrackedFiles.ReadText(path);
            Assert.DoesNotContain("DialogFocusCues", source, StringComparison.Ordinal);
            Assert.DoesNotContain("FocusCueInput", source, StringComparison.Ordinal);
            Assert.DoesNotContain("FocusCueModality", source, StringComparison.Ordinal);
        }
    }

    private static string Compact(string text) =>
        string.Concat(text.Where(character => !char.IsWhiteSpace(character)));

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
