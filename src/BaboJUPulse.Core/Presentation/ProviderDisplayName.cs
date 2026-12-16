using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// The compact provider labels used by the Tray Popup account list. These are display
/// choices, not verified provider identity or capability claims.
/// </summary>
public static class ProviderDisplayName
{
    public static string Format(ProviderId providerId) => providerId.Value switch
    {
        "antigravity" => "Antigravity (unverified local context)",
        "claude-code" => "Claude Code (unverified local context)",
        "codex" => "Codex",
        "opencode-go" => "OpenCode Go",
        _ => providerId.Value,
    };

    public static string FormatCompact(ProviderId providerId) => providerId.Value switch
    {
        "antigravity" => "Antigravity",
        "claude-code" => "Claude Code",
        "codex" => "Codex",
        "opencode-go" => "OpenCode Go",
        _ => providerId.Value,
    };
}
