using BaboJUPulse.Core.Presentation;

namespace BaboJUPulse.Tray;

/// <summary>
/// Typed setup-only entry for one committed Claude Code Account. It carries the account
/// label and exact setup presentation; it never represents a new enrollment.
/// </summary>
internal sealed record ClaudeCodeSetupReopen(
    string Alias,
    ClaudeCodeSetupPresentation Setup);
