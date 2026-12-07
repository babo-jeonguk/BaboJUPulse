namespace BaboJUPulse.Core.Startup;

/// <summary>
/// Why the running executable cannot be used as a current-user startup target. The
/// command line is built only from one validated absolute executable path; a missing,
/// ambiguous, unsupported, or overlong target is rejected instead of truncated or
/// replaced with another launcher.
/// </summary>
public enum StartupRegistrationCommandFailure
{
    MissingExecutable,
    InvalidCharacters,
    NotAbsolute,
    NotCanonical,
    UnsupportedExecutable,
    TooLong,
}

/// <summary>
/// The exact quoted command line for one current-user **Startup Registration**. It
/// contains one absolute executable path and no arguments, shell, environment expansion,
/// or alternate launcher.
/// </summary>
public sealed record StartupRegistrationCommand
{
    /// <summary>
    /// The documented Run/RunOnce data limit: the command line is no longer than 260
    /// characters. The limit applies to the stored command line, including quotes.
    /// </summary>
    public const int MaximumCommandLineLength = 260;

    /// <summary>
    /// The unpackaged Alpha registers only its own apphost. A different file name is not
    /// treated as the same executable identity.
    /// </summary>
    public const string ExpectedExecutableFileName = "BaboJUPulse.exe";

    private StartupRegistrationCommand(string executablePath, string commandLine)
    {
        ExecutablePath = executablePath;
        CommandLine = commandLine;
    }

    public string ExecutablePath { get; }

    public string CommandLine { get; }

    /// <summary>
    /// Builds the exact quoted command line for an absolute Windows executable path.
    /// </summary>
    public static StartupRegistrationCommandResult Create(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return StartupRegistrationCommandResult.Failed(StartupRegistrationCommandFailure.MissingExecutable);
        }

        if (!string.Equals(executablePath, executablePath.Trim(), StringComparison.Ordinal) ||
            ContainsInvalidCharacter(executablePath))
        {
            return StartupRegistrationCommandResult.Failed(StartupRegistrationCommandFailure.InvalidCharacters);
        }

        if (!IsAbsoluteWindowsPath(executablePath))
        {
            return StartupRegistrationCommandResult.Failed(StartupRegistrationCommandFailure.NotAbsolute);
        }

        if (ContainsNonCanonicalSegment(executablePath))
        {
            return StartupRegistrationCommandResult.Failed(StartupRegistrationCommandFailure.NotCanonical);
        }

        if (!string.Equals(GetFileName(executablePath), ExpectedExecutableFileName, StringComparison.OrdinalIgnoreCase))
        {
            return StartupRegistrationCommandResult.Failed(StartupRegistrationCommandFailure.UnsupportedExecutable);
        }

        var commandLine = $"\"{executablePath}\"";
        if (commandLine.Length > MaximumCommandLineLength)
        {
            return StartupRegistrationCommandResult.Failed(StartupRegistrationCommandFailure.TooLong);
        }

        return StartupRegistrationCommandResult.Succeeded(
            new StartupRegistrationCommand(executablePath, commandLine));
    }

    /// <summary>
    /// Recognizes an existing value as an app-owned BaboJUPulse command. This is an exact
    /// shape check, not a claim that the target still exists or that another application
    /// did not write the value.
    /// </summary>
    public static bool TryParseOwned(string? value, out StartupRegistrationCommand? command)
    {
        command = null;
        if (value is null || value.Length < 2 || value[0] != '"' || value[^1] != '"')
        {
            return false;
        }

        var inner = value[1..^1];
        if (inner.Contains('"', StringComparison.Ordinal))
        {
            return false;
        }

        var result = Create(inner);
        if (result.Command is not { } parsed)
        {
            return false;
        }

        command = parsed;
        return true;
    }

    internal static bool IsAbsoluteWindowsPath(string path)
    {
        if (path.Length < 3)
        {
            return false;
        }

        if (path[0] == '\\' && path[1] == '\\')
        {
            return true;
        }

        return char.IsAsciiLetter(path[0]) &&
            path[1] == ':' &&
            (path[2] == '\\' || path[2] == '/');
    }

    private static bool ContainsInvalidCharacter(string path)
    {
        foreach (var character in path)
        {
            if (character == '"' || char.IsControl(character))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsNonCanonicalSegment(string path)
    {
        var segments = path.Split(['\\', '/']);
        foreach (var segment in segments)
        {
            if (segment is "." or "..")
            {
                return true;
            }
        }

        return false;
    }

    private static string GetFileName(string path)
    {
        var lastSeparator = path.LastIndexOfAny(['\\', '/']);
        return lastSeparator >= 0 ? path[(lastSeparator + 1)..] : path;
    }
}

/// <summary>
/// The result of building a **Startup Registration** command line from the running
/// executable. A failure is explicit so the UI can explain why registration is
/// unavailable without substituting another target.
/// </summary>
public sealed record StartupRegistrationCommandResult
{
    private StartupRegistrationCommandResult(
        StartupRegistrationCommand? command,
        StartupRegistrationCommandFailure? failure)
    {
        Command = command;
        Failure = failure;
    }

    public StartupRegistrationCommand? Command { get; }

    public StartupRegistrationCommandFailure? Failure { get; }

    public bool IsValid => Command is not null;

    internal static StartupRegistrationCommandResult Succeeded(StartupRegistrationCommand command) =>
        new(command, null);

    internal static StartupRegistrationCommandResult Failed(StartupRegistrationCommandFailure failure) =>
        new(null, failure);
}
