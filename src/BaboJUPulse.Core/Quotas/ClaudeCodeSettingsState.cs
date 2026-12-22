namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// The exact state of the saved Claude Code status line. No file content, command text,
/// or identifier leaves the inspector.
/// </summary>
public enum ClaudeCodeSettingsState
{
    NoFile,
    NoStatusLine,
    EmptyObject,
    CurrentCommand,
    OldCommand,
    OtherStatusLine,
    Invalid,
    Unreadable,
}
