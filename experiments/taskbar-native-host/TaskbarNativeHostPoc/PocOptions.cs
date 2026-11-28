using System.Globalization;

namespace BaboJUPulse.TaskbarNativeHostPoc;

internal sealed record PocOptions(
    HostStyle HostStyle,
    ReadoutRenderer Renderer,
    bool DiagnosticLog,
    bool SimulateAttachFailure,
    bool SimulateDiscoveryFailure,
    bool SimulateNoSlot,
    bool SimulateNoSlotOnce,
    int LayoutIntervalSeconds,
    TimeSpan? ExitAfter)
{
    public static PocOptions Parse(IReadOnlyList<string> arguments)
    {
        var hostStyle = HostStyle.Popup;
        var renderer = ReadoutRenderer.NativeGdi;
        var diagnosticLog = false;
        var simulateAttachFailure = false;
        var simulateDiscoveryFailure = false;
        var simulateNoSlot = false;
        var simulateNoSlotOnce = false;
        var layoutIntervalSeconds = 0;
        TimeSpan? exitAfter = null;

        for (var index = 0; index < arguments.Count; index++)
        {
            switch (arguments[index])
            {
                case "--layout-interval-seconds":
                    if (index + 1 >= arguments.Count
                        || !int.TryParse(
                            arguments[++index],
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out var interval)
                        || interval <= 0)
                    {
                        throw new ArgumentException(
                            "--layout-interval-seconds requires a positive integer.");
                    }

                    layoutIntervalSeconds = interval;
                    break;
                case "--simulate-attach-failure":
                    simulateAttachFailure = true;
                    break;
                case "--simulate-discovery-failure":
                    simulateDiscoveryFailure = true;
                    break;
                case "--simulate-no-slot":
                    simulateNoSlot = true;
                    break;
                case "--simulate-no-slot-once":
                    simulateNoSlotOnce = true;
                    break;
                case "--host-style":
                    if (index + 1 >= arguments.Count)
                    {
                        throw new ArgumentException("--host-style requires popup or child.");
                    }

                    hostStyle = arguments[++index] switch
                    {
                        "popup" => HostStyle.Popup,
                        "child" => HostStyle.Child,
                        _ => throw new ArgumentException("--host-style requires popup or child."),
                    };
                    break;
                case "--renderer":
                    if (index + 1 >= arguments.Count)
                    {
                        throw new ArgumentException(
                            "--renderer requires native, native-gdi, wpf, or wpf-hwnd.");
                    }

                    renderer = arguments[++index] switch
                    {
                        "native" => ReadoutRenderer.Native,
                        "native-gdi" => ReadoutRenderer.NativeGdi,
                        "wpf" => ReadoutRenderer.WpfHwnd,
                        "wpf-hwnd" => ReadoutRenderer.WpfHwnd,
                        _ => throw new ArgumentException(
                            "--renderer requires native, native-gdi, wpf, or wpf-hwnd."),
                    };
                    break;
                case "--diagnostic-log":
                    diagnosticLog = true;
                    break;
                case "--exit-after-seconds":
                    if (index + 1 >= arguments.Count
                        || !int.TryParse(
                            arguments[++index],
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out var seconds)
                        || seconds <= 0)
                    {
                        throw new ArgumentException(
                            "--exit-after-seconds requires a positive integer.");
                    }

                    exitAfter = TimeSpan.FromSeconds(seconds);
                    break;
                default:
                    throw new ArgumentException($"Unknown argument: {arguments[index]}");
            }
        }

        return new PocOptions(
            hostStyle,
            renderer,
            diagnosticLog,
            simulateAttachFailure,
            simulateDiscoveryFailure,
            simulateNoSlot,
            simulateNoSlotOnce,
            layoutIntervalSeconds,
            exitAfter);
    }
}
