namespace BaboJUPulse.Core.Presentation.Dialogs;

public enum FocusCueInput
{
    PointerDown,
    KeyboardNavigation,
    KeyboardEditing,
    ModifierOnly,
}

/// <summary>
/// Pointer input hides the cues until keyboard navigation or activation. Editing and modifier keys
/// change nothing.
/// </summary>
public sealed class FocusCueModality
{
    public bool IsKeyboardMode { get; private set; }

    public bool ShowCues(bool highContrast) => IsKeyboardMode || highContrast;

    public bool Apply(FocusCueInput input)
    {
        return input switch
        {
            FocusCueInput.PointerDown => SetKeyboardMode(false),
            FocusCueInput.KeyboardNavigation => SetKeyboardMode(true),
            FocusCueInput.KeyboardEditing => false,
            FocusCueInput.ModifierOnly => false,
            _ => false,
        };
    }

    public bool ResetForProgrammaticFocus() => SetKeyboardMode(false);

    private bool SetKeyboardMode(bool keyboardMode)
    {
        if (IsKeyboardMode == keyboardMode)
        {
            return false;
        }

        IsKeyboardMode = keyboardMode;
        return true;
    }
}
