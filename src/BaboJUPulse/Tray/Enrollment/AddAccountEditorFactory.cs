using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.Providers.Codex;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Tray.Enrollment;

internal static class AddAccountEditorFactory
{
    internal static IEnrollmentEditor? Create(ProviderId providerId) =>
        providerId == CodexQuotaProvider.CodexProviderId ? new CodexEnrollmentEditor(isRebind: false)
        : providerId == ClaudeCodeQuotaProvider.ClaudeCodeProviderId ? new ClaudeCodeEnrollmentEditor()
        : providerId == OpenCodeGoProvider.ProviderId ? new OpenCodeGoEnrollmentEditor()
        : providerId == AntigravityProviderComposition.AntigravityProviderId ? new AntigravityEnrollmentEditor()
        : null;
}
