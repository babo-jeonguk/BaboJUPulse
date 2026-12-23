using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace BaboJUPulse.Tray;

/// <summary>Hands the user's Claude settings file to Notepad. The setup view classifies it first.</summary>
internal static class ClaudeSettingsEditor
{
    /// <summary>
    /// Starts Notepad directly, so a missing or unexpected .json association cannot run
    /// something else. Notepad itself offers to create a missing file.
    /// </summary>
    internal static bool TryOpen(string settingsPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsPath);
        if (!Path.IsPathFullyQualified(settingsPath) ||
            !Directory.Exists(Path.GetDirectoryName(settingsPath)))
        {
            return false;
        }

        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "notepad.exe"),
            UseShellExecute = false,
        };
        start.ArgumentList.Add(settingsPath);
        try
        {
            using var process = Process.Start(start);
            return process is not null;
        }
        catch (Exception exception) when (exception is Win32Exception or FileNotFoundException)
        {
            return false;
        }
    }
}
