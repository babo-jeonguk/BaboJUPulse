using System.Buffers;

namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// Owns the status line command text for the bundled helper. It only formats and parses a
/// path: the helper is never opened or executed here.
/// </summary>
public static class ClaudeCodeHelperCommand
{
    public const string HelperFileName = "BaboJUPulse.ClaudeCode.StatusLine.exe";

    private const int CanonicalIdLength = 36;

    // These end or expand inside a double-quoted argument in Git Bash or PowerShell, which
    // also treats curly double quotes as quotes.
    internal static readonly SearchValues<char> UnsafePathCharacters =
        SearchValues.Create("\"$`\u201C\u201D\u201E");

    // A path of only these characters means the same thing unquoted in both shells.
    private static readonly SearchValues<char> PlainPathCharacters = SearchValues.Create(
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789/:._-");

    // PowerShell accepts each of these as a single quote, so each one must be doubled.
    internal static readonly char[] SingleQuotes = ['\'', '\u2018', '\u2019', '\u201A', '\u201B'];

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
        if (!IsSupportedPath(path) ||
            !IsCanonicalId(generation) ||
            !IsCanonicalId(context))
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

        return $"powershell -NoProfile -Command \"& '{QuotePath(path)}' {arguments}\"";
    }

    internal static bool IsSupportedPath(string forwardslashPath) =>
        forwardslashPath.Length > 3 &&
        char.IsAsciiLetter(forwardslashPath[0]) &&
        forwardslashPath[1] == ':' &&
        forwardslashPath[2] == '/' &&
        !forwardslashPath.AsSpan().ContainsAny(UnsafePathCharacters) &&
        forwardslashPath.EndsWith($"/{HelperFileName}", StringComparison.OrdinalIgnoreCase);

    internal static bool IsPlainPath(string forwardslashPath) =>
        !forwardslashPath.AsSpan().ContainsAnyExcept(PlainPathCharacters);

    internal static bool IsPlainPathCharacter(char value) => PlainPathCharacters.Contains(value);

    internal static string QuotePath(string path) =>
        string.Concat(path.Select(static character =>
            SingleQuotes.Contains(character) ? new string(character, 2) : character.ToString()));

    internal static bool TryUnquotePath(string literal, out string path)
    {
        var builder = new System.Text.StringBuilder(literal.Length);
        for (var index = 0; index < literal.Length; index++)
        {
            var character = literal[index];
            if (!SingleQuotes.Contains(character))
            {
                _ = builder.Append(character);
                continue;
            }

            if (index + 1 >= literal.Length || literal[index + 1] != character)
            {
                path = string.Empty;
                return false;
            }

            _ = builder.Append(character);
            index++;
        }

        path = builder.ToString();
        return true;
    }
}
