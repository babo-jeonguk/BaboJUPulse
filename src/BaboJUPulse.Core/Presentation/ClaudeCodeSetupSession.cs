using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Result of applying one ordered inspection to a setup session.
/// </summary>
public sealed record ClaudeCodeSetupApplication(
    bool Accepted,
    bool Changed,
    ClaudeCodeSetupGuide Guide,
    ClaudeCodeSetupReinspectionOutcome Outcome);

/// <summary>
/// Owns one setup screen's guide, inspection start order, and closed state. Watch
/// samples and click inspections share increasing start numbers; an older result can
/// never replace a newer applied one or trigger a clipboard or editor action.
/// </summary>
public sealed class ClaudeCodeSetupSession
{
    private readonly Lock _gate = new();
    private ClaudeCodeSetupGuide _guide;
    private long _nextInspection;
    private long _lastAppliedInspection;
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

    public long BeginInspection()
    {
        lock (_gate)
        {
            return _closed ? 0 : ++_nextInspection;
        }
    }

    public ClaudeCodeSetupApplication ApplySample(
        long inspection,
        ClaudeCodeSetupSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        lock (_gate)
        {
            if (_closed || inspection <= _lastAppliedInspection)
            {
                return new ClaudeCodeSetupApplication(
                    Accepted: false,
                    Changed: false,
                    _guide,
                    ClaudeCodeSetupReinspectionOutcome.Proceed);
            }

            var before = _guide;
            var updated = before.WithSample(sample);
            _guide = updated;
            _lastAppliedInspection = inspection;
            return new ClaudeCodeSetupApplication(
                Accepted: true,
                Changed: !Equals(before, updated),
                updated,
                ClaudeCodeSetupReinspectionOutcome.Proceed);
        }
    }

    public ClaudeCodeSetupApplication ApplyInspection(
        long inspection,
        ClaudeCodeSetupGuide atClick,
        ClaudeCodeSettingsState? settingsState)
    {
        ArgumentNullException.ThrowIfNull(atClick);
        lock (_gate)
        {
            if (_closed || inspection <= _lastAppliedInspection)
            {
                return new ClaudeCodeSetupApplication(
                    Accepted: false,
                    Changed: false,
                    _guide,
                    ClaudeCodeSetupReinspectionOutcome.Proceed);
            }

            var before = _guide;
            var updated = before.WithSettingsState(settingsState);
            var outcome = ClaudeCodeSetupGuide.ClassifyReinspection(atClick, updated);
            _guide = updated;
            _lastAppliedInspection = inspection;
            return new ClaudeCodeSetupApplication(
                Accepted: true,
                Changed: !Equals(before, updated),
                updated,
                outcome);
        }
    }

    public ClaudeCodeSetupGuide MarkCopied()
    {
        lock (_gate)
        {
            _guide = _guide.MarkCopied();
            return _guide;
        }
    }

    public ClaudeCodeSetupGuide MarkOpened()
    {
        lock (_gate)
        {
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
}
