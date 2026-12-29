using System.Net;
using System.Net.Http.Headers;
using System.Text;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.OpenCodeGo;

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
/// The OpenCode Go transport boundary. The fixed destinations, GET method, bearer header,
/// redirect/cookie/proxy policy, response bound, timeouts, and status mapping stay here;
/// the provider owns key binding. The Console status is read first, because the usage
/// endpoint rounds each percentage down. Any Console failure falls through to the usage
/// endpoint, which decides what an error of the key means.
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
            return await ReadConsoleAsync(providerSecret, timeout.Token).ConfigureAwait(false)
                ?? await ReadUsageAsync(providerSecret, timeout.Token).ConfigureAwait(false);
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

    private async Task<OpenCodeGoUsageFetch?> ReadConsoleAsync(
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(OpenCodeGoProviderOptions.ConsoleTimeout);

        try
        {
            using var response = await SendAsync(
                OpenCodeGoProviderOptions.ConsoleStatusEndpoint,
                providerSecret,
                timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var fetch = await OpenCodeGoResponseReader
                .ReadAsync(
                    response,
                    _options.MaximumResponseBytes,
                    OpenCodeGoConsoleMapper.Map,
                    timeout.Token)
                .ConfigureAwait(false);
            return fetch.Failure is null ? fetch : null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception exception) when (
            exception is HttpRequestException or IOException or OpenCodeGoProtocolException or InvalidOperationException)
        {
            return null;
        }
    }

    private async Task<OpenCodeGoUsageFetch> ReadUsageAsync(
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken)
    {
        using var response = await SendAsync(
            OpenCodeGoProviderOptions.UsageEndpoint,
            providerSecret,
            cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return OpenCodeGoUsageFetch.Failed(
                OpenCodeGoFailureMapper.Map(response, _timeProvider));
        }

        return await OpenCodeGoResponseReader
            .ReadAsync(
                response,
                _options.MaximumResponseBytes,
                OpenCodeGoUsageMapper.Map,
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(
        Uri endpoint,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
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
