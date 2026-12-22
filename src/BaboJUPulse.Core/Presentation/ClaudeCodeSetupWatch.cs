using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Repeats one local receipt and settings check while the setup screen is open. Checks
/// never overlap, and the watch ends at the first receipt or on cancellation. Reports
/// arrive on a worker thread; the screen moves them to its own.
/// </summary>
public sealed class ClaudeCodeSetupWatch
{
    private readonly Lock _gate = new();
    private CancellationTokenSource? _active;

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>Replaces any running watch. The task ends when the watch does.</summary>
    public async Task StartAsync(
        Func<PassiveReceiptStatus> readReceipt,
        Func<ClaudeCodeSettingsState>? inspectSettings,
        Action<ClaudeCodeSetupSample> report,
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
            await RunAsync(readReceipt, inspectSettings, report, timeProvider, source.Token)
                .ConfigureAwait(false);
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
        Func<PassiveReceiptStatus> readReceipt,
        Func<ClaudeCodeSettingsState>? inspectSettings,
        Action<ClaudeCodeSetupSample> report,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(readReceipt);
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ClaudeCodeSetupSample? reported = null;
        ClaudeCodeSetupSample? pending = null;
        try
        {
            while (true)
            {
                // The reads touch local files and a cross-process lock, so they must not
                // run on the UI thread.
                var sample = await Task.Run(
                    () => ReadSample(readReceipt, inspectSettings),
                    cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (NeedsConfirmation(reported, sample))
                {
                    if (pending == sample)
                    {
                        report(sample);
                        reported = sample;
                        pending = null;
                    }
                    else
                    {
                        pending = sample;
                    }
                }
                else
                {
                    pending = null;
                    if (reported != sample)
                    {
                        report(sample);
                        reported = sample;
                    }
                }

                if (sample.Receipt == PassiveReceiptStatus.Received)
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

    private static ClaudeCodeSetupSample ReadSample(
        Func<PassiveReceiptStatus> readReceipt,
        Func<ClaudeCodeSettingsState>? inspectSettings)
    {
        var receipt = readReceipt();
        if (receipt == PassiveReceiptStatus.Received || inspectSettings is null)
        {
            return new ClaudeCodeSetupSample(receipt, SettingsState: null);
        }

        return new ClaudeCodeSetupSample(receipt, inspectSettings());
    }

    private static bool NeedsConfirmation(
        ClaudeCodeSetupSample? reported,
        ClaudeCodeSetupSample sample) =>
        IsConfirmedState(reported?.SettingsState) &&
        sample.SettingsState is ClaudeCodeSettingsState.Invalid
            or ClaudeCodeSettingsState.NoFile
            or ClaudeCodeSettingsState.Unreadable;

    private static bool IsConfirmedState(ClaudeCodeSettingsState? state) =>
        state is ClaudeCodeSettingsState.NoStatusLine
            or ClaudeCodeSettingsState.EmptyObject
            or ClaudeCodeSettingsState.CurrentCommand
            or ClaudeCodeSettingsState.OldCommand
            or ClaudeCodeSettingsState.OtherStatusLine;
}
