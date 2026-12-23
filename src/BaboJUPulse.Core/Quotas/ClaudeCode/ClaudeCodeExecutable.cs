using System.IO;
using System.Text.RegularExpressions;

namespace BaboJUPulse.Core.Quotas.ClaudeCode;

/// <summary>
/// Finds the native `claude.exe` to start: PATH first, then the folders its installers
/// use, which a PATH fixed at sign-in can miss. An npm install puts `claude.cmd` there;
/// its target is started directly. Ported from TasteCode (Apache-2.0) at 4d0479b,
/// packages/proc/src/desktop-path.ts and `nativeShimTarget` in cli.ts; see
/// THIRD_PARTY_NOTICES.md. Unlike TasteCode, a shim without a native target is not
/// started through cmd.exe.
/// </summary>
internal static partial class ClaudeCodeExecutable
{
    private const string ExecutableName = "claude.exe";
    private const string ShimName = "claude.cmd";

    internal static string? Find() => Find(Environment.GetEnvironmentVariable);

    internal static string? Find(Func<string, string?> readVariable)
    {
        ArgumentNullException.ThrowIfNull(readVariable);
        foreach (var directory in SearchDirectories(readVariable))
        {
            var executable = Path.Combine(directory, ExecutableName);
            if (File.Exists(executable))
            {
                return executable;
            }

            if (ReadShimTarget(Path.Combine(directory, ShimName)) is { } target)
            {
                return target;
            }
        }

        return null;
    }

    private static IEnumerable<string> SearchDirectories(Func<string, string?> readVariable)
    {
        foreach (var entry in (readVariable("PATH") ?? string.Empty).Split(Path.PathSeparator))
        {
            var directory = entry.Trim().Trim('"');
            if (Path.IsPathFullyQualified(directory))
            {
                yield return directory;
            }
        }

        if (readVariable("USERPROFILE") is { Length: > 0 } profile)
        {
            yield return Path.Combine(profile, ".local", "bin");
        }

        if (readVariable("APPDATA") is { Length: > 0 } appData)
        {
            yield return Path.Combine(appData, "npm");
        }
    }

    private static string? ReadShimTarget(string shim)
    {
        string text;
        try
        {
            if (!File.Exists(shim))
            {
                return null;
            }

            text = File.ReadAllText(shim);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        var match = NativeShim().Match(text.ReplaceLineEndings("\n").Trim());
        if (!match.Success || Path.GetDirectoryName(shim) is not { } directory)
        {
            return null;
        }

        var target = Path.GetFullPath(Path.Combine(
            directory,
            match.Groups[1].Value.Replace('\\', Path.DirectorySeparatorChar)));
        return File.Exists(target) ? target : null;
    }

    /// <summary>npm's forwarding shim for a package whose program is a native executable.</summary>
    [GeneratedRegex(
        """^@ECHO off\nGOTO start\n:find_dp0\nSET dp0=%~dp0\nEXIT /b\n:start\nSETLOCAL\nCALL :find_dp0\n"%dp0%\\([^"%\n]+\.exe)"[ \t]+%\*$""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NativeShim();
}
