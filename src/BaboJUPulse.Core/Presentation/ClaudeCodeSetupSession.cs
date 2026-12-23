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
/// Opaque session-issued token for one click: the session that issued it, the button, the
/// settings read start reserved at the gesture, and the guide shown when it was clicked.
/// </summary>
public sealed class ClaudeCodeSetupClick
{
    internal ClaudeCodeSetupClick(
        ClaudeCodeSetupSession owner,
        ClaudeCodeSetupButton button,
        long start,
        ClaudeCodeSetupGuide atClick)
    {
        Owner = owner;
        Button = button;
        Start = start;
        AtClick = atClick;
    }

    internal ClaudeCodeSetupSession Owner { get; }

    internal ClaudeCodeSetupButton Button { get; }

    internal long Start { get; }

    internal ClaudeCodeSetupGuide AtClick { get; }
}

/// <summary>
/// Owns one setup screen's guide, independent receipt and settings order, one pending file
/// failure, and the closed state. Watch observations and click reads share increasing
/// settings start numbers; only the session mutates the published facts.
/// </summary>
public sealed class ClaudeCodeSetupSession
{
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

    /// <summary>Reserves a settings read start for the watch worker; 0 when closed.</summary>
    public long BeginSettingsRead()
    {
        lock (_gate)
        {
            return _closed ? 0 : ++_nextSettingsStart;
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

    public void ObserveWatchSettings(long tick, long start, ClaudeCodeSettingsState state)
    {
        if (tick <= 0 || start <= 0)
        {
            return;
        }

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

            var hasSettingsFolder = _guide.Setup.HasSettingsFolder;
            if (button == ClaudeCodeSetupButton.OpenFile && !hasSettingsFolder)
            {
                return null;
            }

            var start = hasSettingsFolder ? ++_nextSettingsStart : 0;
            return new ClaudeCodeSetupClick(this, button, start, _guide);
        }
    }

    public ClaudeCodeSetupEffect FinishClick(
        ClaudeCodeSetupClick click,
        ClaudeCodeSettingsState state)
    {
        ArgumentNullException.ThrowIfNull(click);
        lock (_gate)
        {
            if (_closed ||
                !ReferenceEquals(click.Owner, this) ||
                click.Start <= 0 ||
                !click.AtClick.Setup.HasSettingsFolder)
            {
                return ClaudeCodeSetupEffect.NoAction;
            }

            if (click.Start > _lastSettingsStart)
            {
                CommitSettingsLocked(click.Start, state);
                if (_pendingFailure is { } pending && click.Start > pending.Start)
                {
                    _pendingFailure = null;
                }
            }

            return ClassifyClick(click.Button, click.AtClick, _guide);
        }
    }

    public ClaudeCodeSetupEffect FinishManualClick(ClaudeCodeSetupClick click)
    {
        ArgumentNullException.ThrowIfNull(click);
        lock (_gate)
        {
            if (_closed ||
                !ReferenceEquals(click.Owner, this) ||
                click.Start != 0 ||
                click.Button != ClaudeCodeSetupButton.Copy ||
                click.AtClick.Setup.HasSettingsFolder)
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
        if (_pendingFailure is { } pending && tick == pending.Tick + 1)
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
        var outcome = ClaudeCodeSetupGuide.ClassifyReinspection(atClick, current);
        if (outcome == ClaudeCodeSetupReinspectionOutcome.ShowUpdatedState)
        {
            return button == ClaudeCodeSetupButton.OpenFile &&
                current.Setup.HasSettingsFolder
                ? ClaudeCodeSetupEffect.OpenDeclaredFile
                : ClaudeCodeSetupEffect.NoAction;
        }

        if (outcome == ClaudeCodeSetupReinspectionOutcome.TextChanged)
        {
            return ClaudeCodeSetupEffect.ShowChangedText;
        }

        if (button == ClaudeCodeSetupButton.Copy)
        {
            return current.CanCopy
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
