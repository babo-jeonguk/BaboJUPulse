namespace BaboJUPulse.Core.SharedDomain.Startup;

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
    UnsupportedPathForm,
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
    /// Builds the exact quoted command line for a supported absolute local drive path.
    /// UNC, device-namespace, stream, malformed component, reserved-device-name, and
    /// non-canonical forms are rejected instead of being treated as app-owned.
    /// </summary>
    public static StartupRegistrationCommandResult Create(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return StartupRegistrationCommandResult.Failed(StartupRegistrationCommandFailure.MissingExecutable);
        }

        var validationFailure = ValidatePath(executablePath, out var fileName);
        if (validationFailure is { } failure)
        {
            return StartupRegistrationCommandResult.Failed(failure);
        }

        if (!string.Equals(fileName, ExpectedExecutableFileName, StringComparison.OrdinalIgnoreCase))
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

    internal static StartupRegistrationCommandFailure? ValidatePath(
        string path,
        out string fileName)
    {
        fileName = string.Empty;

        if (path.Length < 3)
        {
            return StartupRegistrationCommandFailure.NotAbsolute;
        }

        // Only a local drive-letter path is supported. UNC and device-namespace paths have
        // ambiguous or unsupported launch semantics for this unpackaged Alpha.
        if (path[0] == '\\' || path[1] == ':')
        {
            if (path[0] == '\\')
            {
                return StartupRegistrationCommandFailure.UnsupportedPathForm;
            }

            if (!char.IsAsciiLetter(path[0]))
            {
                return StartupRegistrationCommandFailure.NotAbsolute;
            }

            if (path[2] != '\\')
            {
                return StartupRegistrationCommandFailure.UnsupportedPathForm;
            }
        }
        else
        {
            return StartupRegistrationCommandFailure.NotAbsolute;
        }

        var components = path[3..].Split('\\');
        if (components.Length == 0 || components[0].Length == 0)
        {
            return StartupRegistrationCommandFailure.NotCanonical;
        }

        foreach (var component in components)
        {
            if (component.Length == 0 || component is "." or "..")
            {
                return StartupRegistrationCommandFailure.NotCanonical;
            }

            if (ContainsInvalidCharacter(component))
            {
                return StartupRegistrationCommandFailure.InvalidCharacters;
            }

            if (IsReservedDeviceName(component))
            {
                return StartupRegistrationCommandFailure.UnsupportedPathForm;
            }

            if (component[^1] is '.' or ' ')
            {
                return StartupRegistrationCommandFailure.NotCanonical;
            }
        }

        fileName = components[^1];
        return null;
    }

    private static readonly string[] ReservedDeviceNames =
    [
        "CON",
        "PRN",
        "AUX",
        "NUL",
        "COM1",
        "COM2",
        "COM3",
        "COM4",
        "COM5",
        "COM6",
        "COM7",
        "COM8",
        "COM9",
        "LPT1",
        "LPT2",
        "LPT3",
        "LPT4",
        "LPT5",
        "LPT6",
        "LPT7",
        "LPT8",
        "LPT9",
    ];

    private static bool IsReservedDeviceName(string component)
    {
        var dot = component.IndexOf('.', StringComparison.Ordinal);
        var baseName = dot >= 0 ? component[..dot] : component;
        foreach (var reserved in ReservedDeviceNames)
        {
            if (string.Equals(baseName, reserved, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsInvalidCharacter(string component)
    {
        foreach (var character in component)
        {
            if (character is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' ||
                char.IsControl(character))
            {
                return true;
            }
        }

        return false;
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
