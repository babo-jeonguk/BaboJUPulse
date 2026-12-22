using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Repeats one local receipt and settings check while the setup screen is open. Checks
/// never overlap, report every confirmed tick with its inspection start number, and the
/// watch ends at the first receipt or on cancellation. Reports arrive on a worker thread;
/// the screen moves them to its own.
/// </summary>
public sealed class ClaudeCodeSetupWatch
{
    private readonly Lock _gate = new();
    private CancellationTokenSource? _active;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>Replaces any running watch. The task ends when the watch does.</summary>
    public async Task StartAsync(
        Func<long> beginInspection,
        Func<PassiveReceiptStatus> readReceipt,
        Func<ClaudeCodeSettingsState>? inspectSettings,
        Action<long, ClaudeCodeSetupSample> report,
        TimeProvider timeProvider)
    {
        Stop();
        using var source = new CancellationTokenSource();
        lock (_gate)
        {
            _active = source;
        }

        try
        {
            await RunAsync(
                beginInspection,
                readReceipt,
                inspectSettings,
                report,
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
        Func<long> beginInspection,
        Func<PassiveReceiptStatus> readReceipt,
        Func<ClaudeCodeSettingsState>? inspectSettings,
        Action<long, ClaudeCodeSetupSample> report,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(beginInspection);
        ArgumentNullException.ThrowIfNull(readReceipt);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ClaudeCodeSetupSample? reported = null;
        ClaudeCodeSettingsState? pendingFailure = null;
        try
        {
            while (true)
            {
                // The reads touch local files and a cross-process lock, so they must not
                // run on the UI thread.
                var tick = await Task.Run(
                    () => ReadTick(
                        beginInspection,
                        readReceipt,
                        inspectSettings,
                        cancellationToken),
                    cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (tick.Start == 0)
                {
                    return;
                }

                if (tick.Sample is not { } sample)
                {
                    pendingFailure = null;
                }
                else if (sample.Receipt == PassiveReceiptStatus.Received)
                {
                    report(tick.Start, sample);
                    return;
                }
                else if (!IsFailureState(sample.SettingsState))
                {
                    pendingFailure = null;
                    report(tick.Start, sample);
                    reported = sample;
                }
                else if (pendingFailure is not null)
                {
                    // Two consecutive failure ticks confirm the latest file state.
                    pendingFailure = null;
                    report(tick.Start, sample);
                    reported = sample;
                }
                else if (reported is { SettingsState: { } confirmedState } &&
                    IsConfirmedState(confirmedState))
                {
                    pendingFailure = sample.SettingsState;
                    if (sample.Receipt is PassiveReceiptStatus.Conflict or PassiveReceiptStatus.Unavailable)
                    {
                        var receiptSample = sample with { SettingsState = confirmedState };
                        report(tick.Start, receiptSample);
                        reported = receiptSample;
                    }
                }
                else if (reported?.SettingsState is null &&
                    sample.Receipt is PassiveReceiptStatus.Conflict or PassiveReceiptStatus.Unavailable)
                {
                    pendingFailure = sample.SettingsState;
                    var receiptSample = sample with { SettingsState = null };
                    report(tick.Start, receiptSample);
                    reported = receiptSample;
                }
                else
                {
                    report(tick.Start, sample);
                    reported = sample;
                }

                await Task.Delay(Interval, timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Closing the setup screen ends the watch.
        }
    }

    private static (long Start, ClaudeCodeSetupSample? Sample) ReadTick(
        Func<long> beginInspection,
        Func<PassiveReceiptStatus> readReceipt,
        Func<ClaudeCodeSettingsState>? inspectSettings,
        CancellationToken cancellationToken)
    {
        var start = beginInspection();
        if (start == 0)
        {
            return (0, null);
        }

        return (start, ReadSample(readReceipt, inspectSettings, cancellationToken));
    }

    private static ClaudeCodeSetupSample? ReadSample(
        Func<PassiveReceiptStatus> readReceipt,
        Func<ClaudeCodeSettingsState>? inspectSettings,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PassiveReceiptStatus receipt;
        try
        {
            receipt = readReceipt();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException ||
            !cancellationToken.IsCancellationRequested)
        {
            // A receipt failure keeps the last shown state and retries next tick.
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (receipt == PassiveReceiptStatus.Received || inspectSettings is null)
        {
            return new ClaudeCodeSetupSample(receipt, SettingsState: null);
        }

        try
        {
            return new ClaudeCodeSetupSample(receipt, inspectSettings());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is not OperationCanceledException ||
            !cancellationToken.IsCancellationRequested)
        {
            // A settings read failure is reported as the unreadable file state.
            return new ClaudeCodeSetupSample(receipt, ClaudeCodeSettingsState.Unreadable);
        }
    }

    private static bool IsFailureState(ClaudeCodeSettingsState? state) =>
        state is ClaudeCodeSettingsState.Invalid
            or ClaudeCodeSettingsState.NoFile
            or ClaudeCodeSettingsState.Unreadable;

    private static bool IsConfirmedState(ClaudeCodeSettingsState? state) =>
        state is ClaudeCodeSettingsState.NoStatusLine
            or ClaudeCodeSettingsState.EmptyObject
            or ClaudeCodeSettingsState.CurrentCommand
            or ClaudeCodeSettingsState.OldCommand
            or ClaudeCodeSettingsState.OtherStatusLine;
}
