using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Core.Tests;

public sealed class TrayPopupDismissalTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OpeningFocusesTheCloseButtonWhetherOrNotShowActivatedThePopup(bool showActivates)
    {
        var window = new FakeTrayPopupWindow();
        var attempts = 0;
        window.ActivationSucceeds = () => ++attempts > 1 || showActivates;

        window.Dismissal.Open();

        Assert.True(window.IsVisible && window.IsActive && window.FocusedCloseButton);
        Assert.Equal(1, window.Activations);
        Assert.True(window.IsGuardRunning);
    }

    [Fact]
    public void OpeningAnAlreadyActivePopupStillAsksForTheForeground()
    {
        var window = FakeTrayPopupWindow.Settled();

        window.Dismissal.Open();
        window.Pump();

        Assert.Equal(1, window.Activations);
        Assert.True(window.IsVisible && window.IsActive);
    }

    [Fact]
    public void FocusNoiseDuringTheOpeningGuardIsRepairedOnce()
    {
        var window = FakeTrayPopupWindow.Opened();
        window.LoseActivation(pointerDown: false);
        window.Pump();
        Assert.True(window.IsVisible);

        window.EndGuard();
        window.Pump();

        Assert.True(window.IsVisible && window.IsActive);
        Assert.Equal(1, window.Activations);
    }

    [Fact]
    public void APopupThatNeverBecomesActiveClosesAfterTwoAttempts()
    {
        var window = new FakeTrayPopupWindow { ActivationSucceeds = () => false };
        window.Dismissal.Open();
        window.EndGuard();
        window.Pump();

        Assert.False(window.IsVisible);
        Assert.Equal(2, window.Activations);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void APointerPressOutsideClosesAtOnce(bool duringGuard, bool manualRead)
    {
        var window = duringGuard ? FakeTrayPopupWindow.Opened() : FakeTrayPopupWindow.Settled();
        window.SetManualRead(manualRead);

        window.LoseActivation(pointerDown: true);

        Assert.False(window.IsVisible);
        Assert.False(window.IsGuardRunning);
        window.Pump();
        window.Dismissal.EndOpeningGuard();
        Assert.False(window.IsVisible);
        Assert.Equal(0, window.Activations);
    }

    [Fact]
    public void LosingFocusElsewhereClosesASettledPopup()
    {
        var window = FakeTrayPopupWindow.Settled();
        window.LoseActivation(pointerDown: false);
        window.Pump();
        Assert.False(window.IsVisible);
        Assert.Equal(0, window.Activations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AManualReadHoldsThePopupUntilItEndsAndNeverTakesFocusBack(bool lostDuringGuard)
    {
        var window = lostDuringGuard ? FakeTrayPopupWindow.Opened() : FakeTrayPopupWindow.Settled();
        window.SetManualRead(true);
        window.LoseActivation(pointerDown: false);
        window.Pump();
        window.EndGuard();
        window.Pump();
        Assert.True(window.IsVisible);

        window.SetManualRead(false);
        window.Pump();

        Assert.False(window.IsVisible);
        Assert.Equal(0, window.Activations);
    }

    [Fact]
    public void AReadThatEndsInsideTheGuardClosesWithoutWaitingForIt()
    {
        var window = new FakeTrayPopupWindow();
        window.DuringShow = () =>
        {
            window.SetManualRead(true);
            window.LoseActivation(pointerDown: false);
        };
        window.Dismissal.Open();
        Assert.False(window.IsGuardRunning);

        window.SetManualRead(false);
        window.Pump();

        Assert.False(window.IsVisible);
        Assert.Equal(0, window.Activations);
    }

    [Fact]
    public void ReturningToThePopupDuringAReadKeepsItOpenAfterTheRead()
    {
        var window = FakeTrayPopupWindow.Settled();
        window.SetManualRead(true);
        window.LoseActivation(pointerDown: false);
        window.GainActivation();
        window.SetManualRead(false);
        window.Pump();
        Assert.True(window.IsVisible);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnDialogsKeepThePopupOpenAlsoWhenAReadEndsInsideThem(bool pointerDown)
    {
        var window = FakeTrayPopupWindow.Settled();
        window.SetManualRead(true);
        window.OpenDialog(pointerDown);
        window.Pump();
        window.OpenDialog();
        window.SetManualRead(false);
        window.Pump();
        window.CloseDialog(ownerReactivated: false);
        window.Pump();
        Assert.True(window.IsVisible);

        window.KeyboardFocusInside = false;
        window.CloseDialog(ownerReactivated: true);
        window.OpenDialog();
        window.Pump();
        Assert.False(window.KeyboardFocusInside);
        window.CloseDialog(ownerReactivated: true);
        window.Pump();

        Assert.True(window.IsVisible && window.IsActive && window.KeyboardFocusInside);
        Assert.Equal(0, window.Activations);
    }

    [Fact]
    public void ADialogThatClosesWhileTheUserIsElsewhereClosesThePopupWithoutTakingFocus()
    {
        var window = FakeTrayPopupWindow.Settled();
        window.OpenDialog();
        window.Pump();
        window.CloseDialog(ownerReactivated: false);
        window.Pump();
        Assert.False(window.IsVisible);
        Assert.Equal(0, window.Activations);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ADialogThatClosesBeforeItsModalLoopLeavesNoStuckPopup(bool ownerReactivated, bool pumpsWhileOpen)
    {
        var window = FakeTrayPopupWindow.Settled();
        window.OpenDialogThatClosesAtOnce(ownerReactivated, pumpsWhileOpen);
        window.Pump();

        Assert.Equal(ownerReactivated, window.IsVisible);
        window.Dismissal.Open();
        Assert.True(window.IsVisible && window.IsActive);
    }

    [Fact]
    public void ADialogDuringTheGuardEndsTheRightToTakeFocus()
    {
        var window = FakeTrayPopupWindow.Opened();
        window.OpenDialog();
        Assert.False(window.IsGuardRunning);
        window.CloseDialog(ownerReactivated: false);
        window.EndGuard();
        window.Pump();
        Assert.False(window.IsVisible);
        Assert.Equal(0, window.Activations);
    }

    [Fact]
    public void ThePopupDoesNotOpenUnderAnOwnDialog()
    {
        var window = new FakeTrayPopupWindow();
        window.OpenDialog();
        window.Dismissal.Open();
        Assert.False(window.IsVisible);
        window.CloseDialog(ownerReactivated: true);
        window.Pump();
        Assert.False(window.IsVisible);
    }

    [Fact]
    public void ExitWithADialogOpenHidesThePopupForGood()
    {
        var window = FakeTrayPopupWindow.Settled();
        window.OpenDialog();
        window.Dismissal.BeginExit();
        Assert.False(window.IsVisible);

        window.CloseDialog(ownerReactivated: true);
        window.Pump();
        window.Dismissal.Open();
        window.Dismissal.EndOpeningGuard();

        Assert.True(window.Dismissal.IsExiting);
        Assert.False(window.IsVisible);
        Assert.Equal(0, window.Activations);
    }

    [Fact]
    public void AFailedShowDoesNotBlockTheNextOpen()
    {
        var window = new FakeTrayPopupWindow { DuringShow = () => throw new InvalidOperationException() };
        Assert.Throws<InvalidOperationException>(window.Dismissal.Open);
        Assert.True(window.IsGuardRunning);
        window.DuringShow = null;
        window.EndGuard();
        window.Pump();
        window.Dismissal.Open();
        Assert.True(window.IsVisible && window.IsActive);
    }

    /// <summary>
    /// Plays seeded random window histories. The rules are checked against the fake window, not
    /// against how the decision is made. A failure names the seed and the steps.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADialogOnAnAlreadyInactivePopupEndsTheRightToTakeFocus(bool pumpsWhileOpen)
    {
        var window = FakeTrayPopupWindow.Opened();
        window.LoseActivation(pointerDown: false);
        window.OpenDialogThatClosesAtOnce(ownerReactivated: false, pumpsWhileOpen);
        window.EndGuard();
        window.Pump();
        Assert.False(window.IsVisible);
        Assert.Equal(0, window.Activations);
    }

    [Fact]
    public void ExitBeforeTheOpeningPopupIsVisibleHidesItForGood()
    {
        var window = new FakeTrayPopupWindow();
        window.BeforeVisible = window.Dismissal.BeginExit;
        window.Dismissal.Open();
        Assert.False(window.IsVisible);
        Assert.False(window.IsGuardRunning);
        Assert.False(window.FocusedCloseButton);
        Assert.Equal(0, window.Activations);

        window.Pump();
        window.Dismissal.Open();
        Assert.False(window.IsVisible);
    }

    [Fact]
    public void NoWindowHistoryBreaksTheDismissalRules()
    {
        for (var seed = 0; seed < 50_000; seed++)
        {
            var history = new TrayPopupHistory(seed);
            var failure = Record.Exception(history.Play);
            Assert.True(failure is null, $"Seed {seed}: {history} -> {failure?.Message}");
        }
    }
}
