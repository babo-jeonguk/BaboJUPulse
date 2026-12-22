using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Repeats one local receipt check while the setup screen is open. Checks never overlap,
/// and the watch ends at the first receipt or on cancellation. Reports arrive on a worker
/// thread; the screen moves them to its own.
/// </summary>
public static class ClaudeCodeSetupWatch
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    public static async Task RunAsync(
        Func<PassiveReceiptStatus> read,
        Action<PassiveReceiptStatus> report,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(timeProvider);
        try
        {
            while (true)
            {
                // The read takes a cross-process lock, so it must not run on the UI thread.
                var status = await Task.Run(read, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                report(status);
                if (status == PassiveReceiptStatus.Received)
                {
                    return;
                }

                await Task.Delay(Interval, timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Closing the setup screen ends the watch.
        }
    }
}
