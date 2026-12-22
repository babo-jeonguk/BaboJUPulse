using System.Buffers;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Builds the status line command text for the bundled helper. It only formats a path: the
/// helper is never opened or executed here.
/// </summary>
public static class ClaudeCodeHelperCommand
{
    public const string HelperFileName = "BaboJUPulse.ClaudeCode.StatusLine.exe";

    private const int CanonicalIdLength = 36;

    // These end or expand inside a double-quoted argument in Git Bash or PowerShell, which
    // also treats curly double quotes as quotes.
    private static readonly SearchValues<char> UnsafePathCharacters =
        SearchValues.Create("\"$`\u201C\u201D\u201E");

    // A path of only these characters means the same thing unquoted in both shells.
    private static readonly SearchValues<char> PlainPathCharacters = SearchValues.Create(
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789/:._-");

    // PowerShell accepts each of these as a single quote, so each one must be doubled.
    private static readonly char[] SingleQuotes = ['\'', '\u2018', '\u2019', '\u201A', '\u201B'];

    /// <summary>
    /// True for a GUID in exactly the hyphenated form. Parsing alone would also accept spaces
    /// and line breaks around it.
    /// </summary>
    public static bool IsCanonicalId(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Length == CanonicalIdLength && Guid.TryParseExact(value, "D", out _);
    }

    /// <summary>
    /// Returns null when an identifier is not a canonical GUID, or when the path is not the helper on a drive-letter path or cannot be
    /// quoted safely in the status line shell.
    /// </summary>
    public static string? TryCreate(string helperPath, string generation, string context)
    {
        ArgumentNullException.ThrowIfNull(helperPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(generation);
        ArgumentException.ThrowIfNullOrWhiteSpace(context);
        var path = helperPath.Replace('\\', '/');
        var isDriveLetterPath = path.Length > 3 &&
            char.IsAsciiLetter(path[0]) &&
            path[1] == ':' &&
            path[2] == '/';
        if (!isDriveLetterPath ||
            !IsCanonicalId(generation) ||
            !IsCanonicalId(context) ||
            path.AsSpan().ContainsAny(UnsafePathCharacters) ||
            !path.EndsWith($"/{HelperFileName}", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        // Claude Code runs the command in Git Bash or PowerShell. A quoted path is only a
        // string in PowerShell, so a plain path stays unquoted and any other path is
        // invoked with `&`.
        var arguments = $"--capture {generation} --context {context}";
        if (!path.AsSpan().ContainsAnyExcept(PlainPathCharacters))
        {
            return $"{path} {arguments}";
        }

        var literal = string.Concat(path.Select(static character =>
            SingleQuotes.Contains(character) ? new string(character, 2) : character.ToString()));
        return $"powershell -NoProfile -Command \"& '{literal}' {arguments}\"";
    }
}
