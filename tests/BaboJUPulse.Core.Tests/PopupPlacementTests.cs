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
    public void RejectsInvalidWorkArea()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PopupPlacement.CalculateBottomRight(0, 0, 0, 100, 10, 10, 12));
    }
}
