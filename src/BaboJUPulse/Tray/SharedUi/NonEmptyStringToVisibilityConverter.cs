using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace BaboJUPulse.Tray.SharedUi;

/// <summary>
/// Shows an element only when the bound string has non-whitespace content.
/// </summary>
internal sealed class NonEmptyStringToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string text && !string.IsNullOrWhiteSpace(text)
            ? Visibility.Visible
            : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException("Visibility cannot be converted back to a string.");
}
