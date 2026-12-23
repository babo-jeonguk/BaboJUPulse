using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace BaboJUPulse.Core.Tests;

internal static class OpenCodeGoHttpTestSupport
{
    internal const string ConsoleRequest = "GET https://opencode.ai/console/api/go/status\n";
    internal const string UsageRequest = "GET https://opencode.ai/inference/go/v1/usage\n";

    internal static DelegatingHttpHandler CreateConsoleHandler(Func<HttpResponseMessage> console) =>
        new((request, _) => Task.FromResult(
            request.RequestUri == Core.Quotas.OpenCodeGo.OpenCodeGoProviderOptions.ConsoleStatusEndpoint
                ? console()
                : JsonResponse(OpenCodeGoTestSupport.ValidUsageJson)));

    internal static HttpMessageHandler CreateCountingHandler(int[] calls) =>
        new DelegatingHttpHandler((request, _) =>
        {
            // A read is one usage request; its Console attempt has no Go status here.
            calls[0] += request.RequestUri == Core.Quotas.OpenCodeGo.OpenCodeGoProviderOptions.UsageEndpoint ? 1 : 0;
            return Task.FromResult(JsonResponse(OpenCodeGoTestSupport.ValidUsageJson));
        });

    internal static DelegatingHttpHandler CreateJsonHandler() =>
        new((_, _) => Task.FromResult(JsonResponse(OpenCodeGoTestSupport.ValidUsageJson)));

    internal static Core.Quotas.OpenCodeGo.OpenCodeGoHttpTransport CreateTransport(
        HttpMessageHandler handler) =>
        new(OpenCodeGoTestSupport.Options(), TimeProvider.System, handler);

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

    /// <summary>One line per request, such as <c>GET https://example.invalid/</c>.</summary>
    internal string Requests { get; private set; } = string.Empty;

    internal AuthenticationHeaderValue? LastAuthorization { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _calls);
        Requests += $"{request.Method} {request.RequestUri}\n";
        LastAuthorization = request.Headers.Authorization;
        return _handler(request, cancellationToken);
    }
}
