using System.Diagnostics;
using System.IO;
using BaboJUPulse.Core.Quotas.Antigravity;

namespace BaboJUPulse.Infrastructure.Antigravity;

/// <summary>
/// Best-effort Antigravity process-name inspection immediately before a manual attempt.
/// It checks only the official executable and installed shim names, never reads command
/// lines or conversation storage, and never terminates a process. An unreadable check is
/// indeterminate and rejects admission.
/// </summary>
internal sealed class WindowsAntigravityProcessPreflight : IAntigravityProcessPreflight
{
    private static readonly string[] ProcessNames = ["antigravity", "agy"];

    public AntigravityProcessPreflightOutcome Inspect(string executablePath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return AntigravityProcessPreflightOutcome.Indeterminate;
        }

        try
        {
            foreach (var name in CandidateNames(executablePath))
            {
                var processes = Process.GetProcessesByName(name);
                try
                {
                    if (processes.Length > 0)
                    {
                        return AntigravityProcessPreflightOutcome.ProcessDetected;
                    }
                }
                finally
                {
                    foreach (var process in processes)
                    {
                        process.Dispose();
                    }
                }
            }

            return AntigravityProcessPreflightOutcome.Clear;
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or
            System.ComponentModel.Win32Exception or
            NotSupportedException)
        {
            return AntigravityProcessPreflightOutcome.Indeterminate;
        }
    }

    private static HashSet<string> CandidateNames(string executablePath)
    {
        var names = new HashSet<string>(ProcessNames, StringComparer.OrdinalIgnoreCase);
        var selected = Path.GetFileNameWithoutExtension(executablePath);
        if (!string.IsNullOrWhiteSpace(selected) &&
            !selected.Any(char.IsControl))
        {
            names.Add(selected);
        }

        return names;
    }
}
