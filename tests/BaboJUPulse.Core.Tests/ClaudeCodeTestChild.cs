using System.Diagnostics;
using System.Globalization;
using BaboJUPulse.ClaudeCode.TestChild;
using BaboJUPulse.Core.Providers.ClaudeCode;

namespace BaboJUPulse.Core.Tests;

/// <summary>
/// A temporary configuration folder that tells the fake Claude Code what to play and
/// receives what that process saw.
/// </summary>
internal sealed class ClaudeCodeTestChild : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("babojupulse-claude-folder-");

    static ClaudeCodeTestChild()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_ROOT")) &&
            Path.GetDirectoryName(typeof(object).Assembly.Location) is { } runtime)
        {
            Environment.SetEnvironmentVariable(
                "DOTNET_ROOT",
                Path.GetFullPath(Path.Combine(runtime, "..", "..", "..")));
        }
    }

    internal ClaudeCodeTestChild(string mode = "usage") => SetMode(mode);

    internal static string ExecutablePath { get; } = Path.Combine(
        Path.GetDirectoryName(typeof(TestChildMarker).Assembly.Location) ?? string.Empty,
        OperatingSystem.IsWindows()
            ? "BaboJUPulse.ClaudeCode.TestChild.exe"
            : "BaboJUPulse.ClaudeCode.TestChild");

    internal string Folder => _folder.FullName;

    internal int Starts => Exists("starts.txt") ? File.ReadAllLines(PathOf("starts.txt")).Length : 0;

    internal ClaudeCodeUsageClient CreateClient(TimeSpan? timeout = null) =>
        new(ExecutablePath, Folder, timeout ?? TimeSpan.FromSeconds(20));

    internal void SetMode(string mode) => File.WriteAllText(PathOf("mode.txt"), mode);

    internal bool Exists(string name) => File.Exists(PathOf(name));

    internal string Read(string name) => File.ReadAllText(PathOf(name));

    internal async Task AssertProcessGoneAsync(string name = "pid.txt")
    {
        var id = int.Parse(Read(name), CultureInfo.InvariantCulture);
        for (var attempt = 0; attempt < 60 && IsAlive(id); attempt++)
        {
            await Task.Delay(50);
        }

        Assert.False(IsAlive(id), "The Claude Code child was still running.");
    }

    public void Dispose() => _folder.Delete(recursive: true);

    private static bool IsAlive(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private string PathOf(string name) => Path.Combine(Folder, name);
}
