using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using BaboJUPulse.Core.Presentation.Dialogs;
using BaboJUPulse.Tray;
using BaboJUPulse.Tray.SharedUi;

namespace BaboJUPulse;

internal static class AppStartup
{
    internal static void RequestSoftwareRendering() =>
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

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

    internal static void HandleStartupFailure(App app, ApplicationThemeRuntime themeRuntime)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(themeRuntime);

        var presentation = new PromptPresentationLatch();
        try
        {
            if (app.ThemeInitialized &&
                app.Dispatcher.CheckAccess() &&
                !app.Dispatcher.HasShutdownStarted &&
                !app.Dispatcher.HasShutdownFinished)
            {
                var promptHost = new PulsePromptHost(
                    app.Dispatcher,
                    themeRuntime.AttachDialog,
                    () => app.IsShuttingDown);
                presentation = promptHost.ShowOwnerlessNotice(
                    new PulsePromptMessage(
                        "BaboJUPulse could not start",
                        "BaboJUPulse could not start its tray icon. The application will close.",
                        PulsePromptTone.Error));
            }
        }
        finally
        {
            try
            {
                themeRuntime.Dispose();
            }
            finally
            {
                try
                {
                    _ = presentation.ReportFallbackOnce(() => _ = ShowStartupFailure());
                }
                finally
                {
                    app.ShutdownAfterStartupFailure();
                }
            }
        }
    }

    internal static bool ShowStartupFailure()
    {
        try
        {
            MessageBox.Show(
                "BaboJUPulse could not start its tray icon. The application will close.",
                "BaboJUPulse",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return true;
        }
        catch (Exception exception) when (
            exception is ArgumentException or
            InvalidOperationException or
            IOException or
            ExternalException or
            XamlParseException)
        {
            Trace.TraceWarning(
                "BaboJUPulse could not display the startup failure fallback (" +
                exception.GetType().Name +
                ").");
            return false;
        }
    }
}
