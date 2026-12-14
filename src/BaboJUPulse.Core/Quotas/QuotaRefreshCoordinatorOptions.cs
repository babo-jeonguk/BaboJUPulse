namespace BaboJUPulse.Core.Quotas;

/// <summary>
/// Construction inputs for one refresh coordinator. The defaults preserve the shared
/// automatic provider behavior; an explicit manual source opts out of automatic startup
/// and scheduled reads and requires a one-time confirmation for every attempt.
/// </summary>
public sealed record QuotaRefreshCoordinatorOptions
{
    public QuotaRefreshPolicy Policy { get; init; } = QuotaRefreshPolicy.Default;

    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    public Func<TimeSpan, CancellationToken, Task>? Delay { get; init; }

    public Func<double>? JitterSample { get; init; }

    public IDisposable? OwnedResource { get; init; }

    public Func<CancellationToken, Task<IDisposable>>? AcquireOperationLease { get; init; }

    public bool AllowsAutomaticRefresh { get; init; } = true;

    public bool RequiresManualRefreshConfirmation { get; init; }

    public bool AllowsNotifications { get; init; } = true;

    internal ResolvedQuotaRefreshOptions Resolve()
    {
        ArgumentNullException.ThrowIfNull(Policy);
        ArgumentNullException.ThrowIfNull(TimeProvider);
        return new ResolvedQuotaRefreshOptions(
            Policy,
            TimeProvider,
            Delay,
            JitterSample,
            OwnedResource,
            AcquireOperationLease,
            AllowsAutomaticRefresh,
            RequiresManualRefreshConfirmation,
            AllowsNotifications);
    }
}

internal sealed record ResolvedQuotaRefreshOptions(
    QuotaRefreshPolicy Policy,
    TimeProvider TimeProvider,
    Func<TimeSpan, CancellationToken, Task>? Delay,
    Func<double>? JitterSample,
    IDisposable? OwnedResource,
    Func<CancellationToken, Task<IDisposable>>? AcquireOperationLease,
    bool AllowsAutomaticRefresh,
    bool RequiresManualRefreshConfirmation,
    bool AllowsNotifications);
