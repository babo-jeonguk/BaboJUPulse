namespace BaboJUPulse.TaskbarNativeHostPoc.Core;

/// <summary>
/// Pure placement rules for a readout that is child-hosted in a horizontal
/// taskbar. The readout has no reserved taskbar space, so the only safe policy
/// is to use the rightmost gap that fits with margins, or report no slot.
/// </summary>
public static class TaskbarPlacement
{
    public static int DipToPixels(int dip, uint dpi)
    {
        if (dpi == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), "DPI must be positive.");
        }

        return (int)Math.Round(
            dip * dpi / 96.0,
            MidpointRounding.AwayFromZero);
    }

    public static PixelRect? FindSlot(
        PixelRect taskbarBounds,
        IReadOnlyList<PixelRect> occupiedRegions,
        int width,
        int height,
        int margin)
    {
        ArgumentNullException.ThrowIfNull(occupiedRegions);

        if (taskbarBounds.IsEmpty || taskbarBounds.Width <= taskbarBounds.Height)
        {
            return null;
        }

        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(width),
                "Readout dimensions must be positive.");
        }

        if (margin < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(margin),
                "Margin must not be negative.");
        }

        var usable = taskbarBounds.Deflate(margin);
        if (usable.Width < width || usable.Height < height)
        {
            return null;
        }

        var blocked = BuildBlockedIntervals(usable, occupiedRegions, margin);
        var slot = FindRightmostGap(usable, blocked, width);
        if (slot is null)
        {
            return null;
        }

        var top = usable.Top + ((usable.Height - height) / 2);
        return PixelRect.FromSize(slot.Value, top, width, height);
    }

    private static List<(int Left, int Right)> BuildBlockedIntervals(
        PixelRect usable,
        IReadOnlyList<PixelRect> occupiedRegions,
        int margin)
    {
        var intervals = new List<(int Left, int Right)>(occupiedRegions.Count);

        foreach (var region in occupiedRegions)
        {
            var expanded = region.Inflate(margin).Intersect(usable);
            if (!expanded.IsEmpty)
            {
                intervals.Add((expanded.Left, expanded.Right));
            }
        }

        intervals.Sort(static (left, right) => left.Left.CompareTo(right.Left));
        return Merge(intervals);
    }

    private static List<(int Left, int Right)> Merge(List<(int Left, int Right)> intervals)
    {
        var merged = new List<(int Left, int Right)>(intervals.Count);

        foreach (var interval in intervals)
        {
            if (merged.Count == 0 || interval.Left > merged[^1].Right)
            {
                merged.Add(interval);
                continue;
            }

            var previous = merged[^1];
            merged[^1] = (previous.Left, Math.Max(previous.Right, interval.Right));
        }

        return merged;
    }

    private static int? FindRightmostGap(
        PixelRect usable,
        List<(int Left, int Right)> blocked,
        int minimumWidth)
    {
        var cursor = usable.Right;

        for (var index = blocked.Count - 1; index >= 0; index--)
        {
            var interval = blocked[index];
            if (cursor - interval.Right >= minimumWidth)
            {
                return cursor - minimumWidth;
            }

            cursor = Math.Min(cursor, interval.Left);
            if (cursor <= usable.Left)
            {
                return null;
            }
        }

        return cursor - usable.Left >= minimumWidth
            ? cursor - minimumWidth
            : null;
    }
}
