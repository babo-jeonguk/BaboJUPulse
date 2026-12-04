namespace BaboJUPulse.Core.Presentation;

public readonly record struct PopupPosition(double Left, double Top);

/// <summary>
/// A placement and size result. Units are provided by the caller and are expected to be
/// device-independent, so a caller converts the selected monitor work area from pixels
/// before using this calculation.
/// </summary>
public readonly record struct PopupBounds(double Left, double Top, double Width, double Height);

/// <summary>
/// Places the Tray Popup at the bottom-right of a monitor work area and clamps its size
/// so it cannot exceed that work area. Negative monitor origins are preserved.
/// </summary>
public static class PopupPlacement
{
    public static PopupPosition CalculateBottomRight(
        double workAreaLeft,
        double workAreaTop,
        double workAreaWidth,
        double workAreaHeight,
        double popupWidth,
        double popupHeight,
        double margin)
    {
        var bounds = CalculateWithinWorkArea(
            workAreaLeft,
            workAreaTop,
            workAreaWidth,
            workAreaHeight,
            popupWidth,
            popupHeight,
            margin);
        // Preserve the historical position-only contract: a popup larger than the work
        // area begins at the work-area origin rather than at the margin.
        return new PopupPosition(
            bounds.Width < popupWidth ? workAreaLeft : bounds.Left,
            bounds.Height < popupHeight ? workAreaTop : bounds.Top);
    }

    public static PopupBounds CalculateWithinWorkArea(
        double workAreaLeft,
        double workAreaTop,
        double workAreaWidth,
        double workAreaHeight,
        double desiredWidth,
        double desiredHeight,
        double margin)
    {
        if (!double.IsFinite(workAreaLeft) ||
            !double.IsFinite(workAreaTop) ||
            !double.IsFinite(workAreaWidth) ||
            !double.IsFinite(workAreaHeight) ||
            workAreaWidth <= 0 ||
            workAreaHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(workAreaWidth), "The work area must be finite and positive.");
        }

        if (!double.IsFinite(desiredWidth) ||
            !double.IsFinite(desiredHeight) ||
            desiredWidth < 0 ||
            desiredHeight < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(desiredWidth), "The popup size must be finite and nonnegative.");
        }

        if (!double.IsFinite(margin) || margin < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(margin));
        }

        var availableWidth = Math.Max(0, workAreaWidth - (2 * margin));
        var availableHeight = Math.Max(0, workAreaHeight - (2 * margin));
        var width = Math.Min(desiredWidth, availableWidth);
        var height = Math.Min(desiredHeight, availableHeight);
        var left = workAreaLeft + margin + Math.Max(0, availableWidth - width);
        var top = workAreaTop + margin + Math.Max(0, availableHeight - height);
        return new PopupBounds(left, top, width, height);
    }
}
