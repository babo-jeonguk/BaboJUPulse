using BaboJUPulse.Core.Quotas.Antigravity;
using BaboJUPulse.Core.Quotas.ClaudeCode;
using BaboJUPulse.Core.Quotas.Codex;
using BaboJUPulse.Core.Quotas.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Tray.Enrollment;

/// <summary>The one mapping from a **Provider** to its WPF editor.</summary>
internal static class AddAccountEditorFactory
{
    internal static IEnrollmentEditor? Create(ProviderId providerId) =>
        providerId == CodexQuotaProvider.CodexProviderId ? new CodexEnrollmentEditor(isRebind: false)
        : providerId == ClaudeCodeQuotaProvider.ClaudeCodeProviderId ? new ClaudeCodeEnrollmentEditor()
        : providerId == OpenCodeGoProvider.ProviderId ? new OpenCodeGoEnrollmentEditor()
        : providerId == AntigravityQuotaProvider.AntigravityProviderId ? new AntigravityEnrollmentEditor()
        : null;
}
