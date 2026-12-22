using System.Buffers;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace BaboJUPulse.Core.Presentation;

public enum ClaudeCodeSetupStepState
{
    Pending,
    Current,
    Done,
}

/// <summary>
/// Immutable progress through the three Claude Code setup steps: choose the helper, copy,
/// paste. The user's choices become ready-to-paste text, so the screen does not have to
/// explain placeholder replacement or JSON escaping. The helper path is text only: it is
/// never opened, executed, or stored.
/// </summary>
public sealed record ClaudeCodeSetupGuide
{
    public const string HelperFileName = "BaboJUPulse.ClaudeCode.StatusLine.exe";

    // These end or expand inside a double-quoted argument in Git Bash or PowerShell, which
    // also treats curly double quotes as quotes.
    private static readonly SearchValues<char> UnsafePathCharacters =
        SearchValues.Create("\"$`\u201C\u201D\u201E");

    // A path of only these characters means the same thing unquoted in both shells.
    private static readonly SearchValues<char> PlainPathCharacters = SearchValues.Create(
        "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789/:._-");

    // PowerShell accepts each of these as a single quote, so each one must be doubled.
    private static readonly char[] SingleQuotes = ['\'', '\u2018', '\u2019', '\u201A', '\u201B'];

    public ClaudeCodeSetupGuide(ClaudeCodeSetupPresentation setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        Setup = setup;
    }

    public ClaudeCodeSetupPresentation Setup { get; }

    /// <summary>The chosen helper path with forward slashes, or null before a choice.</summary>
    public string? HelperPath { get; private init; }

    public bool HasExistingStatusLine { get; private init; }

    public bool IsCopied { get; private init; }

    public string HelperText => HelperPath ?? HelperFileName;

    public bool HasHelper => HelperPath is not null;

    /// <summary>False until the text names a real helper, so a placeholder is never copied.</summary>
    public bool CanCopy => Setup.IsAvailable && HasHelper;

    /// <summary>
    /// Exactly what the screen shows and Copy writes: a <c>statusLine</c> settings entry, or
    /// the bare command when an existing status line script must run it.
    /// </summary>
    public string CopyText
    {
        get
        {
            if (!Setup.IsAvailable)
            {
                return string.Empty;
            }

            var command = HelperPath is { } helper
                ? CreateCommand(Setup.CommandTemplate, helper)
                : Setup.CommandTemplate;
            return HasExistingStatusLine ? command : CreateSettingsEntry(command);
        }
    }

    public ClaudeCodeSetupStepState HelperStep =>
        HasHelper ? ClaudeCodeSetupStepState.Done : ClaudeCodeSetupStepState.Current;

    public ClaudeCodeSetupStepState CopyStep =>
        (HasHelper, IsCopied) switch
        {
            (false, _) => ClaudeCodeSetupStepState.Pending,
            (true, false) => ClaudeCodeSetupStepState.Current,
            (true, true) => ClaudeCodeSetupStepState.Done,
        };

    public ClaudeCodeSetupStepState PasteStep =>
        CopyStep == ClaudeCodeSetupStepState.Done
            ? ClaudeCodeSetupStepState.Current
            : ClaudeCodeSetupStepState.Pending;

    /// <summary>
    /// Returns the guide with the helper chosen, or null when the path is not the helper on
    /// a drive-letter path or cannot be quoted safely in the status line shell.
    /// </summary>
    public ClaudeCodeSetupGuide? SelectHelper(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = path.Replace('\\', '/');
        var isDriveLetterPath = normalized.Length > 3 &&
            char.IsAsciiLetter(normalized[0]) &&
            normalized[1] == ':' &&
            normalized[2] == '/';
        if (!isDriveLetterPath ||
            normalized.AsSpan().ContainsAny(UnsafePathCharacters) ||
            !normalized.EndsWith($"/{HelperFileName}", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return this with { HelperPath = normalized, IsCopied = false };
    }

    public ClaudeCodeSetupGuide SelectExistingStatusLine(bool hasExistingStatusLine) =>
        hasExistingStatusLine == HasExistingStatusLine
            ? this
            : this with { HasExistingStatusLine = hasExistingStatusLine, IsCopied = false };

    public ClaudeCodeSetupGuide MarkCopied() => CanCopy ? this with { IsCopied = true } : this;

    // Claude Code runs the command in Git Bash or PowerShell. A quoted path is only a string
    // in PowerShell, so a plain path stays unquoted and any other path is invoked with `&`.
    private static string CreateCommand(string template, string helper)
    {
        if (!helper.AsSpan().ContainsAnyExcept(PlainPathCharacters))
        {
            return FillHelper(template, helper);
        }

        var literal = string.Concat(helper.Select(static character =>
            SingleQuotes.Contains(character) ? new string(character, 2) : character.ToString()));
        return $"powershell -NoProfile -Command \"{FillHelper(template, $"& '{literal}'")}\"";
    }

    private static string FillHelper(string template, string helper) =>
        template.Replace(ClaudeCodeSetupPresentation.HelperPlaceholder, helper, StringComparison.Ordinal);

    private static string CreateSettingsEntry(string command)
    {
        // Relaxed escaping keeps non-ASCII folder names readable; the text is pasted into a
        // local JSON file and is never embedded in HTML.
        var value = JsonEncodedText.Encode(command, JavaScriptEncoder.UnsafeRelaxedJsonEscaping);
        return $"\"statusLine\": {{\n  \"type\": \"command\",\n  \"command\": \"{value}\"\n}}";
    }
}
