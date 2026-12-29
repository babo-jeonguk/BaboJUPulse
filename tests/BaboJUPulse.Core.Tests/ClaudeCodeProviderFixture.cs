using System.Security.Cryptography;
using BaboJUPulse.Core.Providers.ClaudeCode;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>One Claude Code folder, its composition, and the key its account is bound with.</summary>
internal sealed class ClaudeCodeProviderFixture : IDisposable
{
    internal static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal ClaudeCodeTestChild Child { get; } = new();

    internal byte[] Key { get; } = RandomNumberGenerator.GetBytes(32);

    internal static ClaudeCodeProviderComposition CreateComposition(Func<string?>? findExecutable = null) =>
        new(
            new ManualTimeProvider(Start),
            findExecutable ?? (static () => ClaudeCodeTestChild.ExecutablePath),
            captureRootDirectory: null);

    internal static async Task<QuotaReadResult> ReadAsync(AccountConfiguration configuration, byte[] key)
    {
        using var verifier = new HmacQuotaBindingVerifier(key, configuration.BindingFingerprint);
        return await CreateComposition()
            .CreateProvider(configuration, verifier)
            .ReadQuotaAsync(configuration.CreateQuotaAccount(), CancellationToken.None);
    }

    internal static Dictionary<string, string> Settings(string folder) => new(StringComparer.Ordinal)
    {
        [ClaudeCodeProviderComposition.ConfigDirectoryKey] = folder,
    };

    internal AccountEnrollmentRequest Request(bool consentGranted = true) =>
        new("Claude Code", consentGranted, Settings(Child.Folder));

    internal async Task<QuotaEnrollment> EnrollAsync() =>
        (await CreateComposition().EnrollAsync(Request(), CancellationToken.None)).Enrollment ??
        throw new InvalidOperationException("The Claude Code test enrollment failed.");

    internal AccountConfiguration Configuration(QuotaEnrollment enrollment) =>
        new()
        {
            AccountId = Guid.NewGuid(),
            ProviderId = enrollment.ProviderId.Value,
            Alias = "Claude Code",
            Enabled = true,
            ProviderSettings = enrollment.ProviderSettings,
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = QuotaBindingFingerprint.Create(Key, enrollment.BindingMaterial),
            AuthorizationKind = enrollment.AuthorizationKind,
        };

    public void Dispose() => Child.Dispose();
}
