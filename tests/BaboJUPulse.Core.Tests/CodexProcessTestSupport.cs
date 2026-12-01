using System.Diagnostics;
using System.Globalization;

namespace BaboJUPulse.Core.Tests;

internal static class CodexProcessTestSupport
{
    internal static async Task AssertProcessGoneAsync(string homePath)
    {
        var pidPath = Path.Combine(homePath, "pid.txt");
        Assert.True(File.Exists(pidPath), "The child did not record its process identifier.");
        var pid = int.Parse(await File.ReadAllTextAsync(pidPath), CultureInfo.InvariantCulture);

        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (!IsProcessAlive(pid))
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail("The owned Codex child process was still alive after the timeout.");
    }

    private static bool IsProcessAlive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
