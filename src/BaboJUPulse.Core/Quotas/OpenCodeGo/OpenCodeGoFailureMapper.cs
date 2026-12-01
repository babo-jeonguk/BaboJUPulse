namespace BaboJUPulse.Core.Quotas.OpenCodeGo;

/// <summary>
/// Maps an HTTP failure to the shared provider-independent failure categories. Quota
/// exhaustion reported inside a successful usage document is not an HTTP 429, and a
/// redirect is never followed or treated as success.
/// </summary>
internal static class OpenCodeGoFailureMapper
{
    internal static QuotaReadFailure Map(HttpResponseMessage response, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var status = (int)response.StatusCode;
        return status switch
        {
            401 => new QuotaReadFailure(QuotaFailureKind.AuthRequired),
            403 => new QuotaReadFailure(QuotaFailureKind.PermissionDenied),
            408 or 429 or >= 500 => new QuotaReadFailure(
                QuotaFailureKind.Transient,
                ReadRetryAfter(response, timeProvider)),
            _ => new QuotaReadFailure(QuotaFailureKind.Unsupported),
        };
    }

    private static TimeSpan? ReadRetryAfter(
        HttpResponseMessage response,
        TimeProvider timeProvider)
    {
        var header = response.Headers.RetryAfter;
        if (header is null)
        {
            return null;
        }

        if (header.Delta is { } delta && delta >= TimeSpan.Zero)
        {
            return delta;
        }

        if (header.Date is { } date)
        {
            var delay = date - timeProvider.GetUtcNow();
            return delay >= TimeSpan.Zero ? delay : null;
        }

        return null;
    }
}
