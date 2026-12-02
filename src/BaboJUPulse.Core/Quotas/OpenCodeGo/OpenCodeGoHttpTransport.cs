using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace BaboJUPulse.Core.Quotas.OpenCodeGo;

internal sealed record OpenCodeGoUsageFetch(
    IReadOnlyList<QuotaWindow> Windows,
    QuotaReadFailure? Failure)
{
    internal static OpenCodeGoUsageFetch Success(IReadOnlyList<QuotaWindow> windows) =>
        new(windows, null);

    internal static OpenCodeGoUsageFetch Failed(QuotaReadFailure failure) =>
        new(Array.Empty<QuotaWindow>(), failure);
}

/// <summary>
/// The OpenCode Go transport boundary. The fixed destination, GET method, bearer header,
/// redirect/cookie/proxy policy, response bound, timeout, and status mapping stay here;
/// the provider owns key binding and maps a successful usage document.
/// </summary>
internal sealed class OpenCodeGoHttpTransport : IDisposable
{
    private readonly OpenCodeGoProviderOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly HttpClient _httpClient;
    private readonly HttpMessageHandler? _ownedHandler;
    private bool _disposed;

    internal OpenCodeGoHttpTransport(
        OpenCodeGoProviderOptions options,
        TimeProvider timeProvider,
        HttpMessageHandler? handler)
    {
        _options = options;
        _timeProvider = timeProvider;
        _httpClient = CreateHttpClient(options, handler, out _ownedHandler);
    }

    internal async Task<OpenCodeGoUsageFetch> FetchAsync(
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.OperationTimeout);

        try
        {
            using var response = await SendAsync(providerSecret, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return OpenCodeGoUsageFetch.Failed(
                    OpenCodeGoFailureMapper.Map(response, _timeProvider));
            }

            return await OpenCodeGoResponseReader
                .ReadAsync(response, _options.MaximumResponseBytes, timeout.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failed(QuotaFailureKind.Transient);
        }
        catch (HttpRequestException)
        {
            return Failed(QuotaFailureKind.Transient);
        }
        catch (IOException)
        {
            return Failed(QuotaFailureKind.Transient);
        }
        catch (OpenCodeGoProtocolException exception)
        {
            return Failed(exception.Kind);
        }
        catch (FormatException)
        {
            return Failed(QuotaFailureKind.Malformed);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, OpenCodeGoProviderOptions.UsageEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            Encoding.UTF8.GetString(providerSecret.Span));
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
        request.Headers.UserAgent.ParseAdd("BaboJUPulse/0.1");
        return await _httpClient
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
    }

    private static OpenCodeGoUsageFetch Failed(QuotaFailureKind kind) =>
        OpenCodeGoUsageFetch.Failed(new QuotaReadFailure(kind));

    private static HttpClient CreateHttpClient(
        OpenCodeGoProviderOptions options,
        HttpMessageHandler? handler,
        out HttpMessageHandler? ownedHandler)
    {
        if (handler is not null)
        {
            ownedHandler = null;
            return new HttpClient(handler, disposeHandler: true)
            {
                Timeout = Timeout.InfiniteTimeSpan,
            };
        }

        var sockets = (SocketsHttpHandler)CreateHandler(options);

        try
        {
            var client = new HttpClient(sockets, disposeHandler: false)
            {
                Timeout = Timeout.InfiniteTimeSpan,
            };
            ownedHandler = sockets;
            return client;
        }
        catch
        {
            sockets.Dispose();
            throw;
        }
    }

    internal static HttpMessageHandler CreateHandler(OpenCodeGoProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = options.ConnectTimeout,
        };
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _httpClient.Dispose();
        _ownedHandler?.Dispose();
    }
}
