using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Repeats one local receipt and settings check while the setup screen is open. Checks
/// never overlap, deliver the receipt before admitting the settings read, and end at the
/// first received receipt or on cancellation. The watch holds no published facts; the
/// session owns ordering, pending failures, and click disposition.
/// </summary>
public sealed class ClaudeCodeSetupWatch
{
    private readonly Lock _gate = new();
    private CancellationTokenSource? _active;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>Replaces any running watch. The task ends when the watch does.</summary>
    public async Task StartAsync(
        ClaudeCodeSetupSession session,
        Func<PassiveReceiptStatus> readReceipt,
        Func<ClaudeCodeSettingsState>? inspectSettings,
        Func<Action, Task> onOwner,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(readReceipt);
        ArgumentNullException.ThrowIfNull(onOwner);
        ArgumentNullException.ThrowIfNull(timeProvider);
        Stop();
        using var source = new CancellationTokenSource();
        lock (_gate)
        {
            _active = source;
        }

        try
        {
            await RunAsync(
                session,
                readReceipt,
                inspectSettings,
                onOwner,
                timeProvider,
                source.Token).ConfigureAwait(false);
        }
        finally
        {
            // A finished watch disposes its source, so Stop must no longer find it.
            lock (_gate)
            {
                if (ReferenceEquals(_active, source))
                {
                    _active = null;
                }
            }
        }
    }

    /// <summary>Safe to repeat, and after the watch has already ended.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _active?.Cancel();
            _active = null;
        }
    }

    private static async Task RunAsync(
        ClaudeCodeSetupSession session,
        Func<PassiveReceiptStatus> readReceipt,
        Func<ClaudeCodeSettingsState>? inspectSettings,
        Func<Action, Task> onOwner,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        long tick = 0;
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (session.IsClosed)
                {
                    return;
                }

                tick++;
                var receipt = await Task.Run(
                    () => TryReadReceipt(readReceipt, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (receipt is not { } status)
                {
                    await Task.Delay(Interval, timeProvider, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                await DeliverAsync(
                    onOwner,
                    () => session.ObserveReceipt(tick, status),
                    cancellationToken).ConfigureAwait(false);
                if (status == PassiveReceiptStatus.Received)
                {
                    return;
                }

                if (inspectSettings is not null)
                {
                    await ReadSettingsAsync(
                        session,
                        tick,
                        inspectSettings,
                        onOwner,
                        cancellationToken).ConfigureAwait(false);
                }

                await Task.Delay(Interval, timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Closing the setup screen ends the watch.
        }
    }

    private static async Task ReadSettingsAsync(
        ClaudeCodeSetupSession session,
        long tick,
        Func<ClaudeCodeSettingsState> inspectSettings,
        Func<Action, Task> onOwner,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (session.IsClosed)
        {
            return;
        }

        var observation = await Task.Run(
            () => ReadSettingsObservation(session, inspectSettings, cancellationToken),
            cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (observation.Start == 0)
        {
            return;
        }

        await DeliverAsync(
            onOwner,
            () => session.ObserveWatchSettings(tick, observation.Start, observation.State),
            cancellationToken).ConfigureAwait(false);
    }

    private static (long Start, ClaudeCodeSettingsState State) ReadSettingsObservation(
        ClaudeCodeSetupSession session,
        Func<ClaudeCodeSettingsState> inspectSettings,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || session.IsClosed)
        {
            return (0L, ClaudeCodeSettingsState.Unreadable);
        }

        var start = session.BeginSettingsRead();
        if (start == 0)
        {
            return (0L, ClaudeCodeSettingsState.Unreadable);
        }

        return (start, TryReadSettings(inspectSettings, cancellationToken));
    }

    private static async Task DeliverAsync(
        Func<Action, Task> onOwner,
        Action apply,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await onOwner(apply).ConfigureAwait(false);
    }

    private static PassiveReceiptStatus? TryReadReceipt(
        Func<PassiveReceiptStatus> readReceipt,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return readReceipt();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException ||
            !cancellationToken.IsCancellationRequested)
        {
            // A receipt failure is not an observation; keep the last state and retry next tick.
            return null;
        }
    }

    private static ClaudeCodeSettingsState TryReadSettings(
        Func<ClaudeCodeSettingsState> inspectSettings,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return inspectSettings();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException ||
            !cancellationToken.IsCancellationRequested)
        {
            // A settings read failure is classified at the read boundary as unreadable.
            return ClaudeCodeSettingsState.Unreadable;
        }
    }
}
