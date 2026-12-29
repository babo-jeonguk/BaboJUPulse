using BaboJUPulse.Core.Presentation.Dialogs;

namespace BaboJUPulse.Core.Tests;

public sealed class FocusCueModalityTests
{
    [Fact]
    public void InitialEditorAndModifierOnlyInputStayHiddenOutsideHighContrast()
    {
        var modality = new FocusCueModality();

        Assert.False(modality.IsKeyboardMode);
        Assert.False(modality.ShowCues(highContrast: false));
        Assert.True(modality.ShowCues(highContrast: true));
        Assert.False(modality.Apply(FocusCueInput.KeyboardEditing));
        Assert.False(modality.Apply(FocusCueInput.ModifierOnly));
        Assert.False(modality.ShowCues(highContrast: false));
    }

    [Fact]
    public void PointerAfterTabOnSameControlHidesUntilNextKeyboardNavigation()
    {
        var modality = new FocusCueModality();

        Assert.True(modality.Apply(FocusCueInput.KeyboardNavigation));
        Assert.True(modality.ShowCues(highContrast: false));
        Assert.True(modality.Apply(FocusCueInput.PointerDown));
        Assert.False(modality.ShowCues(highContrast: false));
        Assert.False(modality.Apply(FocusCueInput.PointerDown));
        Assert.True(modality.Apply(FocusCueInput.KeyboardNavigation));
        Assert.True(modality.ShowCues(highContrast: false));
    }

    [Fact]
    public void PointerThenTypingStaysHiddenWhileTabThenTypingKeepsCue()
    {
        var pointerOrigin = new FocusCueModality();
        pointerOrigin.Apply(FocusCueInput.PointerDown);
        Assert.False(pointerOrigin.Apply(FocusCueInput.KeyboardEditing));
        Assert.False(pointerOrigin.ShowCues(highContrast: false));

        var keyboardOrigin = new FocusCueModality();
        keyboardOrigin.Apply(FocusCueInput.KeyboardNavigation);
        Assert.False(keyboardOrigin.Apply(FocusCueInput.KeyboardEditing));
        Assert.True(keyboardOrigin.ShowCues(highContrast: false));
    }

    [Fact]
    public void DeferredKeyboardRestoreFollowedByPointerStaysHidden()
    {
        var modality = new FocusCueModality();
        modality.Apply(FocusCueInput.KeyboardNavigation);
        modality.Apply(FocusCueInput.PointerDown);
        Assert.False(modality.ShowCues(highContrast: false));

        // A deferred focus callback does not carry or restore the earlier keyboard origin.
        Assert.False(modality.Apply(FocusCueInput.KeyboardEditing));
        Assert.False(modality.ShowCues(highContrast: false));
    }

    [Fact]
    public void HighContrastAlwaysShowsWhileTrackingModalityForLiveTransitions()
    {
        var modality = new FocusCueModality();
        Assert.True(modality.ShowCues(highContrast: true));
        modality.Apply(FocusCueInput.PointerDown);
        Assert.False(modality.IsKeyboardMode);
        Assert.True(modality.ShowCues(highContrast: true));

        modality.Apply(FocusCueInput.KeyboardNavigation);
        Assert.True(modality.IsKeyboardMode);
        modality.Apply(FocusCueInput.PointerDown);
        Assert.False(modality.IsKeyboardMode);
        Assert.True(modality.ShowCues(highContrast: true));
        Assert.False(modality.ShowCues(highContrast: false));

        modality.Apply(FocusCueInput.KeyboardNavigation);
        Assert.True(modality.ShowCues(highContrast: false));
        modality.Apply(FocusCueInput.PointerDown);
        Assert.True(modality.ShowCues(highContrast: true));
        Assert.False(modality.ShowCues(highContrast: false));
    }

    [Fact]
    public void TwoWindowsTrackModalityIndependentlyAndProgrammaticFocusSuppresses()
    {
        var first = new FocusCueModality();
        var second = new FocusCueModality();
        first.Apply(FocusCueInput.KeyboardNavigation);
        Assert.True(first.ShowCues(highContrast: false));
        Assert.False(second.ShowCues(highContrast: false));
        second.Apply(FocusCueInput.PointerDown);
        Assert.False(second.ShowCues(highContrast: false));
        Assert.True(first.ShowCues(highContrast: false));

        Assert.True(first.ResetForProgrammaticFocus());
        Assert.False(first.ShowCues(highContrast: false));
        Assert.False(first.ResetForProgrammaticFocus());
    }
}
