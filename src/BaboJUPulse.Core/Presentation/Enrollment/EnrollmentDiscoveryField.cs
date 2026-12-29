using System.IO;
using BaboJUPulse.Core.Presentation.Enrollment.Discovery;

namespace BaboJUPulse.Core.Presentation.Enrollment;

/// <summary>
/// What the Add editor shows for its target now, as one immediate notification.
/// <see cref="InvalidateConsent"/> tells the view to clear a consent that was granted for
/// the previous context. It never grants consent and must not be replayed later.
/// </summary>
/// <param name="Choices">Empty, or two or more candidates that need an explicit choice.</param>
public sealed record EnrollmentDiscoveryChange(
    string Text,
    IReadOnlyList<string> Choices,
    bool InvalidateConsent);

/// <summary>
/// Owns the discovery lifetime of one mounted Add editor: when a read-only lookup may
/// start, which run may still publish, and which changes invalidate consent. A unique
/// candidate prefills only an untouched target, several candidates wait for an explicit
/// choice, and an explicit edit, Browse, or choice ends discovery for this editor.
///
/// The owner calls every member on one serialized context, and the render callback runs
/// there synchronously. A change is reported only when something changed.
/// </summary>
public sealed class EnrollmentDiscoveryField
{
    private static readonly IReadOnlyList<string> NoChoices = Array.Empty<string>();

    private readonly EnrollmentDiscoveryTarget _target;
    private readonly IEnrollmentDiscoverySource? _source;
    private Action<EnrollmentDiscoveryChange>? _render;
    private CancellationTokenSource? _run;
    private DiscoveryPhase _phase;
    private string _text;
    private string? _codexHome;
    private IReadOnlyList<string> _choices = NoChoices;

    /// <param name="source">Null disables the lookup; edits still invalidate consent.</param>
    /// <param name="initialCodexHome">
    /// The current Add Codex home, or null when the editor has none. It changes the approved
    /// context but is never discovered.
    /// </param>
    public EnrollmentDiscoveryField(
        EnrollmentDiscoveryTarget target,
        IEnrollmentDiscoverySource? source,
        Action<EnrollmentDiscoveryChange> render,
        string? initialText = null,
        string? initialCodexHome = null)
    {
        ArgumentNullException.ThrowIfNull(render);
        if (initialCodexHome is not null && target != EnrollmentDiscoveryTarget.CodexExecutable)
        {
            throw new ArgumentException("Only a Codex target has a Codex home.", nameof(initialCodexHome));
        }

        _target = target;
        _source = source;
        _render = render;
        _text = initialText ?? string.Empty;
        _codexHome = initialCodexHome;
        _phase = _text.Length == 0 ? DiscoveryPhase.Open : DiscoveryPhase.Settled;
    }

    private enum DiscoveryPhase
    {
        /// <summary>Untouched; the next activation may look for candidates.</summary>
        Open,

        /// <summary>A run may still publish its result.</summary>
        Searching,

        /// <summary>A complete result or an explicit target ended discovery.</summary>
        Settled,

        /// <summary>The editor is gone and nothing may be published.</summary>
        Retired,
    }

    /// <summary>
    /// Starts a lookup when the target is still open, replacing one that is outstanding. The
    /// task covers that run through its cleanup, even when a later run replaces it.
    /// </summary>
    public Task ActivateAsync()
    {
        if (_source is not { } source)
        {
            return Task.CompletedTask;
        }

        if (_run is not null)
        {
            Cancel();
        }

        if (_phase != DiscoveryPhase.Open || _run is not null)
        {
            return Task.CompletedTask;
        }

        var run = new CancellationTokenSource();
        _run = run;
        _phase = DiscoveryPhase.Searching;
        return RunAsync(source, run);
    }

    /// <summary>
    /// Stops the outstanding run and keeps the target, choices, and consent. An untouched
    /// target can be activated again.
    /// </summary>
    public void Cancel()
    {
        if (_phase == DiscoveryPhase.Searching)
        {
            _phase = DiscoveryPhase.Open;
        }

        // The run disposes its own source after it unwinds, so it is only signaled here.
        var run = _run;
        _run = null;
        run?.Cancel();
    }

    public void Edit(string? text)
    {
        var next = text ?? string.Empty;
        if (!string.Equals(_text, next, StringComparison.Ordinal))
        {
            SetTarget(next);
        }
    }

    /// <summary>Takes a Browse result as an explicit target, even when the text is unchanged.</summary>
    public void Browse(string? path) => SetTarget(path ?? string.Empty);

    public void Choose(string? candidate)
    {
        if (candidate is not null && _choices.Contains(candidate, StringComparer.Ordinal))
        {
            SetTarget(candidate);
        }
    }

    public void EditCodexHome(string? text)
    {
        var next = text ?? string.Empty;
        if (_codexHome is null || string.Equals(_codexHome, next, StringComparison.Ordinal))
        {
            return;
        }

        _codexHome = next;
        _render?.Invoke(new EnrollmentDiscoveryChange(_text, _choices, InvalidateConsent: true));
    }

    /// <summary>
    /// Ends this editor's discovery for good. Nothing is rendered afterwards, and a run that
    /// ignores cancellation finishes on its own.
    /// </summary>
    public void Detach()
    {
        _phase = DiscoveryPhase.Retired;
        _render = null;
        _choices = NoChoices;
        Cancel();
    }

    private async Task RunAsync(IEnrollmentDiscoverySource source, CancellationTokenSource run)
    {
        try
        {
            // A canceled lookup has no result and leaves the phase to whoever canceled it.
            if (await DiscoverAsync(source, run.Token).ConfigureAwait(true) is { } result &&
                ReferenceEquals(_run, run) &&
                _phase == DiscoveryPhase.Searching)
            {
                Commit(result);
            }
        }
        finally
        {
            if (ReferenceEquals(_run, run))
            {
                _run = null;
            }

            run.Dispose();
        }
    }

    private async Task<EnrollmentDiscoveryResult?> DiscoverAsync(
        IEnrollmentDiscoverySource source,
        CancellationToken cancellationToken)
    {
        try
        {
            return await EnrollmentPathDiscovery
                .DiscoverAsync(_target, source, cancellationToken)
                .ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or
                InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return EnrollmentDiscoveryResult.Incomplete(NoChoices);
        }
    }

    private void Commit(EnrollmentDiscoveryResult result)
    {
        if (!result.IsComplete)
        {
            _phase = DiscoveryPhase.Open;
            return;
        }

        _phase = DiscoveryPhase.Settled;
        if (result.Candidates.Count > 1)
        {
            _choices = Array.AsReadOnly(result.Candidates.ToArray());
            _render?.Invoke(new EnrollmentDiscoveryChange(_text, _choices, InvalidateConsent: false));
        }
        else if (result.Candidates.Count == 1 && !string.IsNullOrWhiteSpace(result.Candidates[0]))
        {
            SetTarget(result.Candidates[0]);
        }
    }

    private void SetTarget(string next)
    {
        if (_phase == DiscoveryPhase.Retired)
        {
            return;
        }

        var changed = !string.Equals(_text, next, StringComparison.Ordinal);
        var hidesChoices = _choices.Count > 0;
        _phase = DiscoveryPhase.Settled;
        _text = next;
        _choices = NoChoices;
        if (changed || hidesChoices)
        {
            _render?.Invoke(new EnrollmentDiscoveryChange(_text, _choices, changed));
        }
    }
}
