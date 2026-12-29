namespace BaboJUPulse.Core.Providers.Antigravity;

/// <summary>
/// The only supported manual Antigravity CLI invocation. The executable is quoted as a
/// single argument and the four arguments are fixed; no caller-supplied argument, shell
/// composition, login, install, or update is accepted.
/// </summary>
public static class AntigravityManualCommandLine
{
    public static IReadOnlyList<string> Arguments { get; } = ["-p", "/usage", "--output-format", "json"];

    public static string Build(string executablePath) =>
        "\"" + executablePath + "\" " + string.Join(' ', Arguments);
}
