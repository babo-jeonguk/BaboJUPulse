using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BaboJUPulse.Tray.SharedUi;

/// <summary>
/// Shows an element only when the bound boolean is false.
/// </summary>
internal sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is Visibility.Collapsed;
}
