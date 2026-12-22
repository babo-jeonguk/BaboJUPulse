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
    private long _lastAppliedReceipt;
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
            if (_closed)
            {
                return new ClaudeCodeSetupApplication(
                    Accepted: false,
                    Changed: false,
                    _guide,
                    ClaudeCodeSetupReinspectionOutcome.Proceed);
            }

            var before = _guide;
            var hasSettingsState = sample.SettingsState is not null;
            var settingsFresh = hasSettingsState && inspection > _lastAppliedInspection;
            var receiptFresh = sample.Receipt == PassiveReceiptStatus.Received ||
                inspection > _lastAppliedReceipt;
            if (!settingsFresh && !receiptFresh)
            {
                return new ClaudeCodeSetupApplication(
                    Accepted: false,
                    Changed: false,
                    _guide,
                    ClaudeCodeSetupReinspectionOutcome.Proceed);
            }

            var updated = before;
            if (settingsFresh && sample.SettingsState is { } settingsState)
            {
                updated = updated.WithSettingsState(settingsState);
                _lastAppliedInspection = inspection;
            }

            if (receiptFresh)
            {
                updated = updated.WithReceipt(sample.Receipt);
                if (inspection > _lastAppliedReceipt)
                {
                    _lastAppliedReceipt = inspection;
                }
            }

            _guide = updated;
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
            if (_closed)
            {
                return new ClaudeCodeSetupApplication(
                    Accepted: false,
                    Changed: false,
                    _guide,
                    ClaudeCodeSetupReinspectionOutcome.Proceed);
            }

            var before = _guide;
            var changed = false;
            if (inspection > _lastAppliedInspection)
            {
                var updated = before.WithSettingsState(settingsState);
                changed = !Equals(before, updated);
                _guide = updated;
                _lastAppliedInspection = inspection;
            }

            var outcome = ClaudeCodeSetupGuide.ClassifyReinspection(atClick, _guide);
            return new ClaudeCodeSetupApplication(
                Accepted: true,
                Changed: changed,
                _guide,
                outcome);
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
