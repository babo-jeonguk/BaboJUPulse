using BaboJUPulse.Core.Quotas.Discovery;

namespace BaboJUPulse.Core.Presentation;

public enum EnrollmentDiscoveryUpdateKind
{
    Ignored,
    NoCandidate,
    Prefilled,
    ChoicesAvailable,
    ChoiceApplied,
}

/// <summary>
/// One target-field transition caused by an explicit edit, a Browse selection, or an
/// asynchronous discovery result. TargetChanged tells the view to invalidate any consent
/// that was granted for the previous target.
/// </summary>
public sealed record EnrollmentDiscoveryUpdate(
    EnrollmentDiscoveryUpdateKind Kind,
    string? Path,
    bool TargetChanged)
{
    public static EnrollmentDiscoveryUpdate Ignored { get; } =
        new(EnrollmentDiscoveryUpdateKind.Ignored, null, TargetChanged: false);
}

/// <summary>
/// Portable state for one Add enrollment target field. A unique candidate prefills only
/// an untouched field; a late result never overwrites a manual edit or a canceled run.
/// Multiple candidates become an explicit choice instead of an automatic selection, and
/// every real target change reports that consent for the previous target is invalid.
/// </summary>
public sealed class EnrollmentDiscoveryField
{
    private string _text;
    private IReadOnlyList<string> _choices = Array.Empty<string>();
    private bool _touched;
    private bool _completed;
    private bool _inFlight;
    private int _generation;

    public EnrollmentDiscoveryField(string? initialText = null)
    {
        _text = initialText ?? string.Empty;
        _touched = !string.IsNullOrEmpty(_text);
    }

    public string Text => _text;

    public IReadOnlyList<string> Choices => _choices;

    public bool HasChoices => _choices.Count > 1;

    public bool IsTouched => _touched;

    public bool CanStartDiscovery =>
        !_touched &&
        !_completed &&
        !_inFlight &&
        string.IsNullOrWhiteSpace(_text);

    public int BeginDiscovery()
    {
        if (!CanStartDiscovery)
        {
            return 0;
        }

        _inFlight = true;
        _generation++;
        return _generation;
    }

    public void CancelDiscovery()
    {
        _inFlight = false;
        _generation++;
    }

    public EnrollmentDiscoveryUpdate ApplyDiscovery(
        int generation,
        EnrollmentDiscoveryResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (generation == 0 || generation != _generation || !_inFlight)
        {
            return EnrollmentDiscoveryUpdate.Ignored;
        }

        _inFlight = false;
        _completed = result.IsComplete;
        if (_touched)
        {
            return EnrollmentDiscoveryUpdate.Ignored;
        }

        if (!result.IsComplete)
        {
            _completed = false;
            _choices = Array.Empty<string>();
            return EnrollmentDiscoveryUpdate.Ignored;
        }

        if (result.Candidates.Count == 0)
        {
            _choices = Array.Empty<string>();
            return new EnrollmentDiscoveryUpdate(
                EnrollmentDiscoveryUpdateKind.NoCandidate,
                Path: null,
                TargetChanged: false);
        }

        if (result.Candidates.Count == 1)
        {
            var candidate = result.Candidates[0];
            if (string.IsNullOrWhiteSpace(candidate))
            {
                _choices = Array.Empty<string>();
                return new EnrollmentDiscoveryUpdate(
                    EnrollmentDiscoveryUpdateKind.NoCandidate,
                    Path: null,
                    TargetChanged: false);
            }

            var changed = !string.Equals(_text, candidate, StringComparison.Ordinal);
            _text = candidate;
            _choices = Array.Empty<string>();
            return new EnrollmentDiscoveryUpdate(
                EnrollmentDiscoveryUpdateKind.Prefilled,
                candidate,
                changed);
        }

        _choices = Array.AsReadOnly(result.Candidates.ToArray());
        return new EnrollmentDiscoveryUpdate(
            EnrollmentDiscoveryUpdateKind.ChoicesAvailable,
            Path: null,
            TargetChanged: false);
    }

    public EnrollmentDiscoveryUpdate ChooseCandidate(string? candidate)
    {
        if (candidate is null ||
            !_choices.Contains(candidate, StringComparer.Ordinal))
        {
            return EnrollmentDiscoveryUpdate.Ignored;
        }

        return ApplyTarget(candidate, kind: EnrollmentDiscoveryUpdateKind.ChoiceApplied);
    }

    public bool NoteUserEdit(string? text)
    {
        var next = text ?? string.Empty;
        if (string.Equals(_text, next, StringComparison.Ordinal))
        {
            return false;
        }

        _ = ApplyTarget(next, kind: EnrollmentDiscoveryUpdateKind.Ignored);
        return true;
    }

    public bool SetTargetFromBrowse(string? text)
    {
        var next = text ?? string.Empty;
        var changed = !string.Equals(_text, next, StringComparison.Ordinal);
        _ = ApplyTarget(next, kind: EnrollmentDiscoveryUpdateKind.Ignored);
        return changed;
    }

    private EnrollmentDiscoveryUpdate ApplyTarget(string next, EnrollmentDiscoveryUpdateKind kind)
    {
        var changed = !string.Equals(_text, next, StringComparison.Ordinal);
        _text = next;
        _touched = true;
        _completed = true;
        _choices = Array.Empty<string>();
        _inFlight = false;
        _generation++;
        return new EnrollmentDiscoveryUpdate(kind, next, changed);
    }
}

/// <summary>
/// Portable tracker for a consent-sensitive enrollment field that is not a discovery
/// target but still changes the approved account context, such as the Add Codex home.
/// Any text change including clearing is reported so the view can clear stale consent.
/// </summary>
public sealed class EnrollmentConsentChangeTracker
{
    private string _value;

    public EnrollmentConsentChangeTracker(string? initialValue = null) =>
        _value = initialValue ?? string.Empty;

    public bool Observe(string? value)
    {
        var next = value ?? string.Empty;
        if (string.Equals(_value, next, StringComparison.Ordinal))
        {
            return false;
        }

        _value = next;
        return true;
    }
}
