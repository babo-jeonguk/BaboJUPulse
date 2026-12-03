using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

/// <summary>
/// Keeps a stopped coordinator alive until its outstanding provider read actually
/// completes, so a bounded stop timeout does not dispose the read's operation lease or
/// owned provider resources early.
/// </summary>
internal static class QuotaCoordinatorOwnership
{
    internal static void ObserveCompletion(Task completion)
    {
        ArgumentNullException.ThrowIfNull(completion);
        _ = completion.ContinueWith(
            static finished => _ = finished.Exception,
            CancellationToken.None);
    }

    internal static void DisposeAfterCompletion(QuotaRefreshCoordinator coordinator)
    {
        ArgumentNullException.ThrowIfNull(coordinator);

        if (coordinator.Completion.IsCompleted)
        {
            _ = coordinator.Completion.Exception;
            coordinator.Dispose();
            return;
        }

        _ = coordinator.Completion.ContinueWith(
            static (completed, state) =>
            {
                _ = completed.Exception;
                if (state is QuotaRefreshCoordinator coordinator)
                {
                    coordinator.Dispose();
                }
            },
            coordinator,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }
}
