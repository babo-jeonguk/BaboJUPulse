namespace BaboJUPulse.Core.Presentation;

public readonly record struct PopupPosition(double Left, double Top);

/// <summary>
/// Places the Tray Popup at the bottom-right of a monitor work area, clamped so a
/// popup larger than the work area still begins inside it. Units are provided by the
/// caller and are expected to be device-independent.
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
        if (!double.IsFinite(workAreaLeft) ||
            !double.IsFinite(workAreaTop) ||
            !double.IsFinite(workAreaWidth) ||
            !double.IsFinite(workAreaHeight) ||
            workAreaWidth <= 0 ||
            workAreaHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(workAreaWidth), "The work area must be finite and positive.");
        }

        if (!double.IsFinite(popupWidth) || !double.IsFinite(popupHeight) || popupWidth < 0 || popupHeight < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(popupWidth), "The popup size must be finite and nonnegative.");
        }

        if (!double.IsFinite(margin) || margin < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(margin));
        }

        var left = workAreaLeft + Math.Max(0, workAreaWidth - popupWidth - margin);
        var top = workAreaTop + Math.Max(0, workAreaHeight - popupHeight - margin);
        return new PopupPosition(left, top);
    }
}
