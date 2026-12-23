using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

public enum ClaudeCodeSetupButton
{
    Copy,
    OpenFile,
}

public enum ClaudeCodeSetupEffect
{
    NoAction,
    ShowChangedText,
    CopyShownText,
    OpenDeclaredFile,
}

/// <summary>
/// One settings read, numbered by its session in the order in which the reads ran.
/// </summary>
public sealed class ClaudeCodeSettingsObservation
{
    internal ClaudeCodeSettingsObservation(long start, ClaudeCodeSettingsState state)
    {
        Start = start;
        State = state;
    }

    internal long Start { get; }

    internal ClaudeCodeSettingsState State { get; }
}

/// <summary>
/// Opaque session-issued token for one click: the session that issued it, the button, the
/// guide shown when it was clicked, and the settings read made for it, if any. The guide
/// says what the user meant to paste; only the read says when the file was looked at.
/// </summary>
public sealed class ClaudeCodeSetupClick
{
    internal ClaudeCodeSetupClick(
        ClaudeCodeSetupSession owner,
        ClaudeCodeSetupButton button,
        ClaudeCodeSetupGuide atClick,
        ClaudeCodeSettingsObservation? observation = null)
    {
        Owner = owner;
        Button = button;
        AtClick = atClick;
        Observation = observation;
    }

    internal ClaudeCodeSetupSession Owner { get; }

    internal ClaudeCodeSetupButton Button { get; }

    internal ClaudeCodeSetupGuide AtClick { get; }

    internal ClaudeCodeSettingsObservation? Observation { get; }
}

/// <summary>
/// Owns one setup screen's guide, independent receipt and settings order, one pending file
/// failure, and the closed state. Watch and click reads run one at a time and are numbered
/// as they run, so a higher number always read the file later; only the session mutates the
/// published facts.
/// </summary>
public sealed class ClaudeCodeSetupSession
{
    // Held across one settings read on a worker; never taken by the owner thread or under _gate.
    private readonly Lock _readGate = new();
    private readonly Lock _gate = new();
    private ClaudeCodeSetupGuide _guide;
    private long _nextSettingsStart;
    private long _lastSettingsStart;
    private long _lastReceiptTick;
    private PendingFailure? _pendingFailure;
    private bool _closed;

    public ClaudeCodeSetupSession(ClaudeCodeSetupPresentation setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        _guide = new ClaudeCodeSetupGuide(setup);
    }

    public ClaudeCodeSetupGuide Guide
    {
        get
        {
            lock (_gate)
            {
                return _guide;
            }
        }
    }

    public bool IsClosed
    {
        get
        {
            lock (_gate)
            {
                return _closed;
            }
        }
    }

    /// <summary>
    /// Runs one settings read on the calling worker after any earlier read has finished.
    /// Returns null without reading when the session is closed.
    /// </summary>
    public ClaudeCodeSettingsObservation? ReadSettings(Func<ClaudeCodeSettingsState> inspect)
    {
        ArgumentNullException.ThrowIfNull(inspect);
        lock (_readGate)
        {
            long start;
            lock (_gate)
            {
                if (_closed)
                {
                    return null;
                }

                start = ++_nextSettingsStart;
            }

            return new ClaudeCodeSettingsObservation(start, inspect());
        }
    }

    public void ObserveReceipt(long tick, PassiveReceiptStatus status)
    {
        if (tick <= 0)
        {
            return;
        }

        lock (_gate)
        {
            if (_closed || _guide.Receipt == PassiveReceiptStatus.Received)
            {
                return;
            }

            if (status == PassiveReceiptStatus.Received)
            {
                _lastReceiptTick = Math.Max(_lastReceiptTick, tick);
                _guide = _guide.WithReceipt(status);
                return;
            }

            if (tick <= _lastReceiptTick)
            {
                return;
            }

            _lastReceiptTick = tick;
            _guide = _guide.WithReceipt(status);
        }
    }

    public void ObserveWatchSettings(long tick, ClaudeCodeSettingsObservation? observation)
    {
        if (tick <= 0 || observation is null)
        {
            return;
        }

        var start = observation.Start;
        var state = observation.State;
        lock (_gate)
        {
            if (_closed || start <= _lastSettingsStart)
            {
                return;
            }

            if (!IsFailureState(state))
            {
                CommitSettingsLocked(start, state);
                _pendingFailure = null;
                return;
            }

            ObserveWatchFailureLocked(tick, start, state);
        }
    }

    public ClaudeCodeSetupClick? BeginClick(ClaudeCodeSetupButton button)
    {
        lock (_gate)
        {
            if (_closed)
            {
                return null;
            }

            if (button == ClaudeCodeSetupButton.OpenFile && !_guide.Setup.HasSettingsFolder)
            {
                return null;
            }

            return new ClaudeCodeSetupClick(this, button, _guide);
        }
    }

    /// <summary>
    /// Reads the settings again for a click on the calling worker. An Account without a
    /// declared folder has no file to read, so its click is returned unchanged.
    /// </summary>
    public ClaudeCodeSetupClick InspectForClick(
        ClaudeCodeSetupClick click,
        Func<ClaudeCodeSettingsState> inspect)
    {
        ArgumentNullException.ThrowIfNull(click);
        ArgumentNullException.ThrowIfNull(inspect);
        return click.AtClick.Setup.HasSettingsFolder && ReferenceEquals(click.Owner, this)
            ? new ClaudeCodeSetupClick(this, click.Button, click.AtClick, ReadSettings(inspect))
            : click;
    }

    public ClaudeCodeSetupEffect FinishClick(ClaudeCodeSetupClick click)
    {
        ArgumentNullException.ThrowIfNull(click);
        lock (_gate)
        {
            if (_closed || !ReferenceEquals(click.Owner, this))
            {
                return ClaudeCodeSetupEffect.NoAction;
            }

            if (click.Observation is { } observation)
            {
                CommitClickReadLocked(observation);
            }
            else if (click.AtClick.Setup.HasSettingsFolder)
            {
                return ClaudeCodeSetupEffect.NoAction;
            }

            return ClassifyClick(click.Button, click.AtClick, _guide);
        }
    }

    public ClaudeCodeSetupGuide ChooseLayout(ClaudeCodeSetupLayout choice)
    {
        lock (_gate)
        {
            if (_closed)
            {
                return _guide;
            }

            _guide = _guide.WithLayoutChoice(choice);
            return _guide;
        }
    }

    public ClaudeCodeSetupGuide MarkCopied()
    {
        lock (_gate)
        {
            if (_closed)
            {
                return _guide;
            }

            _guide = _guide.MarkCopied();
            return _guide;
        }
    }

    public ClaudeCodeSetupGuide MarkOpened()
    {
        lock (_gate)
        {
            if (_closed)
            {
                return _guide;
            }

            _guide = _guide.MarkOpened();
            return _guide;
        }
    }

    public void Close()
    {
        lock (_gate)
        {
            _closed = true;
        }
    }

    private void ObserveWatchFailureLocked(
        long tick,
        long start,
        ClaudeCodeSettingsState state)
    {
        // A click read between two watch failures may not be delivered yet, so the reads must be
        // consecutive as well as the ticks.
        if (_pendingFailure is { } pending &&
            tick == pending.Tick + 1 &&
            start == pending.Start + 1)
        {
            CommitSettingsLocked(start, state);
            _pendingFailure = null;
            return;
        }

        if (ShouldHoldFirstFailureLocked())
        {
            _pendingFailure = new PendingFailure(tick, start);
            return;
        }

        CommitSettingsLocked(start, state);
        _pendingFailure = null;
    }

    private bool ShouldHoldFirstFailureLocked()
    {
        var current = _guide.SettingsState;
        if (IsConfirmedState(current))
        {
            return true;
        }

        return current is null &&
            _guide.Receipt is PassiveReceiptStatus.Conflict or PassiveReceiptStatus.Unavailable;
    }

    private void CommitClickReadLocked(ClaudeCodeSettingsObservation observation)
    {
        if (observation.Start <= _lastSettingsStart)
        {
            return;
        }

        CommitSettingsLocked(observation.Start, observation.State);
        if (_pendingFailure is { } pending && observation.Start > pending.Start)
        {
            _pendingFailure = null;
        }
    }

    private void CommitSettingsLocked(long start, ClaudeCodeSettingsState state)
    {
        _guide = _guide.WithSettingsState(state);
        _lastSettingsStart = start;
    }

    private static ClaudeCodeSetupEffect ClassifyClick(
        ClaudeCodeSetupButton button,
        ClaudeCodeSetupGuide atClick,
        ClaudeCodeSetupGuide current)
    {
        var sameText = current.PastePlan.IsCompatibleWith(atClick.PastePlan);

        // Without new text the shown stage already says what to do, and a receipt or a layout
        // choice is not a changed file.
        if (!sameText &&
            current.PastePlan.CanCopy &&
            current.SettingsState != atClick.SettingsState)
        {
            return ClaudeCodeSetupEffect.ShowChangedText;
        }

        if (button == ClaudeCodeSetupButton.Copy)
        {
            return sameText && current.PastePlan.CanCopy
                ? ClaudeCodeSetupEffect.CopyShownText
                : ClaudeCodeSetupEffect.NoAction;
        }

        return current.Setup.HasSettingsFolder
            ? ClaudeCodeSetupEffect.OpenDeclaredFile
            : ClaudeCodeSetupEffect.NoAction;
    }

    private static bool IsFailureState(ClaudeCodeSettingsState state) =>
        state is ClaudeCodeSettingsState.Invalid
            or ClaudeCodeSettingsState.NoFile
            or ClaudeCodeSettingsState.Unreadable;

    private static bool IsConfirmedState(ClaudeCodeSettingsState? state) =>
        state is ClaudeCodeSettingsState.NoStatusLine
            or ClaudeCodeSettingsState.EmptyObject
            or ClaudeCodeSettingsState.CurrentCommand
            or ClaudeCodeSettingsState.OldCommand
            or ClaudeCodeSettingsState.OtherStatusLine;

    private readonly record struct PendingFailure(long Tick, long Start);
}
