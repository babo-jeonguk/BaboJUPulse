using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using BaboJUPulse.TaskbarNativeHostPoc.Core;

namespace BaboJUPulse.TaskbarNativeHostPoc;

internal sealed record TaskbarOccupancy(
    bool Success,
    IReadOnlyList<PixelRect> Regions,
    int ButtonCount,
    double NormalizationScale,
    long ElapsedMilliseconds,
    string FailureReason)
{
    public static TaskbarOccupancy Failed(string reason, long elapsedMilliseconds) =>
        new(false, Array.Empty<PixelRect>(), 0, 1.0, elapsedMilliseconds, reason);
}

/// <summary>
/// Reads the taskbar's accessibility tree and known shell child windows to
/// obtain the occupied screen regions. The accessibility rectangles are
/// documented UI Automation data; the taskbar class names are undocumented
/// shell internals and are treated as a safety net, not a supported contract.
/// The scan runs off the UI thread and never captures pixels.
/// </summary>
internal static class UiaTaskbarScanner
{
    private const int MaximumDepth = 8;
    private const int MaximumElements = 600;

    public static TaskbarOccupancy Scan(nint taskbar, PixelRect bounds, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var root = AutomationElement.FromHandle(taskbar);
            if (root is null)
            {
                return TaskbarOccupancy.Failed("root unavailable", stopwatch.ElapsedMilliseconds);
            }

            var rootBounds = root.Current.BoundingRectangle;
            var scale = NormalizeScale(rootBounds, bounds);
            var regions = new List<PixelRect>();
            var buttonCount = 0;
            var visited = 0;

            Walk(root, bounds, scale, regions, ref buttonCount, ref visited, 0, cancellationToken);

            AddKnownControl(taskbar, "TrayNotifyWnd", bounds, regions);
            AddKnownControl(taskbar, "ReBarWindow32", bounds, regions);
            AddKnownControl(taskbar, "Start", bounds, regions);

            if (buttonCount == 0)
            {
                return TaskbarOccupancy.Failed("no taskbar buttons", stopwatch.ElapsedMilliseconds);
            }

            return new TaskbarOccupancy(
                true,
                regions,
                buttonCount,
                scale,
                stopwatch.ElapsedMilliseconds,
                string.Empty);
        }
        catch (ElementNotAvailableException)
        {
            return TaskbarOccupancy.Failed("element unavailable", stopwatch.ElapsedMilliseconds);
        }
        catch (COMException)
        {
            return TaskbarOccupancy.Failed("uia com failure", stopwatch.ElapsedMilliseconds);
        }
        catch (InvalidOperationException)
        {
            return TaskbarOccupancy.Failed("uia invalid operation", stopwatch.ElapsedMilliseconds);
        }
    }

    private static void Walk(
        AutomationElement element,
        PixelRect taskbarBounds,
        double scale,
        List<PixelRect> regions,
        ref int buttonCount,
        ref int visited,
        int depth,
        CancellationToken cancellationToken)
    {
        if (depth > MaximumDepth || visited >= MaximumElements)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        visited++;

        var child = TreeWalker.ControlViewWalker.GetFirstChild(element);
        while (child is not null)
        {
            if (depth < MaximumDepth && visited < MaximumElements)
            {
                cancellationToken.ThrowIfCancellationRequested();
                TryAddButton(child, taskbarBounds, scale, regions, ref buttonCount);
                Walk(
                    child,
                    taskbarBounds,
                    scale,
                    regions,
                    ref buttonCount,
                    ref visited,
                    depth + 1,
                    cancellationToken);
            }

            child = TreeWalker.ControlViewWalker.GetNextSibling(child);
        }
    }

    private static void TryAddButton(
        AutomationElement element,
        PixelRect taskbarBounds,
        double scale,
        List<PixelRect> regions,
        ref int buttonCount)
    {
        AutomationElement.AutomationElementInformation current;
        try
        {
            current = element.Current;
        }
        catch (ElementNotAvailableException)
        {
            return;
        }

        var controlType = current.ControlType;
        if (!ControlType.Button.Equals(controlType)
            && !ControlType.MenuItem.Equals(controlType)
            && !ControlType.SplitButton.Equals(controlType))
        {
            return;
        }

        if (current.IsOffscreen)
        {
            return;
        }

        var region = ToPixelRect(current.BoundingRectangle, scale);
        if (region is null || !region.Value.IntersectsWith(taskbarBounds))
        {
            return;
        }

        regions.Add(region.Value);
        buttonCount++;
    }

    private static void AddKnownControl(
        nint taskbar,
        string className,
        PixelRect taskbarBounds,
        List<PixelRect> regions)
    {
        var control = NativeMethods.FindWindowEx(taskbar, 0, className, null);
        if (control == 0)
        {
            return;
        }

        if (NativeMethods.TryGetWindowRect(control, out var bounds)
            && !bounds.IsEmpty
            && bounds.IntersectsWith(taskbarBounds))
        {
            regions.Add(bounds);
        }
    }

    private static PixelRect? ToPixelRect(System.Windows.Rect rect, double scale)
    {
        if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
        {
            return null;
        }

        var left = (int)Math.Floor(rect.Left * scale);
        var top = (int)Math.Floor(rect.Top * scale);
        var right = (int)Math.Ceiling(rect.Right * scale);
        var bottom = (int)Math.Ceiling(rect.Bottom * scale);
        return right > left && bottom > top
            ? new PixelRect(left, top, right, bottom)
            : null;
    }

    private static double NormalizeScale(System.Windows.Rect rootBounds, PixelRect taskbarBounds)
    {
        if (rootBounds.Width <= 0 || Math.Abs(rootBounds.Width - taskbarBounds.Width) <= 2)
        {
            return 1.0;
        }

        return taskbarBounds.Width / rootBounds.Width;
    }
}
