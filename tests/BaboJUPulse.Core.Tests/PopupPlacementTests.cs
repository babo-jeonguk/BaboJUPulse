using BaboJUPulse.Core.Presentation.Popup;

namespace BaboJUPulse.Core.Tests;

public sealed class PopupPlacementTests
{
    [Fact]
    public void PlacesPopupAtBottomRightWithMargin()
    {
        var position = PopupPlacement.CalculateBottomRight(0, 0, 1920, 1040, 360, 300, 12);

        Assert.Equal(1548, position.Left, 10);
        Assert.Equal(728, position.Top, 10);
    }

    [Fact]
    public void ClampsPopupLargerThanWorkAreaToItsOrigin()
    {
        var position = PopupPlacement.CalculateBottomRight(0, 0, 800, 600, 1000, 900, 12);

        Assert.Equal(0, position.Left, 10);
        Assert.Equal(0, position.Top, 10);
    }

    [Fact]
    public void HandlesNegativeMonitorOrigin()
    {
        var position = PopupPlacement.CalculateBottomRight(-1920, 0, 1920, 1040, 360, 300, 12);

        Assert.Equal(-372, position.Left, 10);
        Assert.Equal(728, position.Top, 10);
    }

    [Fact]
    public void ClampsSizeToSmallWorkAreaWithMargins()
    {
        var bounds = PopupPlacement.CalculateWithinWorkArea(0, 0, 200, 150, 380, 680, 12);

        Assert.Equal(12, bounds.Left, 10);
        Assert.Equal(12, bounds.Top, 10);
        Assert.Equal(176, bounds.Width, 10);
        Assert.Equal(126, bounds.Height, 10);
        Assert.True(bounds.Left + bounds.Width <= 200);
        Assert.True(bounds.Top + bounds.Height <= 150);
    }

    [Fact]
    public void ClampsSizeOnNegativeOriginWithoutLeavingTheWorkArea()
    {
        var bounds = PopupPlacement.CalculateWithinWorkArea(-1920, -200, 800, 300, 380, 680, 12);

        Assert.Equal(-1512, bounds.Left, 10);
        Assert.Equal(-188, bounds.Top, 10);
        Assert.Equal(380, bounds.Width, 10);
        Assert.Equal(276, bounds.Height, 10);
        Assert.True(bounds.Left + bounds.Width <= -1120);
        Assert.True(bounds.Top + bounds.Height <= 100);
    }

    [Fact]
    public void DesiredSizeSmallerThanTheWorkAreaIsUnchanged()
    {
        var bounds = PopupPlacement.CalculateWithinWorkArea(-1920, 0, 1920, 1040, 380, 680, 12);

        Assert.Equal(-392, bounds.Left, 10);
        Assert.Equal(348, bounds.Top, 10);
        Assert.Equal(380, bounds.Width, 10);
        Assert.Equal(680, bounds.Height, 10);
    }

    [Fact]
    public void RejectsInvalidWorkArea()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PopupPlacement.CalculateBottomRight(0, 0, 0, 100, 10, 10, 12));
    }

    [Fact]
    public void RejectsInvalidDesiredSize()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PopupPlacement.CalculateWithinWorkArea(0, 0, 100, 100, double.NaN, 10, 12));
    }

    [Fact]
    public void CentersDialogWithinWorkAreaAndClampsToMarginOnShortWorkArea()
    {
        var centered = PopupPlacement.CalculateCenteredWithinWorkArea(
            0,
            0,
            1920,
            1040,
            680,
            432,
            12);
        Assert.Equal(620, centered.Left, 10);
        Assert.Equal(304, centered.Top, 10);
        Assert.Equal(680, centered.Width, 10);
        Assert.Equal(432, centered.Height, 10);

        var shortWorkArea = PopupPlacement.CalculateCenteredWithinWorkArea(
            0,
            0,
            200,
            150,
            740,
            462,
            12);
        Assert.Equal(12, shortWorkArea.Left, 10);
        Assert.Equal(12, shortWorkArea.Top, 10);
        Assert.Equal(176, shortWorkArea.Width, 10);
        Assert.Equal(126, shortWorkArea.Height, 10);
    }

    [Fact]
    public void CentersDialogOnNegativeOriginWorkArea()
    {
        var centered = PopupPlacement.CalculateCenteredWithinWorkArea(
            -1920,
            0,
            1920,
            1040,
            740,
            540,
            12);

        Assert.Equal(-1330, centered.Left, 10);
        Assert.Equal(250, centered.Top, 10);
        Assert.Equal(740, centered.Width, 10);
        Assert.Equal(540, centered.Height, 10);
    }

    [Fact]
    public void CentersDialogOnPhysicalMonitorUsingTargetScaleAndRounding()
    {
        var centered = PopupPlacement.CalculateCenteredOnMonitor(
            workAreaLeft: -2560,
            workAreaTop: 0,
            workAreaWidth: 2560,
            workAreaHeight: 1440,
            desiredWidthDip: 740,
            desiredHeightDip: 540,
            dpiScale: 1.25,
            marginDip: 12);

        Assert.Equal(-1743, centered.Left);
        Assert.Equal(382, centered.Top);
        Assert.Equal(925, centered.Width);
        Assert.Equal(675, centered.Height);
        Assert.True(centered.Left >= -2560 + 15);
        Assert.True(centered.Left + centered.Width <= -15);
    }

    [Fact]
    public void CentersDialogAtOneHundredFiftyPercentScaleWithinMargin()
    {
        var centered = PopupPlacement.CalculateCenteredOnMonitor(
            workAreaLeft: 0,
            workAreaTop: 0,
            workAreaWidth: 1920,
            workAreaHeight: 1080,
            desiredWidthDip: 680,
            desiredHeightDip: 462,
            dpiScale: 1.5,
            marginDip: 12);

        Assert.Equal(450, centered.Left);
        Assert.Equal(193, centered.Top);
        Assert.Equal(1020, centered.Width);
        Assert.Equal(693, centered.Height);
        Assert.True(centered.Left >= 18);
        Assert.True(centered.Top >= 18);
        Assert.True(centered.Left + centered.Width <= 1920 - 18);
        Assert.True(centered.Top + centered.Height <= 1080 - 18);
    }

    [Fact]
    public void ClampsPhysicalDialogOnShortWorkAreaAtTwoHundredPercentScale()
    {
        var centered = PopupPlacement.CalculateCenteredOnMonitor(
            workAreaLeft: 0,
            workAreaTop: 0,
            workAreaWidth: 800,
            workAreaHeight: 600,
            desiredWidthDip: 740,
            desiredHeightDip: 900,
            dpiScale: 2.0,
            marginDip: 12);

        Assert.Equal(24, centered.Left);
        Assert.Equal(24, centered.Top);
        Assert.Equal(752, centered.Width);
        Assert.Equal(552, centered.Height);
        Assert.True(centered.Left >= 24);
        Assert.True(centered.Top >= 24);
        Assert.True(centered.Left + centered.Width <= 800 - 24);
        Assert.True(centered.Top + centered.Height <= 600 - 24);
    }

    [Fact]
    public void CentersPhysicalDialogOnNegativeOriginMonitorAtTwoHundredPercentScale()
    {
        var centered = PopupPlacement.CalculateCenteredOnMonitor(
            workAreaLeft: -3840,
            workAreaTop: -200,
            workAreaWidth: 1600,
            workAreaHeight: 1200,
            desiredWidthDip: 680,
            desiredHeightDip: 432,
            dpiScale: 2.0,
            marginDip: 12);

        Assert.Equal(-3720, centered.Left);
        Assert.Equal(-32, centered.Top);
        Assert.Equal(1360, centered.Width);
        Assert.Equal(864, centered.Height);
    }

    [Fact]
    public void RejectsInvalidPhysicalPlacementInputs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PopupPlacement.CalculateCenteredOnMonitor(0, 0, 0, 100, 10, 10, 1.0, 12));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PopupPlacement.CalculateCenteredOnMonitor(0, 0, 100, 100, double.NaN, 10, 1.0, 12));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PopupPlacement.CalculateCenteredOnMonitor(0, 0, 100, 100, 10, 10, 0, 12));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PopupPlacement.CalculateCenteredOnMonitor(0, 0, 100, 100, 10, 10, 1.0, -1));
    }
}
