using System.Net;
using System.Net.Http.Headers;
using System.Text;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.OpenCodeGo;

namespace BaboJUPulse.Core.Tests;

internal static class OpenCodeGoTestSupport
{
    internal static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal const string ValidUsageJson = """
        {
          "usage": {
            "rolling": { "status": "ok", "percent": 30, "resetsAt": "2026-11-21T15:00:00.000Z" },
            "weekly": { "status": "rate-limited", "percent": 100, "resetsAt": "2026-11-23T00:00:00.000Z" },
            "monthly": { "status": "ok", "percent": 50, "resetsAt": "2026-12-01T00:00:00.000Z" }
          }
        }
        """;

    internal static QuotaAccount CreateAccount() =>
        new(
            QuotaAccountId.New(),
            OpenCodeGoProvider.ProviderId,
            "OpenCode Go account",
            QuotaAuthorizationKind.UserSuppliedKey);

    internal static byte[] Key(string value)
    {
        var padded = value.Length >= QuotaBindingFingerprint.MinimumKeyBytes
            ? value
            : value.PadRight(QuotaBindingFingerprint.MinimumKeyBytes, 'x');
        return Encoding.UTF8.GetBytes(padded);
    }

    internal static OpenCodeGoProviderOptions Options(
        TimeSpan? operationTimeout = null,
        int? maximumResponseBytes = null) =>
        new(
            operationTimeout ?? TimeSpan.FromSeconds(5),
            connectTimeout: TimeSpan.FromSeconds(1),
            maximumResponseBytes);

    internal static async Task<HmacQuotaBindingVerifier> CreateVerifierAsync(
        byte[] key,
        string enrollmentJson = ValidUsageJson)
    {
        var enrollment = await EnrollAsync(key, enrollmentJson);
        return CreateVerifier(key, enrollment.BindingMaterial);
    }

    internal static async Task<QuotaReadResult> ReadAsync(
        byte[] key,
        HttpMessageHandler handler,
        OpenCodeGoProviderOptions? options = null) =>
        await ReadAsync(key, handler, options, CancellationToken.None);

    internal static async Task<QuotaReadResult> ReadAsync(
        byte[] key,
        HttpMessageHandler handler,
        OpenCodeGoProviderOptions? options,
        CancellationToken cancellationToken)
    {
        using var verifier = await CreateVerifierAsync(key);
        using var provider = CreateReadProvider(key, verifier, handler, options);
        return await provider.ReadQuotaAsync(CreateAccount(), cancellationToken);
    }

    internal static OpenCodeGoProvider CreateReadProvider(
        byte[] key,
        IQuotaBindingVerifier verifier,
        HttpMessageHandler handler,
        OpenCodeGoProviderOptions? options = null) =>
        new(
            options ?? Options(),
            TimeProvider.System,
            verifier,
            key,
            handler);

    internal static async Task<QuotaEnrollment> EnrollAsync(byte[] key, string json)
    {
        using var handler = new DelegatingHttpHandler(
            (_, _) => Task.FromResult(JsonResponse(json)));
        using var provider = new OpenCodeGoProvider(
            Options(),
            TimeProvider.System,
            bindingVerifier: null,
            key,
            handler);
        var result = await provider.EnrollAsync(CancellationToken.None);
        return result.Enrollment ??
            throw new InvalidOperationException("The test enrollment failed.");
    }

    private static HmacQuotaBindingVerifier CreateVerifier(
        byte[] key,
        QuotaBindingMaterial material) =>
        new(key, QuotaBindingFingerprint.Create(key, material));

    internal static HttpResponseMessage JsonResponse(
        string body,
        HttpStatusCode status = HttpStatusCode.OK,
        TimeSpan? retryAfter = null)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (retryAfter is { } delay)
        {
            response.Headers.RetryAfter = new RetryConditionHeaderValue(delay);
        }

        return response;
    }

    internal static HttpResponseMessage EmptyResponse(HttpStatusCode status)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(string.Empty),
        };
        return response;
    }
}

internal sealed class DelegatingHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;
    private int _calls;

    internal DelegatingHttpHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
    {
        _handler = handler;
    }

    internal int Calls => Volatile.Read(ref _calls);

    internal HttpMethod? LastMethod { get; private set; }

    internal Uri? LastUri { get; private set; }

    internal AuthenticationHeaderValue? LastAuthorization { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _calls);
        LastMethod = request.Method;
        LastUri = request.RequestUri;
        LastAuthorization = request.Headers.Authorization;
        return _handler(request, cancellationToken);
    }
}
