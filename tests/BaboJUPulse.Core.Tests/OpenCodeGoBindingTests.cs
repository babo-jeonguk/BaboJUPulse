using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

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
    public async Task PerRequestSecretBufferIsZeroedAfterSuccess()
    {
        var key = OpenCodeGoTestSupport.Key("oc_sk_zero_success");
        using var handler = CreateHandler();
        var reader = new RecordingProviderSecretReader(key);
        using var verifier = await OpenCodeGoTestSupport.CreateVerifierAsync(key);
        using var provider = new OpenCodeGoProvider(
            OpenCodeGoTestSupport.Options(),
            TimeProvider.System,
            verifier,
            reader,
            handler);

        _ = await ReadAsync(provider);

        Assert.NotNull(reader.LastReturned);
        Assert.All(reader.LastReturned, value => Assert.Equal(0, value));
    }

    [Fact]
    public async Task PerRequestSecretBufferIsZeroedAfterTransportFailure()
    {
        var key = OpenCodeGoTestSupport.Key("oc_sk_zero_failure");
        using var handler = CreateFailureHandler();
        var reader = new RecordingProviderSecretReader(key);
        using var verifier = await OpenCodeGoTestSupport.CreateVerifierAsync(key);
        using var provider = new OpenCodeGoProvider(
            OpenCodeGoTestSupport.Options(),
            TimeProvider.System,
            verifier,
            reader,
            handler);

        _ = await ReadAsync(provider);

        Assert.NotNull(reader.LastReturned);
        Assert.All(reader.LastReturned, value => Assert.Equal(0, value));
    }

    [Fact]
    public async Task PerRequestSecretBufferIsZeroedAfterCancellation()
    {
        var buffer = await ReadThenCancelAsync(OpenCodeGoTestSupport.Key("oc_sk_zero_cancel"));

        Assert.NotNull(buffer);
        Assert.All(buffer, value => Assert.Equal(0, value));
    }

    private static async Task<byte[]?> ReadThenCancelAsync(byte[] key)
    {
        using var handler = CreateDelayedHandler();
        var reader = new RecordingProviderSecretReader(key);
        using var verifier = await OpenCodeGoTestSupport.CreateVerifierAsync(key);
        using var provider = new OpenCodeGoProvider(
            OpenCodeGoTestSupport.Options(),
            TimeProvider.System,
            verifier,
            reader,
            handler);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        try
        {
            _ = await ReadAsync(provider, cancellation.Token);
        }
        catch (OperationCanceledException)
        {
        }

        return reader.LastReturned;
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

    private static DelegatingHttpHandler CreateFailureHandler() =>
        new((_, _) => Task.FromResult(OpenCodeGoHttpTestSupport.EmptyResponse(
            System.Net.HttpStatusCode.InternalServerError)));

    private static DelegatingHttpHandler CreateDelayedHandler() =>
        new(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return OpenCodeGoHttpTestSupport.JsonResponse(OpenCodeGoTestSupport.ValidUsageJson);
        });

    private static Task<QuotaReadResult> ReadAsync(OpenCodeGoProvider provider) =>
        ReadAsync(provider, CancellationToken.None);

    private static Task<QuotaReadResult> ReadAsync(
        OpenCodeGoProvider provider,
        CancellationToken cancellationToken) =>
        provider.ReadQuotaAsync(OpenCodeGoTestSupport.CreateAccount(), cancellationToken);
}
