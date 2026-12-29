namespace BaboJUPulse.Core.SharedDomain.Notifications;

/// <summary>
/// Timing and capacity rules for the deterministic notification policy. The freshness
/// values mirror the existing display freshness intervals; the policy never changes a
/// collector cadence. The remaining values are conservative Alpha defaults, not hardware
/// or medical safety limits.
/// </summary>
internal sealed record NotificationPolicyOptions
{
    public static NotificationPolicyOptions Default { get; } = new();

    public NotificationPolicyOptions(
        TimeSpan? cpuFreshness = null,
        TimeSpan? ramFreshness = null,
        TimeSpan? gpuFreshness = null,
        TimeSpan? sustainedDwell = null,
        TimeSpan? maximumSampleGap = null,
        TimeSpan? perConditionCooldown = null,
        TimeSpan? globalMinimumInterval = null,
        int maximumQuotaConditions = 512)
    {
        CpuFreshness = RequirePositive(cpuFreshness ?? TimeSpan.FromSeconds(3), nameof(cpuFreshness));
        RamFreshness = RequirePositive(ramFreshness ?? TimeSpan.FromSeconds(3), nameof(ramFreshness));
        GpuFreshness = RequirePositive(gpuFreshness ?? TimeSpan.FromSeconds(6), nameof(gpuFreshness));
        SustainedDwell = RequirePositive(sustainedDwell ?? TimeSpan.FromSeconds(30), nameof(sustainedDwell));
        MaximumSampleGap = RequirePositive(maximumSampleGap ?? TimeSpan.FromSeconds(5), nameof(maximumSampleGap));
        PerConditionCooldown = RequirePositive(
            perConditionCooldown ?? TimeSpan.FromMinutes(5),
            nameof(perConditionCooldown));
        GlobalMinimumInterval = RequirePositive(
            globalMinimumInterval ?? TimeSpan.FromSeconds(30),
            nameof(globalMinimumInterval));

        if (maximumQuotaConditions <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maximumQuotaConditions),
                "The quota condition bound must be positive.");
        }

        MaximumQuotaConditions = maximumQuotaConditions;
    }

    public TimeSpan CpuFreshness { get; }

    public TimeSpan RamFreshness { get; }

    public TimeSpan GpuFreshness { get; }

    public TimeSpan SustainedDwell { get; }

    public TimeSpan MaximumSampleGap { get; }

    public TimeSpan PerConditionCooldown { get; }

    public TimeSpan GlobalMinimumInterval { get; }

    public int MaximumQuotaConditions { get; }

    private static TimeSpan RequirePositive(TimeSpan value, string parameterName)
    {
        if (value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(parameterName, "The duration must be positive.");
        }

        return value;
    }
}
