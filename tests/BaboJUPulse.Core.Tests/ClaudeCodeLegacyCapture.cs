using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>The account record and capture files that a release before the direct read left.</summary>
internal sealed class ClaudeCodeLegacyCapture
{
    internal ClaudeCodeLegacyCapture(string root) =>
        Paths = PassiveCapturePaths.Create(root, Generation, PassiveCaptureLayout.ClaudeCode);

    internal Guid Generation { get; } = Guid.NewGuid();

    internal Guid Context { get; } = Guid.NewGuid();

    internal PassiveCapturePaths Paths { get; }

    internal Dictionary<string, string> Settings => new(StringComparer.Ordinal)
    {
        [ClaudeCodeProviderComposition.CaptureGenerationKey] = Generation.ToString("D"),
        [ClaudeCodeProviderComposition.CaptureContextKey] = Context.ToString("D"),
    };

    internal void Write(Guid? markerGeneration = null)
    {
        Directory.CreateDirectory(Paths.GenerationDirectory);
        File.WriteAllText(
            Paths.MarkerPath,
            $$"""{"version":1,"generation":"{{markerGeneration ?? Generation:D}}","contextMarker":"{{Context:D}}"}""");
        File.WriteAllText(Paths.SnapshotPath, "{}");
    }

    internal static AccountConfiguration Configuration(IReadOnlyDictionary<string, string> settings) =>
        new()
        {
            AccountId = Guid.NewGuid(),
            ProviderId = ClaudeCodeQuotaProvider.ClaudeCodeProviderId.Value,
            Alias = "Claude Code",
            Enabled = true,
            ProviderSettings = settings,
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=",
            AuthorizationKind = QuotaAuthorizationKind.LocalCapture,
        };
}
