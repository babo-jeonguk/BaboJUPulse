using BaboJUPulse.Core.Presentation.Popup;

namespace BaboJUPulse.Core.Tests;

public sealed class PopupPlacementVisualTests
{
    private const double DesiredWidth = 420;
    private const double DesiredHeight = 720;
    private const double Margin = 12;

    [Fact]
    public void Places420By720PopupAtBottomRightOfStandardWorkArea()
    {
        var bounds = PopupPlacement.CalculateWithinWorkArea(
            0,
            0,
            1920,
            1080,
            DesiredWidth,
            DesiredHeight,
            Margin);

        Assert.Equal(420, bounds.Width, 10);
        Assert.Equal(720, bounds.Height, 10);
        Assert.Equal(1488, bounds.Left, 10);
        Assert.Equal(348, bounds.Top, 10);
        Assert.Equal(1920 - Margin, bounds.Left + bounds.Width, 10);
        Assert.Equal(1080 - Margin, bounds.Top + bounds.Height, 10);
    }

    [Fact]
    public void ClampsHeightInsideShortWorkAreaWithoutNegativeMargins()
    {
        // A 900-pixel work area at 150% scaling is 600 device-independent units tall.
        var bounds = PopupPlacement.CalculateWithinWorkArea(
            0,
            0,
            1280,
            600,
            DesiredWidth,
            DesiredHeight,
            Margin);

        Assert.Equal(420, bounds.Width, 10);
        Assert.Equal(576, bounds.Height, 10);
        Assert.Equal(848, bounds.Left, 10);
        Assert.Equal(12, bounds.Top, 10);
        Assert.True(bounds.Left >= Margin);
        Assert.True(bounds.Top >= Margin);
        Assert.True(bounds.Left + bounds.Width <= 1280 - Margin);
        Assert.True(bounds.Top + bounds.Height <= 600 - Margin);
    }

    [Fact]
    public void ClampsWidthInsideNarrowWorkAreaWithoutNegativeMargins()
    {
        var bounds = PopupPlacement.CalculateWithinWorkArea(
            0,
            0,
            380,
            1080,
            DesiredWidth,
            DesiredHeight,
            Margin);

        Assert.Equal(356, bounds.Width, 10);
        Assert.Equal(720, bounds.Height, 10);
        Assert.Equal(12, bounds.Left, 10);
        Assert.Equal(348, bounds.Top, 10);
        Assert.True(bounds.Left >= Margin);
        Assert.True(bounds.Left + bounds.Width <= 380 - Margin);
    }

    [Fact]
    public void PreservesNegativeLeftMonitorOriginWhenPlacedAtBottomRight()
    {
        var bounds = PopupPlacement.CalculateWithinWorkArea(
            -1920,
            0,
            1920,
            1080,
            DesiredWidth,
            DesiredHeight,
            Margin);

        Assert.Equal(-432, bounds.Left, 10);
        Assert.Equal(348, bounds.Top, 10);
        Assert.Equal(420, bounds.Width, 10);
        Assert.Equal(720, bounds.Height, 10);
        Assert.True(bounds.Left + bounds.Width <= -Margin);
    }
}
