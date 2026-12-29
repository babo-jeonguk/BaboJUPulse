using System.Text.Json;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.OpenCodeGo;

/// <summary>
/// Reads a bounded successful response and maps its document. Oversize bodies and
/// invalid JSON fail closed without exposing the raw document.
/// </summary>
internal static class OpenCodeGoResponseReader
{
    internal static async Task<OpenCodeGoUsageFetch> ReadAsync(
        HttpResponseMessage response,
        int maximumBytes,
        Func<JsonElement, IReadOnlyList<QuotaWindow>> map,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        var body = await ReadBoundedBodyAsync(
            response.Content,
            maximumBytes,
            cancellationToken).ConfigureAwait(false);
        return Parse(body, map);
    }

    private static OpenCodeGoUsageFetch Parse(
        byte[] body,
        Func<JsonElement, IReadOnlyList<QuotaWindow>> map)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return OpenCodeGoUsageFetch.Success(map(document.RootElement));
        }
        catch (JsonException)
        {
            return Failed(QuotaFailureKind.Malformed);
        }
        catch (OpenCodeGoProtocolException exception)
        {
            return Failed(exception.Kind);
        }
    }

    private static async Task<byte[]> ReadBoundedBodyAsync(
        HttpContent content,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is { } length && length > maximumBytes)
        {
            throw Oversize();
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            if (buffer.Length + read > maximumBytes)
            {
                throw Oversize();
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }

        return buffer.ToArray();
    }

    private static OpenCodeGoProtocolException Oversize() =>
        new(
            QuotaFailureKind.Malformed,
            "The OpenCode Go usage response exceeded the allowed size.");

    private static OpenCodeGoUsageFetch Failed(QuotaFailureKind kind) =>
        OpenCodeGoUsageFetch.Failed(new QuotaReadFailure(kind));
}
