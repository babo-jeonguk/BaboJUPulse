using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class OpenCodeGoEnrollmentTests
{
    [Fact]
    public async Task EnrollmentIsKeyBoundAndDoesNotInventIdentityOrPlan()
    {
        var key = OpenCodeGoTestSupport.Key("oc_sk_enrollment_key");

        var enrollment = await OpenCodeGoTestSupport.EnrollAsync(
            key,
            OpenCodeGoTestSupport.ValidUsageJson);

        Assert.Equal(OpenCodeGoProvider.ProviderId, enrollment.ProviderId);
        Assert.Equal(QuotaAuthorizationKind.UserSuppliedKey, enrollment.AuthorizationKind);
        Assert.Null(enrollment.PlanLabel);
        Assert.DoesNotContain(
            "oc_sk_enrollment_key",
            enrollment.BindingMaterial.ToString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task CompositionRequiresConsentBeforeCreatingATransport()
    {
        var handlerCalls = new int[1];
        var composition = new OpenCodeGoProviderComposition(
            TimeProvider.System,
            () => OpenCodeGoHttpTestSupport.CreateCountingHandler(handlerCalls));

        var result = await composition.EnrollAsync(
            CreateRequest(consentGranted: false),
            OpenCodeGoTestSupport.Key("oc_sk_consent"),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(0, handlerCalls[0]);
    }

    [Fact]
    public async Task CompositionRejectsNonSecretProviderSettings()
    {
        var handlerCalls = new int[1];
        var composition = new OpenCodeGoProviderComposition(
            TimeProvider.System,
            () => OpenCodeGoHttpTestSupport.CreateCountingHandler(handlerCalls));
        var request = new AccountEnrollmentRequest(
            "OpenCode Go",
            consentGranted: true,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["unexpected"] = "value",
            });

        var result = await composition.EnrollAsync(
            request,
            OpenCodeGoTestSupport.Key("oc_sk_settings"),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(0, handlerCalls[0]);

        var withoutSettings = await composition.EnrollAsync(
            CreateRequest(consentGranted: true),
            OpenCodeGoTestSupport.Key("oc_sk_settings"),
            CancellationToken.None);
        Assert.True(withoutSettings.IsSuccess);
    }

    private static AccountEnrollmentRequest CreateRequest(bool consentGranted) =>
        new(
            "OpenCode Go",
            consentGranted,
            new Dictionary<string, string>(StringComparer.Ordinal));
}
