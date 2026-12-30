using BaboJUPulse.Core.Providers.Antigravity;
using BaboJUPulse.Core.Providers.Shared.PassiveCapture;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>The account record and capture files that the status line source of an earlier build left.</summary>
internal sealed class AntigravityLegacyCapture
{
    private const string Salt = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
    private const string Identity = "00000000000000000000000000000000";

    internal AntigravityLegacyCapture(string root) =>
        Paths = PassiveCapturePaths.Create(root, Generation, PassiveCaptureLayout.Antigravity);

    internal Guid Generation { get; } = Guid.NewGuid();

    internal Guid Context { get; } = Guid.NewGuid();

    internal PassiveCapturePaths Paths { get; }

    internal Dictionary<string, string> Settings => new(StringComparer.Ordinal)
    {
        [AntigravityProviderComposition.CaptureGenerationKey] = Generation.ToString("D"),
        [AntigravityProviderComposition.CaptureContextKey] = Context.ToString("D"),
        ["identitySalt"] = Salt,
        ["identityMarker"] = Identity,
    };

    internal void Write(Guid? markerContext = null, string salt = Salt, string identity = Identity)
    {
        Directory.CreateDirectory(Paths.GenerationDirectory);
        File.WriteAllText(
            Paths.MarkerPath,
            $$"""
            {"version":1,"generation":"{{Generation:D}}","contextMarker":"{{markerContext ?? Context:D}}",
             "identitySalt":"{{salt}}","identityMarker":"{{identity}}"}
            """);
        File.WriteAllText(Paths.SnapshotPath, "{}");
    }

    internal AccountConfiguration Configuration(bool enabled) =>
        new()
        {
            AccountId = Guid.NewGuid(),
            ProviderId = "antigravity",
            Alias = "Antigravity",
            Enabled = enabled,
            ProviderSettings = Settings,
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=",
            AuthorizationKind = QuotaAuthorizationKind.LocalCapture,
        };
}
