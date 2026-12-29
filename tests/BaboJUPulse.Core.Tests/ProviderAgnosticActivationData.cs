using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal static class ProviderAgnosticActivationData
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal static QuotaAccount CreateAccount() =>
        new(
            QuotaAccountId.New(),
            new ProviderId("fake"),
            "Fake account",
            QuotaAuthorizationKind.DelegatedProviderLogin);

    internal static QuotaObservation CreateObservation(QuotaAccount account) =>
        new(
            account,
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.Passive),
            Start,
            Start,
            [
                new QuotaWindow(
                    "arbitrary-window",
                    "Arbitrary window",
                    QuotaWindowDirection.Remaining,
                    QuotaWindowValueKind.Amount,
                    17m,
                    "units",
                    resetsAt: null,
                    duration: null),
            ],
            bankedResets: null,
            planLabel: "Fake plan");

    internal static AccountConfiguration CreateConfiguration(QuotaAccount account, byte[] key) =>
        new()
        {
            AccountId = account.AccountId.Value,
            ProviderId = account.ProviderId.Value,
            Alias = account.Alias,
            Enabled = true,
            ProviderSettings = new Dictionary<string, string>(StringComparer.Ordinal),
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = QuotaBindingFingerprint.Create(
                key,
                QuotaBindingMaterial.FromStableParts("fake", "binding")),
            AuthorizationKind = account.AuthorizationKind,
        };
}
