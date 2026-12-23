using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

var mode = Environment.GetEnvironmentVariable("BJU_ANTIGRAVITY_FAKE_MODE") ?? "success";
if (args.Contains("--nested"))
{
    await Task.Delay(TimeSpan.FromSeconds(60));
    return 0;
}

if (args.Contains("--nested-short"))
{
    await Task.Delay(TimeSpan.FromSeconds(1));
    return 0;
}

const string Json =
    "{\"status\":\"SUCCESS\",\"command\":{\"name\":\"usage\",\"data\":{\"groups\":[" +
    "{\"name\":\"Gemini\",\"buckets\":[{\"id\":\"primary\",\"name\":\"Remaining\",\"window\":\"5h\",\"," +
    "\"remaining_fraction\":0.5}]}]}}}";

switch (mode)
{
    case "success":
        await Console.Out.WriteAsync(Json);
        return 0;
    case "fail":
        return 3;
    case "timeout":
        await Task.Delay(TimeSpan.FromSeconds(60));
        return 0;
    case "overflow":
        await Console.Out.WriteAsync(new string('x', 1_100_000));
        return 0;
    case "stderr_overflow":
        await Console.Error.WriteAsync(new string('x', 1_100_000));
        await Console.Out.WriteAsync(Json);
        return 0;
    case "badutf8":
        using (var stdout = Console.OpenStandardOutput())
        {
            stdout.Write([0xff, 0xfe, 0xfd]);
        }

        return 0;
    case "environment":
        if (Environment.GetEnvironmentVariable("AGY_CLI_DISABLE_AUTO_UPDATE") != "true" ||
            Environment.GetEnvironmentVariable("BJU_ANTIGRAVITY_FAKE_SENTINEL_Ü") != "sentinel=값")
        {
            return 6;
        }

        return ChildEnvironment.Read("=Q:") == "Q:\\bju-synthetic" ? 0 : 7;
    case "nested":
        var processPath = Environment.ProcessPath;
        if (processPath is null)
        {
            return 5;
        }

        _ = Process.Start(new ProcessStartInfo(processPath, "--nested")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        await Console.Out.WriteAsync(Json);
        return 0;
    case "nested_natural":
        var naturalProcessPath = Environment.ProcessPath;
        if (naturalProcessPath is null)
        {
            return 5;
        }

        _ = Process.Start(new ProcessStartInfo(naturalProcessPath, "--nested-short")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        await Console.Out.WriteAsync(Json);
        return 0;
    default:
        return 4;
}

internal static class ChildEnvironment
{
    [DllImport("kernel32.dll", EntryPoint = "GetEnvironmentStringsW", SetLastError = true)]
    private static extern IntPtr GetEnvironmentStrings();

    [DllImport("kernel32.dll", EntryPoint = "FreeEnvironmentStringsW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FreeEnvironmentStrings(IntPtr block);

    internal static string? Read(string name)
    {
        var block = GetEnvironmentStrings();
        if (block == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var offset = 0;
            while (true)
            {
                var entry = new StringBuilder();
                while (true)
                {
                    var value = (char)Marshal.ReadInt16(block, offset);
                    offset += 2;
                    if (value == '\0')
                    {
                        break;
                    }

                    entry.Append(value);
                }

                if (entry.Length == 0)
                {
                    return null;
                }

                var text = entry.ToString();
                var separatorAfterFirst = text.Length > 1 ? text.IndexOf('=', 1) : -1;
                if (separatorAfterFirst > 0 &&
                    string.Equals(text[..separatorAfterFirst], name, StringComparison.OrdinalIgnoreCase))
                {
                    return text[(separatorAfterFirst + 1)..];
                }
            }
        }
        finally
        {
            _ = FreeEnvironmentStrings(block);
        }
    }
}
