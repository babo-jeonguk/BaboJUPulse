using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace BaboJUPulse.Tray;

/// <summary>
/// Converts a 0..100 percentage into a frozen clockwise 240-degree arc PathGeometry on
/// the 88x88 coordinate space used by the compact Tray Popup gauge tiles.
/// </summary>
internal sealed class ArcGeometryConverter : IValueConverter
{
    private const double CenterX = 44.0;
    private const double CenterY = 44.0;
    private const double Radius = 36.0;
    private const double StartAngleDegrees = 150.0;
    private const double MaxSweepDegrees = 240.0;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not double percent || !double.IsFinite(percent) || percent <= 0)
        {
            return Geometry.Empty;
        }

        var clamped = Math.Min(100.0, percent);
        var sweep = MaxSweepDegrees * clamped / 100.0;
        var startPoint = PointOnCircle(StartAngleDegrees);
        var endPoint = PointOnCircle(StartAngleDegrees + sweep);
        var figure = new PathFigure
        {
            StartPoint = startPoint,
            IsClosed = false,
            IsFilled = false,
        };
        figure.Segments.Add(new ArcSegment
        {
            Point = endPoint,
            Size = new Size(Radius, Radius),
            RotationAngle = 0,
            IsLargeArc = sweep > 180.0,
            SweepDirection = SweepDirection.Clockwise,
            IsStroked = true,
        });

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        geometry.Freeze();
        return geometry;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException("Arc geometry cannot be converted back to a percentage.");

    private static Point PointOnCircle(double angleDegrees)
    {
        var radians = angleDegrees * Math.PI / 180.0;
        return new Point(
            CenterX + (Radius * Math.Cos(radians)),
            CenterY + (Radius * Math.Sin(radians)));
    }
}
