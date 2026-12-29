namespace BaboJUPulse.Core.Providers.Antigravity;

public static class AntigravityManualCommandLine
{
    public static IReadOnlyList<string> Arguments { get; } = ["-p", "/usage", "--output-format", "json"];

    public static string Build(string executablePath) =>
        "\"" + executablePath + "\" " + string.Join(' ', Arguments);
}
