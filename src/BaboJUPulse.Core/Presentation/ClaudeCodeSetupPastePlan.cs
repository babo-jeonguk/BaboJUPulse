using System.Text.Encodings.Web;
using System.Text.Json;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

public enum ClaudeCodeSetupEdit
{
    None,
    WholeDocument,
    BetweenBraces,
    BeforeFirstMember,
    ReplaceCommandValue,
    AppendToOwnScript,
}

/// <summary>
/// One semantic paste plan: the edit operation, the exact text, and the title always come
/// together from the same payload shape. The visible hints derive only from the edit.
/// </summary>
public sealed record ClaudeCodeSetupPastePlan
{
    private ClaudeCodeSetupPastePlan(
        ClaudeCodeSetupEdit edit,
        string text,
        string title)
    {
        Edit = edit;
        Text = text;
        Title = title;
    }

    public ClaudeCodeSetupEdit Edit { get; }

    public string Text { get; }

    public string Title { get; }

    public bool CanCopy => Text.Length > 0;

    public bool PastesInsideBraces =>
        Edit is ClaudeCodeSetupEdit.BetweenBraces or ClaudeCodeSetupEdit.BeforeFirstMember;

    public bool ShowsCommandKey => Edit == ClaudeCodeSetupEdit.ReplaceCommandValue;

    public bool UsesStatusLineScript => Edit == ClaudeCodeSetupEdit.AppendToOwnScript;

    public bool IsCompatibleWith(ClaudeCodeSetupPastePlan other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Edit == other.Edit &&
            string.Equals(Text, other.Text, StringComparison.Ordinal);
    }

    public static ClaudeCodeSetupPastePlan Create(
        ClaudeCodeSetupPresentation setup,
        ClaudeCodeSettingsState? state,
        ClaudeCodeSetupLayout? choice,
        bool connected)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (!setup.IsAvailable)
        {
            return None(string.Empty);
        }

        if (OffersLayoutChoice(setup, state, connected))
        {
            return CreateForChoice(setup, choice);
        }

        if (connected &&
            (state is null or ClaudeCodeSettingsState.Invalid or ClaudeCodeSettingsState.Unreadable))
        {
            // The first receipt ends the watch, so no later check would replace a pending title.
            return None("Paste and save");
        }

        return CreateForState(setup, state);
    }

    internal static bool OffersLayoutChoice(
        ClaudeCodeSetupPresentation setup,
        ClaudeCodeSettingsState? state,
        bool connected) =>
        setup.IsAvailable &&
        !connected &&
        (state == ClaudeCodeSettingsState.Unreadable ||
         (state is null && !setup.HasSettingsFolder));

    private static ClaudeCodeSetupPastePlan CreateForChoice(
        ClaudeCodeSetupPresentation setup,
        ClaudeCodeSetupLayout? choice) =>
        choice switch
        {
            ClaudeCodeSetupLayout.EmptyFile => new(
                ClaudeCodeSetupEdit.WholeDocument,
                CreateSettingsDocument(setup.Command),
                "Replace everything in the file and save"),
            ClaudeCodeSetupLayout.HasSettings => new(
                ClaudeCodeSetupEdit.BeforeFirstMember,
                $"{CreateSettingsEntry(setup.Command)},",
                "Paste after the first { and save"),
            ClaudeCodeSetupLayout.HasStatusLine => new(
                ClaudeCodeSetupEdit.AppendToOwnScript,
                setup.Command,
                "Add to your status line script"),
            _ => None(string.Empty),
        };

    private static ClaudeCodeSetupPastePlan CreateForState(
        ClaudeCodeSetupPresentation setup,
        ClaudeCodeSettingsState? state) =>
        state switch
        {
            ClaudeCodeSettingsState.NoFile => new(
                ClaudeCodeSetupEdit.WholeDocument,
                CreateSettingsDocument(setup.Command),
                "Paste into the empty file and save"),
            ClaudeCodeSettingsState.EmptyObject => new(
                ClaudeCodeSetupEdit.BetweenBraces,
                CreateSettingsEntry(setup.Command),
                "Paste between { and } and save"),
            ClaudeCodeSettingsState.NoStatusLine => new(
                ClaudeCodeSetupEdit.BeforeFirstMember,
                $"{CreateSettingsEntry(setup.Command)},",
                "Paste after the first { and save"),
            ClaudeCodeSettingsState.OldCommand => new(
                ClaudeCodeSetupEdit.ReplaceCommandValue,
                CreateJsonString(setup.Command),
                "Replace the old command and save"),
            ClaudeCodeSettingsState.OtherStatusLine => new(
                ClaudeCodeSetupEdit.AppendToOwnScript,
                setup.Command,
                "Add to your status line script"),
            ClaudeCodeSettingsState.Invalid => None("Fix the file and save"),
            ClaudeCodeSettingsState.Unreadable => None(string.Empty),
            ClaudeCodeSettingsState.CurrentCommand => None("Saved in settings.json"),
            _ => None("Checking settings.json"),
        };

    private static ClaudeCodeSetupPastePlan None(string title) =>
        new(ClaudeCodeSetupEdit.None, string.Empty, title);

    private static string CreateSettingsDocument(string command) =>
        $"{{\n{CreateSettingsEntry(command)}\n}}";

    private static string CreateSettingsEntry(string command)
    {
        // Relaxed escaping keeps non-ASCII folder names readable; the text is pasted into a
        // local JSON file and is never embedded in HTML.
        var value = Encode(command);
        return $"  \"statusLine\": {{\n    \"type\": \"command\",\n    \"command\": \"{value}\"\n  }}";
    }

    private static string CreateJsonString(string command) => $"\"{Encode(command)}\"";

    private static string Encode(string value) =>
        JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString();
}
