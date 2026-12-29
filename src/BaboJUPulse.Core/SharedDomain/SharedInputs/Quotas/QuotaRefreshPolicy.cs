namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

/// <summary>
/// Application-owned refresh defaults for one account. The stale age is independent of
/// refresh failures, and the minimum manual age prevents a popup opening or button
/// press from bypassing a recent read or a transient backoff.
/// </summary>
public sealed record QuotaRefreshPolicy
{
    public static QuotaRefreshPolicy Default { get; } = new();

    public QuotaRefreshPolicy(
        TimeSpan? interval = null,
        TimeSpan? staleAfter = null,
        TimeSpan? minimumManualRefreshAge = null,
        TimeSpan? readTimeout = null,
        TimeSpan? cleanupGrace = null,
        TimeSpan? activationCompletionGrace = null,
        TimeSpan? transientBackoffBase = null,
        TimeSpan? transientBackoffCap = null,
        double jitterFraction = 0.2)
    {
        Interval = interval ?? TimeSpan.FromMinutes(10);
        StaleAfter = staleAfter ?? TimeSpan.FromMinutes(30);
        MinimumManualRefreshAge = minimumManualRefreshAge ?? TimeSpan.FromMinutes(2);
        ReadTimeout = readTimeout ?? TimeSpan.FromSeconds(30);
        CleanupGrace = cleanupGrace ?? TimeSpan.FromSeconds(2);
        ActivationCompletionGrace = activationCompletionGrace ?? TimeSpan.FromSeconds(2);
        TransientBackoffBase = transientBackoffBase ?? TimeSpan.FromMinutes(1);
        TransientBackoffCap = transientBackoffCap ?? TimeSpan.FromMinutes(30);
        JitterFraction = jitterFraction;

        if (Interval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), "The refresh interval must be positive.");
        }

        if (StaleAfter < Interval)
        {
            throw new ArgumentOutOfRangeException(nameof(staleAfter), "The stale age cannot be shorter than the refresh interval.");
        }

        if (MinimumManualRefreshAge < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumManualRefreshAge), "The manual refresh age cannot be negative.");
        }

        if (ReadTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(readTimeout), "The read timeout must be positive.");
        }

        if (CleanupGrace <= TimeSpan.Zero || CleanupGrace > TimeSpan.FromSeconds(30))
        {
            throw new ArgumentOutOfRangeException(nameof(cleanupGrace), "The cleanup grace must be positive and bounded.");
        }

        if (ActivationCompletionGrace <= TimeSpan.Zero || ActivationCompletionGrace > TimeSpan.FromSeconds(30))
        {
            throw new ArgumentOutOfRangeException(
                nameof(activationCompletionGrace),
                "The activation completion grace must be positive and bounded.");
        }

        if (TransientBackoffBase <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(transientBackoffBase), "The backoff base must be positive.");
        }

        if (TransientBackoffCap < TransientBackoffBase)
        {
            throw new ArgumentOutOfRangeException(nameof(transientBackoffCap), "The backoff cap cannot be shorter than the base.");
        }

        if (jitterFraction < 0d || jitterFraction >= 1d)
        {
            throw new ArgumentOutOfRangeException(nameof(jitterFraction), "The jitter fraction must be at least zero and less than one.");
        }
    }

    public TimeSpan Interval { get; }

    public TimeSpan StaleAfter { get; }

    public TimeSpan MinimumManualRefreshAge { get; }

    public TimeSpan ReadTimeout { get; }

    public TimeSpan CleanupGrace { get; }

    /// <summary>
    /// Bounded wait for a timed-out previous coordinator to finish its outstanding read
    /// before a replacement activation may start. Exceeding it defers activation instead
    /// of allowing overlapping provider reads.
    /// </summary>
    public TimeSpan ActivationCompletionGrace { get; }

    public TimeSpan TransientBackoffBase { get; }

    public TimeSpan TransientBackoffCap { get; }

    public double JitterFraction { get; }

    public TimeSpan WithJitter(TimeSpan value, double sample)
    {
        if (sample < 0d || sample >= 1d)
        {
            throw new ArgumentOutOfRangeException(nameof(sample), "A jitter sample must be at least zero and less than one.");
        }

        if (value <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        var factor = 1d + (((sample * 2d) - 1d) * JitterFraction);
        return TimeSpan.FromTicks((long)Math.Max(1d, value.Ticks * factor));
    }

    public TimeSpan TransientDelay(int consecutiveFailures, TimeSpan? retryAfter)
    {
        if (consecutiveFailures < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(consecutiveFailures), "A transient delay requires at least one failure.");
        }

        var exponent = Math.Min(consecutiveFailures - 1, 16);
        var scaledTicks = TransientBackoffBase.Ticks * Math.Pow(2d, exponent);
        var cappedTicks = Math.Min(scaledTicks, TransientBackoffCap.Ticks);
        var backoff = TimeSpan.FromTicks((long)cappedTicks);
        return retryAfter is { } retry && retry > backoff ? retry : backoff;
    }
}
