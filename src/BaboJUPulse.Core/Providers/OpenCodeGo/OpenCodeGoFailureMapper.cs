using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.OpenCodeGo;

internal static class OpenCodeGoFailureMapper
{
    internal static readonly TimeSpan MaximumHonoredRetryAfter = TimeSpan.FromHours(24);

    internal static QuotaReadFailure Map(HttpResponseMessage response, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var status = (int)response.StatusCode;
        if (status is 401)
        {
            return new QuotaReadFailure(QuotaFailureKind.AuthRequired);
        }

        if (status is 403)
        {
            return new QuotaReadFailure(QuotaFailureKind.PermissionDenied);
        }

        if (status is 408 or 429 or >= 500)
        {
            return MapTransient(ReadRetryAfter(response, timeProvider));
        }

        return new QuotaReadFailure(QuotaFailureKind.Unsupported);
    }

    private static QuotaReadFailure MapTransient(TimeSpan? retryAfter)
    {
        if (retryAfter is { } delay && delay > MaximumHonoredRetryAfter)
        {
            return new QuotaReadFailure(QuotaFailureKind.Deferred);
        }

        return new QuotaReadFailure(QuotaFailureKind.Transient, retryAfter);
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
