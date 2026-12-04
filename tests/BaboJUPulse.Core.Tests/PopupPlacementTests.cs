using BaboJUPulse.Core.Presentation;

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
}
