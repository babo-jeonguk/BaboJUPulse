using System.Net;
using BaboJUPulse.Core.Providers.OpenCodeGo;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class OpenCodeGoHttpBoundaryTests
{
    private const string ConsoleThenUsage =
        OpenCodeGoHttpTestSupport.ConsoleRequest + OpenCodeGoHttpTestSupport.UsageRequest;

    [Fact]
    public async Task RequestsUseOnlyTheFixedGetsWithBearerAuthorization()
    {
        using var handler = new DelegatingHttpHandler(
            (_, _) => Task.FromResult(OpenCodeGoHttpTestSupport.JsonResponse(
                OpenCodeGoTestSupport.ValidUsageJson)));

        var result = await OpenCodeGoTestSupport.ReadAsync(
            OpenCodeGoTestSupport.Key("oc_sk_request_key_0123456789"),
            handler);

        Assert.True(result.IsSuccess);
        Assert.Equal(ConsoleThenUsage, handler.Requests);
        Assert.Equal(
            ["Bearer oc_sk_request_key_0123456789", "Bearer oc_sk_request_key_0123456789"],
            handler.Authorizations);
    }

    [Fact]
    public async Task RedirectIsNotFollowed()
    {
        using var handler = new DelegatingHttpHandler((_, _) =>
        {
            var response = OpenCodeGoHttpTestSupport.EmptyResponse(HttpStatusCode.Found);
            response.Headers.Location = new Uri("https://example.invalid/steal");
            return Task.FromResult(response);
        });

        var result = await OpenCodeGoTestSupport.ReadAsync(
            OpenCodeGoTestSupport.Key("oc_sk_redirect"),
            handler);

        Assert.Equal(QuotaFailureKind.Unsupported, result.Failure?.Kind);
        Assert.Equal(ConsoleThenUsage, handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, QuotaFailureKind.AuthRequired)]
    [InlineData(HttpStatusCode.Forbidden, QuotaFailureKind.PermissionDenied)]
    [InlineData(HttpStatusCode.RequestTimeout, QuotaFailureKind.Transient)]
    [InlineData(HttpStatusCode.TooManyRequests, QuotaFailureKind.Transient)]
    [InlineData(HttpStatusCode.InternalServerError, QuotaFailureKind.Transient)]
    [InlineData(HttpStatusCode.BadRequest, QuotaFailureKind.Unsupported)]
    [InlineData(HttpStatusCode.NotFound, QuotaFailureKind.Unsupported)]
    public async Task HttpFailuresMapToProviderIndependentKinds(
        HttpStatusCode status,
        QuotaFailureKind expected)
    {
        using var handler = new DelegatingHttpHandler(
            (_, _) => Task.FromResult(OpenCodeGoHttpTestSupport.EmptyResponse(status)));

        var result = await OpenCodeGoTestSupport.ReadAsync(
            OpenCodeGoTestSupport.Key("oc_sk_status"),
            handler);

        Assert.Equal(expected, result.Failure?.Kind);
    }

    [Fact]
    public async Task RetryAfterIsPreservedForTransientFailure()
    {
        using var handler = new DelegatingHttpHandler(
            (_, _) => Task.FromResult(OpenCodeGoHttpTestSupport.JsonResponse(
                """{"type":"error"}""",
                HttpStatusCode.TooManyRequests,
                TimeSpan.FromSeconds(90))));

        var result = await OpenCodeGoTestSupport.ReadAsync(
            OpenCodeGoTestSupport.Key("oc_sk_retry"),
            handler);

        Assert.Equal(QuotaFailureKind.Transient, result.Failure?.Kind);
        Assert.Equal(TimeSpan.FromSeconds(90), result.Failure?.RetryAfter);
    }

    [Fact]
    public async Task UnreasonableRetryAfterSuspendsExplicitly()
    {
        using var handler = new DelegatingHttpHandler(
            (_, _) => Task.FromResult(OpenCodeGoHttpTestSupport.JsonResponse(
                """{"type":"error"}""",
                HttpStatusCode.TooManyRequests,
                TimeSpan.FromDays(60))));

        var result = await OpenCodeGoTestSupport.ReadAsync(
            OpenCodeGoTestSupport.Key("oc_sk_long_retry"),
            handler);

        Assert.Equal(QuotaFailureKind.Deferred, result.Failure?.Kind);
        Assert.Null(result.Failure?.RetryAfter);
    }

    [Fact]
    public async Task OversizeResponseIsMalformed()
    {
        using var handler = new DelegatingHttpHandler(
            (_, _) => Task.FromResult(OpenCodeGoHttpTestSupport.JsonResponse(
                new string('x', 2048))));

        var result = await OpenCodeGoTestSupport.ReadAsync(
            OpenCodeGoTestSupport.Key("oc_sk_oversize"),
            handler,
            new OpenCodeGoProviderOptions(maximumResponseBytes: 1024));

        Assert.Equal(QuotaFailureKind.Malformed, result.Failure?.Kind);
    }

    [Fact]
    public async Task TimeoutIsTransient()
    {
        using var handler = DelayedHandler();

        var result = await OpenCodeGoTestSupport.ReadAsync(
            OpenCodeGoTestSupport.Key("oc_sk_timeout"),
            handler,
            OpenCodeGoTestSupport.Options(operationTimeout: TimeSpan.FromMilliseconds(100)));

        Assert.Equal(QuotaFailureKind.Transient, result.Failure?.Kind);
    }

    [Fact]
    public async Task CallerCancellationPropagates()
    {
        using var handler = DelayedHandler();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => OpenCodeGoTestSupport.ReadAsync(
                OpenCodeGoTestSupport.Key("oc_sk_cancel"),
                handler,
                options: null,
                cancellation.Token));
    }

    private static DelegatingHttpHandler DelayedHandler() =>
        new(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return OpenCodeGoHttpTestSupport.JsonResponse(OpenCodeGoTestSupport.ValidUsageJson);
        });
}
