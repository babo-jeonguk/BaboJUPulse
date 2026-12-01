using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Core.Tests;

public sealed class OpenCodeGoBindingTests
{
    [Fact]
    public async Task ChangedKeyFailsBeforeAnyRequest()
    {
        var enrolledKey = OpenCodeGoTestSupport.Key("oc_sk_enrolled");
        using var verifier = await OpenCodeGoTestSupport.CreateVerifierAsync(enrolledKey);
        using var handler = CreateHandler();
        using var provider = OpenCodeGoTestSupport.CreateReadProvider(
            OpenCodeGoTestSupport.Key("oc_sk_changed"),
            verifier,
            handler);

        var result = await ReadAsync(provider);

        Assert.Equal(QuotaFailureKind.AccountMismatch, result.Failure?.Kind);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task MissingKeyFailsClosedWithoutAnyRequest()
    {
        using var handler = CreateHandler();
        using var provider = new OpenCodeGoProvider(
            OpenCodeGoTestSupport.Options(),
            TimeProvider.System,
            bindingVerifier: null,
            EmptyProviderSecretReader.Instance,
            handler);

        var result = await ReadAsync(provider);

        Assert.Equal(QuotaFailureKind.BindingUnavailable, result.Failure?.Kind);
        Assert.Equal(0, handler.Calls);
    }

    private static DelegatingHttpHandler CreateHandler() =>
        new((_, _) => Task.FromResult(OpenCodeGoHttpTestSupport.JsonResponse(
            OpenCodeGoTestSupport.ValidUsageJson)));

    private static Task<QuotaReadResult> ReadAsync(OpenCodeGoProvider provider) =>
        provider.ReadQuotaAsync(OpenCodeGoTestSupport.CreateAccount(), CancellationToken.None);
}
