using System.IO;
using System.Text.RegularExpressions;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>
/// Finds the native `claude.exe` to start. The first folder with a `claude` command
/// decides, as in a terminal: this process's PATH, then the PATH Windows gives a process
/// started now, then the folders that installers use. An npm install puts `claude.cmd`
/// there; its target is started directly. Ported from TasteCode (Apache-2.0) at 4d0479b,
/// packages/proc/src/desktop-path.ts and `nativeShimTarget` in cli.ts; see
/// THIRD_PARTY_NOTICES.md. Unlike TasteCode, a shim without a native target is not
/// started through cmd.exe.
/// </summary>
internal static partial class ClaudeCodeExecutable
{
    private const string ExecutableName = "claude.exe";
    private const string ShimName = "claude.cmd";

    /// <summary>
    /// TasteCode's list in its order, without the folders of other products and toolchains.
    /// </summary>
    private static readonly (string Variable, string Folder)[] InstallerFolders =
    [
        ("APPDATA", "npm"),
        ("LOCALAPPDATA", Path.Combine("Microsoft", "WindowsApps")),
        ("LOCALAPPDATA", "pnpm"),
        ("LOCALAPPDATA", Path.Combine("Microsoft", "WinGet", "Links")),
        ("USERPROFILE", Path.Combine(".local", "bin")),
        ("USERPROFILE", "bin"),
        ("USERPROFILE", Path.Combine(".bun", "bin")),
        ("USERPROFILE", Path.Combine(".volta", "bin")),
        ("USERPROFILE", Path.Combine("scoop", "shims")),
        ("ProgramData", Path.Combine("chocolatey", "bin")),
    ];

    internal static string? Find() => Find(static name => name == "PATH"
        ? string.Join(
            Path.PathSeparator,
            Environment.GetEnvironmentVariable(name),
            Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine),
            Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User))
        : Environment.GetEnvironmentVariable(name));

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

            var shim = Path.Combine(directory, ShimName);
            if (File.Exists(shim))
            {
                return ReadShimTarget(shim);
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

        foreach (var (variable, folder) in InstallerFolders)
        {
            if (readVariable(variable) is { Length: > 0 } root)
            {
                yield return Path.Combine(root, folder);
            }
        }
    }

    private static string? ReadShimTarget(string shim)
    {
        string text;
        try
        {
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
