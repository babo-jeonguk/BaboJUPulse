using System.IO;

namespace BaboJUPulse.Core.Providers.Codex;

/// <summary>
/// Codex-specific process configuration. Only an explicitly selected executable and
/// optional Codex home are accepted; no shell, WSL executable, or arbitrary argument
/// string is allowed.
/// </summary>
public sealed record CodexProviderOptions
{
    public const int DefaultMaximumMessageChars = 1024 * 1024;

    public CodexProviderOptions(
        string executablePath,
        string? codexHome = null,
        TimeSpan? operationTimeout = null,
        int? maximumMessageChars = null,
        TimeSpan? shutdownGrace = null)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            throw new ArgumentException("A Codex executable path is required.", nameof(executablePath));
        }

        var fullPath = Path.GetFullPath(executablePath);
        if (!Path.IsPathFullyQualified(executablePath))
        {
            throw new ArgumentException("The Codex executable path must be absolute.", nameof(executablePath));
        }

        if (!File.Exists(fullPath))
        {
            throw new ArgumentException("The selected Codex executable does not exist.", nameof(executablePath));
        }

        ValidateExecutableName(fullPath);

        if (OperatingSystem.IsWindows() &&
            !string.Equals(Path.GetExtension(fullPath), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("A Windows-native Codex executable must be an .exe file.", nameof(executablePath));
        }

        string? trimmedHome = null;
        if (!string.IsNullOrWhiteSpace(codexHome))
        {
            if (!Path.IsPathFullyQualified(codexHome))
            {
                throw new ArgumentException("The Codex home path must be absolute.", nameof(codexHome));
            }

            trimmedHome = Path.GetFullPath(codexHome);
            if (!Directory.Exists(trimmedHome))
            {
                throw new ArgumentException("The selected Codex home does not exist.", nameof(codexHome));
            }
        }

        var timeout = operationTimeout ?? TimeSpan.FromSeconds(30);
        if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMinutes(5))
        {
            throw new ArgumentOutOfRangeException(nameof(operationTimeout), "The operation timeout must be positive and bounded.");
        }

        var messageChars = maximumMessageChars ?? DefaultMaximumMessageChars;
        if (messageChars < 1024 || messageChars > 16 * 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumMessageChars), "The message bound is outside the supported range.");
        }

        var grace = shutdownGrace ?? TimeSpan.FromSeconds(2);
        if (grace <= TimeSpan.Zero || grace > TimeSpan.FromSeconds(10))
        {
            throw new ArgumentOutOfRangeException(nameof(shutdownGrace), "The shutdown grace must be positive and bounded.");
        }

        ExecutablePath = fullPath;
        CodexHome = trimmedHome;
        OperationTimeout = timeout;
        MaximumMessageChars = messageChars;
        ShutdownGrace = grace;
    }

    public string ExecutablePath { get; }

    public string? CodexHome { get; }

    public TimeSpan OperationTimeout { get; }

    public int MaximumMessageChars { get; }

    public TimeSpan ShutdownGrace { get; }

    private static void ValidateExecutableName(string path)
    {
        var fileName = Path.GetFileName(path);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        if (string.Equals(stem, "wsl", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(stem, "cmd", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(stem, "powershell", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(stem, "pwsh", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(stem, "bash", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(stem, "sh", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(stem, "dash", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(stem, "zsh", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The selected executable is a shell or WSL entry point, not a Codex executable.", nameof(path));
        }
    }
}
