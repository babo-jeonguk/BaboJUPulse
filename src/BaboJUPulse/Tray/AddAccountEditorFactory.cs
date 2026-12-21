using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Tray;

internal static class AddAccountEditorFactory
{
    internal static IEnrollmentEditor? Create(ProviderId providerId) =>
        providerId.Value switch
        {
            "codex" => new CodexEnrollmentEditor(isRebind: false),
            "claude-code" => new ClaudeCodeEnrollmentEditor(),
            "opencode-go" => new OpenCodeGoEnrollmentEditor(),
            "antigravity" => new AntigravityEnrollmentEditor(),
            _ => null,
        };
}
