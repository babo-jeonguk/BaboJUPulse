using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas.Discovery;

namespace BaboJUPulse.Core.Tests;

public sealed class EnrollmentDiscoveryFieldTests
{
    [Fact]
    public void UniqueCandidatePrefillsOnlyAnUntouchedFieldAndReportsTargetChange()
    {
        var field = new EnrollmentDiscoveryField();
        Assert.True(field.CanStartDiscovery);
        var generation = field.BeginDiscovery();

        var update = field.ApplyDiscovery(
            generation,
            EnrollmentDiscoveryResult.Complete([@"C:\Tools\codex.exe"]));

        Assert.Equal(EnrollmentDiscoveryUpdateKind.Prefilled, update.Kind);
        Assert.Equal(@"C:\Tools\codex.exe", update.Path);
        Assert.True(update.TargetChanged);
        Assert.Equal(@"C:\Tools\codex.exe", field.Text);
        Assert.False(field.CanStartDiscovery);
    }

    [Fact]
    public void LateUniqueResultNeverOverwritesAManualEdit()
    {
        var field = new EnrollmentDiscoveryField();
        var generation = field.BeginDiscovery();

        Assert.True(field.NoteUserEdit(@"D:\Manual\codex.exe"));
        var update = field.ApplyDiscovery(
            generation,
            EnrollmentDiscoveryResult.Complete([@"C:\Tools\codex.exe"]));

        Assert.Equal(EnrollmentDiscoveryUpdateKind.Ignored, update.Kind);
        Assert.False(update.TargetChanged);
        Assert.Equal(@"D:\Manual\codex.exe", field.Text);
        Assert.False(field.CanStartDiscovery);
    }

    [Fact]
    public void MultipleCandidatesRemainAnExplicitChoiceAndApplyOnlyAListedCandidate()
    {
        var field = new EnrollmentDiscoveryField();
        var generation = field.BeginDiscovery();

        var choices = field.ApplyDiscovery(
            generation,
            EnrollmentDiscoveryResult.Complete(
                [@"C:\First\codex.exe", @"C:\Second\codex.exe"]));

        Assert.Equal(EnrollmentDiscoveryUpdateKind.ChoicesAvailable, choices.Kind);
        Assert.False(choices.TargetChanged);
        Assert.Equal(string.Empty, field.Text);
        Assert.True(field.HasChoices);
        Assert.Equal(
            [@"C:\First\codex.exe", @"C:\Second\codex.exe"],
            field.Choices);

        var rejected = field.ChooseCandidate(@"C:\Elsewhere\codex.exe");
        Assert.Equal(EnrollmentDiscoveryUpdateKind.Ignored, rejected.Kind);
        Assert.Equal(string.Empty, field.Text);

        var selected = field.ChooseCandidate(@"C:\Second\codex.exe");
        Assert.Equal(EnrollmentDiscoveryUpdateKind.ChoiceApplied, selected.Kind);
        Assert.True(selected.TargetChanged);
        Assert.Equal(@"C:\Second\codex.exe", field.Text);
        Assert.False(field.HasChoices);
    }

    [Fact]
    public void CancellationRejectsLateResultsAndAllowsAFreshRunOnReturn()
    {
        var field = new EnrollmentDiscoveryField();
        var first = field.BeginDiscovery();
        field.CancelDiscovery();

        var late = field.ApplyDiscovery(
            first,
            EnrollmentDiscoveryResult.Complete([@"C:\Tools\codex.exe"]));

        Assert.Equal(EnrollmentDiscoveryUpdateKind.Ignored, late.Kind);
        Assert.Equal(string.Empty, field.Text);
        Assert.True(field.CanStartDiscovery);

        var second = field.BeginDiscovery();
        Assert.NotEqual(first, second);
        var applied = field.ApplyDiscovery(
            second,
            EnrollmentDiscoveryResult.Complete([@"C:\Tools\codex.exe"]));
        Assert.Equal(EnrollmentDiscoveryUpdateKind.Prefilled, applied.Kind);
    }

    [Fact]
    public void ZeroMissingOrIncompleteResultsLeaveManualEntryAvailable()
    {
        var zero = new EnrollmentDiscoveryField();
        var zeroUpdate = zero.ApplyDiscovery(
            zero.BeginDiscovery(),
            EnrollmentDiscoveryResult.Empty);
        Assert.Equal(EnrollmentDiscoveryUpdateKind.NoCandidate, zeroUpdate.Kind);
        Assert.False(zeroUpdate.TargetChanged);
        Assert.Equal(string.Empty, zero.Text);
        Assert.False(zero.CanStartDiscovery);

        var incomplete = new EnrollmentDiscoveryField();
        var incompleteUpdate = incomplete.ApplyDiscovery(
            incomplete.BeginDiscovery(),
            EnrollmentDiscoveryResult.Incomplete([@"C:\Tools\codex.exe"]));
        Assert.Equal(EnrollmentDiscoveryUpdateKind.Ignored, incompleteUpdate.Kind);
        Assert.Equal(string.Empty, incomplete.Text);
        Assert.True(incomplete.CanStartDiscovery);
        Assert.True(incomplete.NoteUserEdit(@"C:\Manual\codex.exe"));
    }

    [Fact]
    public void BrowseSelectionIsManualOverrideAndReportsConsentInvalidation()
    {
        var field = new EnrollmentDiscoveryField();
        var generation = field.BeginDiscovery();

        Assert.True(field.SetTargetFromBrowse(@"C:\Browse\codex.exe"));
        var late = field.ApplyDiscovery(
            generation,
            EnrollmentDiscoveryResult.Complete([@"C:\Tools\codex.exe"]));

        Assert.Equal(EnrollmentDiscoveryUpdateKind.Ignored, late.Kind);
        Assert.Equal(@"C:\Browse\codex.exe", field.Text);
        Assert.False(field.CanStartDiscovery);
        Assert.False(field.SetTargetFromBrowse(@"C:\Browse\codex.exe"));
    }

    [Fact]
    public void ConsentChangeTrackerReportsTypingAndClearingAndIgnoresSameValue()
    {
        var tracker = new EnrollmentConsentChangeTracker();
        Assert.False(tracker.Observe(string.Empty));
        Assert.False(tracker.Observe(null));
        Assert.True(tracker.Observe(@"C:\Home"));
        Assert.False(tracker.Observe(@"C:\Home"));
        Assert.True(tracker.Observe(string.Empty));
        Assert.False(tracker.Observe(string.Empty));

        var prefilled = new EnrollmentConsentChangeTracker(@"C:\Other");
        Assert.False(prefilled.Observe(@"C:\Other"));
        Assert.True(prefilled.Observe(string.Empty));
    }

    [Fact]
    public void EditAfterDiscoveryPrefillInvalidatesConsentForTheNewTarget()
    {
        var field = new EnrollmentDiscoveryField();
        var generation = field.BeginDiscovery();
        var prefill = field.ApplyDiscovery(
            generation,
            EnrollmentDiscoveryResult.Complete([@"C:\Tools\codex.exe"]));
        Assert.True(prefill.TargetChanged);

        Assert.True(field.NoteUserEdit(@"C:\Manual\antigravity.exe"));
        Assert.Equal(@"C:\Manual\antigravity.exe", field.Text);
        Assert.False(field.NoteUserEdit(@"C:\Manual\antigravity.exe"));
    }
}
