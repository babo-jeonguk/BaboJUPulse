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

    // These end or expand inside the double-quoted path in Git Bash or PowerShell.
    private static readonly char[] UnsafePathCharacters = ['"', '$', '`'];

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
                ? Setup.CommandTemplate.Replace(
                    ClaudeCodeSetupPresentation.HelperPlaceholder,
                    helper,
                    StringComparison.Ordinal)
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
    /// a local drive or cannot be quoted safely in the status line shell.
    /// </summary>
    public ClaudeCodeSetupGuide? SelectHelper(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = path.Replace('\\', '/');
        var isLocalDrivePath = normalized.Length > 3 &&
            char.IsAsciiLetter(normalized[0]) &&
            normalized[1] == ':' &&
            normalized[2] == '/';
        if (!isLocalDrivePath ||
            normalized.IndexOfAny(UnsafePathCharacters) >= 0 ||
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

    public ClaudeCodeSetupGuide MarkCopied() => this with { IsCopied = true };

    private static string CreateSettingsEntry(string command)
    {
        // Relaxed escaping keeps non-ASCII folder names readable; the text is pasted into a
        // local JSON file and is never embedded in HTML.
        var value = JsonEncodedText.Encode(command, JavaScriptEncoder.UnsafeRelaxedJsonEscaping);
        return $"\"statusLine\": {{\n  \"type\": \"command\",\n  \"command\": \"{value}\"\n}}";
    }
}
