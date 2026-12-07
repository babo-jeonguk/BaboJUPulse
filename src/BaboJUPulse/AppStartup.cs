using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Markup;

namespace BaboJUPulse;

/// <summary>
/// Converts the expected local startup failures into one visible failure path without
/// making the application host own the full exception taxonomy.
/// </summary>
internal static class AppStartup
{
    internal static void Run(Action start, Action fail)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(fail);
        try
        {
            start();
        }
        catch (Exception exception) when (
            exception is ArgumentException or
            InvalidOperationException or
            IOException or
            ExternalException or
            XamlParseException)
        {
            fail();
        }
    }

    internal static void ShowStartupFailure() =>
        MessageBox.Show(
            "BaboJUPulse could not start its tray icon. The application will close.",
            "BaboJUPulse",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
}
