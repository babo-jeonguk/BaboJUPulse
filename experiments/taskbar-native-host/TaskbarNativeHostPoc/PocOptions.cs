using System.Globalization;

namespace BaboJUPulse.TaskbarNativeHostPoc;

internal sealed record PocOptions(HostStyle HostStyle, bool DiagnosticLog, TimeSpan? ExitAfter)
{
    public static PocOptions Parse(IReadOnlyList<string> arguments)
    {
        var hostStyle = HostStyle.Popup;
        var diagnosticLog = false;
        TimeSpan? exitAfter = null;

        for (var index = 0; index < arguments.Count; index++)
        {
            switch (arguments[index])
            {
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

        return new PocOptions(hostStyle, diagnosticLog, exitAfter);
    }
}
