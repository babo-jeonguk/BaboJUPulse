using BaboJUPulse.TaskbarNativeHostPoc.Core;

namespace BaboJUPulse.TaskbarNativeHostPoc.Core.Tests;

public sealed class TaskbarPlacementTests
{
    [Theory]
    [InlineData(96, 200, 200)]
    [InlineData(120, 200, 250)]
    [InlineData(144, 200, 300)]
    [InlineData(192, 200, 400)]
    [InlineData(120, 4, 5)]
    [InlineData(192, 4, 8)]
    public void ScalesDipToPhysicalPixels(int dpi, int dip, int expected)
    {
        Assert.Equal(expected, TaskbarPlacement.DipToPixels(dip, (uint)dpi));
    }

    [Fact]
    public void ChoosesRightmostGapBesideTaskbarControls()
    {
        var taskbar = new PixelRect(0, 0, 1000, 48);
        PixelRect[] occupied =
        [
            new(0, 0, 100, 48),
            new(800, 0, 1000, 48),
        ];

        var slot = TaskbarPlacement.FindSlot(taskbar, occupied, 100, 40, 4);

        Assert.Equal(new PixelRect(696, 4, 796, 44), slot);
    }

    [Fact]
    public void UsesRightmostEdgeWhenNothingIsOccupied()
    {
        var taskbar = new PixelRect(0, 0, 1000, 48);

        var slot = TaskbarPlacement.FindSlot(taskbar, [], 100, 40, 4);

        Assert.Equal(new PixelRect(896, 4, 996, 44), slot);
    }

    [Fact]
    public void ReturnsNullWhenOccupiedRegionsExhaustTheTaskbar()
    {
        var taskbar = new PixelRect(0, 0, 1000, 48);
        PixelRect[] occupied = [new(0, 0, 1000, 48)];

        var slot = TaskbarPlacement.FindSlot(taskbar, occupied, 100, 40, 4);

        Assert.Null(slot);
    }

    [Fact]
    public void RejectsVerticalTaskbars()
    {
        var taskbar = new PixelRect(0, 0, 48, 1000);

        var slot = TaskbarPlacement.FindSlot(taskbar, [], 100, 40, 4);

        Assert.Null(slot);
    }

    [Fact]
    public void HandlesNegativeMonitorCoordinates()
    {
        var taskbar = new PixelRect(-1920, 0, 0, 48);
        PixelRect[] occupied = [new(-1920, 0, -1800, 48)];

        var slot = TaskbarPlacement.FindSlot(taskbar, occupied, 100, 40, 4);

        Assert.Equal(new PixelRect(-104, 4, -4, 44), slot);
    }

    [Fact]
    public void IgnoresOccupiedRegionsOutsideTheUsableArea()
    {
        var taskbar = new PixelRect(0, 0, 1000, 48);
        PixelRect[] occupied = [new(1200, 0, 1300, 48)];

        var slot = TaskbarPlacement.FindSlot(taskbar, occupied, 100, 40, 4);

        Assert.Equal(new PixelRect(896, 4, 996, 44), slot);
    }

    [Fact]
    public void ReturnsNullWhenTaskbarIsTooShort()
    {
        var taskbar = new PixelRect(0, 0, 1000, 20);

        var slot = TaskbarPlacement.FindSlot(taskbar, [], 100, 40, 4);

        Assert.Null(slot);
    }

    [Theory]
    [InlineData(0, 40)]
    [InlineData(100, 0)]
    public void RejectsNonPositiveReadoutDimensions(int width, int height)
    {
        var taskbar = new PixelRect(0, 0, 1000, 48);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => TaskbarPlacement.FindSlot(taskbar, [], width, height, 4));
    }

    [Fact]
    public void RejectsNegativeMargin()
    {
        var taskbar = new PixelRect(0, 0, 1000, 48);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => TaskbarPlacement.FindSlot(taskbar, [], 100, 40, -1));
    }
}
