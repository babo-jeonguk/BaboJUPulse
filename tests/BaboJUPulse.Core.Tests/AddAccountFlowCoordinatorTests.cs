using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AddAccountFlowCoordinatorTests
{
    private static readonly ProviderId Codex = new("codex");
    private static readonly ProviderId Claude = new("claude-code");
    private static readonly ProviderId OpenCode = new("opencode-go");

    [Fact]
    public async Task ReusesOneDraftPerProviderPreservesDraftAndConsentAcrossBackAndCleansUpOnce()
    {
        var host = new FakeFlowHost(
            [
                Available(Codex, Claude),
                Available(Codex, Claude),
                Available(Codex, Claude),
                Available(Codex, Claude),
                Available(Codex, Claude),
                Available(Codex, Claude),
            ],
            Codex,
            Claude,
            Codex);
        host.OnShow(Codex, draft =>
        {
            if (draft.ShowCount == 1)
            {
                draft.Text = "alpha";
                draft.Consent = true;
                return EnrollmentExit.Back;
            }

            Assert.Equal("alpha", draft.Text);
            Assert.True(draft.Consent);
            return EnrollmentExit.Confirm;
        });
        host.OnShow(Claude, draft =>
        {
            draft.Text = "beta";
            draft.Consent = false;
            return EnrollmentExit.Back;
        });

        await AddAccountFlowCoordinator.RunAsync(host, CancellationToken.None);

        Assert.Equal(3, host.ChooserCalls.Count);
        Assert.Equal([null, Codex, Claude], host.ChooserCalls.Select(call => call.RememberedProvider).ToArray());
        Assert.Equal(2, host.CreatedDrafts.Count);
        var codex = host.FindDraft(Codex);
        var claude = host.FindDraft(Claude);
        Assert.Equal(2, codex.ShowCount);
        Assert.Equal(1, claude.ShowCount);
        Assert.Equal("alpha", codex.Text);
        Assert.True(codex.Consent);
        Assert.Equal("beta", claude.Text);
        Assert.False(claude.Consent);
        Assert.Equal(1, codex.CleanupCount);
        Assert.Equal(1, claude.CleanupCount);

        var enrollment = Assert.Single(host.Enrollments);
        Assert.Equal(Codex, enrollment.ProviderId);
        Assert.Same(codex, enrollment.Draft);
        Assert.Equal("alpha", enrollment.Draft.Text);
        Assert.True(enrollment.Draft.Consent);
    }

    [Fact]
    public async Task RefreshesEligibilityBeforeEnrollmentAndDropsIneligibleRememberedSelection()
    {
        var host = new FakeFlowHost(
            [
                Available(Codex, Claude),
                Available(Claude),
                Available(Claude),
                Available(Claude),
            ],
            Codex,
            Claude);
        host.OnShow(Claude, draft =>
        {
            draft.Text = "kept";
            draft.Consent = true;
            return EnrollmentExit.Confirm;
        });

        await AddAccountFlowCoordinator.RunAsync(host, CancellationToken.None);

        Assert.Equal(2, host.ChooserCalls.Count);
        Assert.Null(host.ChooserCalls[0].RememberedProvider);
        Assert.Null(host.ChooserCalls[1].RememberedProvider);
        Assert.Equal([Claude], host.ChooserCalls[1].EligibleProviderIds);
        Assert.DoesNotContain(host.CreatedDrafts, draft => draft.ProviderId == Codex);
        var claude = host.FindDraft(Claude);
        Assert.Equal(1, claude.CleanupCount);
        var enrollment = Assert.Single(host.Enrollments);
        Assert.Equal(Claude, enrollment.ProviderId);
        Assert.Same(claude, enrollment.Draft);
    }

    [Fact]
    public async Task BackPreservesSelectionOnlyWhileEligible()
    {
        var host = new FakeFlowHost(
            [
                Available(Codex, Claude),
                Available(Codex, Claude),
                Available(Claude),
            ],
            Codex,
            null);
        host.OnShow(Codex, _ => EnrollmentExit.Back);

        await AddAccountFlowCoordinator.RunAsync(host, CancellationToken.None);

        Assert.Equal(2, host.ChooserCalls.Count);
        Assert.Null(host.ChooserCalls[0].RememberedProvider);
        Assert.Null(host.ChooserCalls[1].RememberedProvider);
        Assert.Equal([Claude], host.ChooserCalls[1].EligibleProviderIds);
        Assert.Equal(1, host.FindDraft(Codex).CleanupCount);
        Assert.Empty(host.Enrollments);
    }

    [Fact]
    public async Task InitialZeroProviderAndReadOnlyAvailabilityShowMessagesWithoutChooserOrDraft()
    {
        var zero = new FakeFlowHost([Unavailable("none available", isReadOnly: false)]);
        await AddAccountFlowCoordinator.RunAsync(zero, CancellationToken.None);
        var zeroNotice = Assert.Single(zero.Unavailable);
        Assert.Equal("none available", zeroNotice.UnavailableMessage);
        Assert.False(zeroNotice.IsReadOnlyCollection);
        Assert.Empty(zero.ChooserCalls);
        Assert.Empty(zero.CreatedDrafts);

        var readOnly = new FakeFlowHost([Unavailable("read-only recovery", isReadOnly: true)]);
        await AddAccountFlowCoordinator.RunAsync(readOnly, CancellationToken.None);
        var readOnlyNotice = Assert.Single(readOnly.Unavailable);
        Assert.Equal("read-only recovery", readOnlyNotice.UnavailableMessage);
        Assert.True(readOnlyNotice.IsReadOnlyCollection);
        Assert.Empty(readOnly.ChooserCalls);
        Assert.Empty(readOnly.CreatedDrafts);
    }

    [Fact]
    public async Task EligibilityBecomingZeroOnRefreshShowsUnavailableWithoutOpeningEnrollment()
    {
        var host = new FakeFlowHost(
            [
                Available(Codex),
                Unavailable("collection became read-only", isReadOnly: true),
            ],
            Codex);

        await AddAccountFlowCoordinator.RunAsync(host, CancellationToken.None);

        var notice = Assert.Single(host.Unavailable);
        Assert.Equal("collection became read-only", notice.UnavailableMessage);
        Assert.True(notice.IsReadOnlyCollection);
        Assert.Single(host.ChooserCalls);
        Assert.Empty(host.CreatedDrafts);
        Assert.Empty(host.Enrollments);
    }

    [Fact]
    public async Task BackThenZeroProviderReentryRefreshesAndShowsUnavailableMessage()
    {
        var host = new FakeFlowHost(
            [
                Available(Codex),
                Available(Codex),
                Unavailable("last provider became unavailable", isReadOnly: false),
            ],
            Codex);
        host.OnShow(Codex, _ => EnrollmentExit.Back);

        await AddAccountFlowCoordinator.RunAsync(host, CancellationToken.None);

        var notice = Assert.Single(host.Unavailable);
        Assert.Equal("last provider became unavailable", notice.UnavailableMessage);
        Assert.False(notice.IsReadOnlyCollection);
        Assert.Single(host.ChooserCalls);
        Assert.Equal(1, host.FindDraft(Codex).CleanupCount);
        Assert.Empty(host.Enrollments);
    }

    [Fact]
    public async Task CancelAndBackCancelPerformZeroWritesAndCleanUpVisitedDraftsOnce()
    {
        var canceledChooser = new FakeFlowHost([Available(Codex)], (ProviderId?)null);
        await AddAccountFlowCoordinator.RunAsync(canceledChooser, CancellationToken.None);
        Assert.Empty(canceledChooser.CreatedDrafts);
        Assert.Empty(canceledChooser.Enrollments);

        var backThenCancel = new FakeFlowHost(
            [
                Available(Codex),
                Available(Codex),
                Available(Codex),
            ],
            Codex,
            null);
        backThenCancel.OnShow(Codex, _ => EnrollmentExit.Back);
        await AddAccountFlowCoordinator.RunAsync(backThenCancel, CancellationToken.None);
        Assert.Equal(2, backThenCancel.ChooserCalls.Count);
        Assert.Equal(Codex, backThenCancel.ChooserCalls[1].RememberedProvider);
        Assert.Equal(1, backThenCancel.FindDraft(Codex).CleanupCount);
        Assert.Empty(backThenCancel.Enrollments);

        var canceledEnrollment = new FakeFlowHost(
            [
                Available(Codex),
                Available(Codex),
            ],
            Codex);
        canceledEnrollment.OnShow(Codex, _ => EnrollmentExit.Cancel);
        await AddAccountFlowCoordinator.RunAsync(canceledEnrollment, CancellationToken.None);
        Assert.Equal(1, canceledEnrollment.FindDraft(Codex).CleanupCount);
        Assert.Empty(canceledEnrollment.Enrollments);
    }

    [Fact]
    public async Task CancellationPerformsNoWritesAndCleansUpVisitedDraft()
    {
        using var cancellation = new CancellationTokenSource();
        var host = new FakeFlowHost(
            [
                Available(Codex),
                Available(Codex),
            ],
            Codex);
        host.OnShow(Codex, _ =>
        {
            cancellation.Cancel();
            return EnrollmentExit.Back;
        });

        await AddAccountFlowCoordinator.RunAsync(host, cancellation.Token);

        Assert.Single(host.ChooserCalls);
        Assert.Equal(1, host.FindDraft(Codex).CleanupCount);
        Assert.Empty(host.Enrollments);
    }

    [Fact]
    public async Task CancellationAfterFirstAvailabilityAwaitSuppressesUnavailableNotice()
    {
        using var cancellation = new CancellationTokenSource();
        var host = new FakeFlowHost([Unavailable("read-only recovery", isReadOnly: true)])
        {
            BeforeReturningAvailability = cancellation.Cancel,
        };

        await AddAccountFlowCoordinator.RunAsync(host, cancellation.Token);

        Assert.Empty(host.Unavailable);
        Assert.Empty(host.ChooserCalls);
        Assert.Empty(host.CreatedDrafts);
        Assert.Empty(host.Enrollments);
    }

    [Fact]
    public async Task CancellationAfterSecondAvailabilityAwaitSuppressesDraftCreationAndShow()
    {
        using var cancellation = new CancellationTokenSource();
        var calls = 0;
        var host = new FakeFlowHost(
            [
                Available(Codex),
                Available(Codex),
            ],
            Codex)
        {
            BeforeReturningAvailability = () =>
            {
                calls++;
                if (calls == 2)
                {
                    cancellation.Cancel();
                }
            },
        };
        host.OnShow(Codex, _ => EnrollmentExit.Confirm);

        await AddAccountFlowCoordinator.RunAsync(host, cancellation.Token);

        Assert.Single(host.ChooserCalls);
        Assert.Empty(host.CreatedDrafts);
        Assert.Empty(host.Enrollments);
    }

    [Fact]
    public async Task CancellationAfterAvailabilityAwaitOnReentryCleansVisitedDraftOnceWithoutNewEnrollment()
    {
        using var cancellation = new CancellationTokenSource();
        var calls = 0;
        var host = new FakeFlowHost(
            [
                Available(Codex),
                Available(Codex),
                Available(Codex),
            ],
            Codex,
            Codex)
        {
            BeforeReturningAvailability = () =>
            {
                calls++;
                if (calls == 3)
                {
                    cancellation.Cancel();
                }
            },
        };
        host.OnShow(Codex, _ => EnrollmentExit.Back);

        await AddAccountFlowCoordinator.RunAsync(host, cancellation.Token);

        Assert.Single(host.ChooserCalls);
        var draft = host.FindDraft(Codex);
        Assert.Equal(1, draft.ShowCount);
        Assert.Equal(1, draft.CleanupCount);
        Assert.Empty(host.Enrollments);
    }

    private static AddAccountProviderAvailability Available(params ProviderId[] providerIds) =>
        new(
            providerIds
                .Select(providerId => EnrollmentPresentation.Describe(
                    providerId,
                    providerId.Value,
                    providerId.Value))
                .ToArray(),
            UnavailableMessage: null,
            IsReadOnlyCollection: false);

    private static AddAccountProviderAvailability Unavailable(string message, bool isReadOnly) =>
        new([], message, isReadOnly);

    private sealed class FakeFlowHost : IAddAccountFlowHost
    {
        private readonly Queue<AddAccountProviderAvailability> _availability;
        private readonly Queue<ProviderId?> _selections;
        private readonly Dictionary<ProviderId, Func<FakeDraft, EnrollmentExit>> _behaviors = [];

        internal FakeFlowHost(
            IEnumerable<AddAccountProviderAvailability> availability,
            params ProviderId?[] selections)
        {
            _availability = new Queue<AddAccountProviderAvailability>(availability);
            _selections = new Queue<ProviderId?>(selections);
        }

        internal List<ChooserCall> ChooserCalls { get; } = [];

        internal List<AddAccountProviderAvailability> Unavailable { get; } = [];

        internal List<FakeDraft> CreatedDrafts { get; } = [];

        internal List<(ProviderId ProviderId, FakeDraft Draft)> Enrollments { get; } = [];

        internal Action? BeforeReturningAvailability { get; set; }

        internal void OnShow(ProviderId providerId, Func<FakeDraft, EnrollmentExit> behavior) =>
            _behaviors.Add(providerId, behavior);

        internal FakeDraft FindDraft(ProviderId providerId) =>
            CreatedDrafts.Single(draft => draft.ProviderId == providerId);

        public Task<AddAccountProviderAvailability> GetAvailabilityAsync(
            CancellationToken cancellationToken)
        {
            var availability = _availability.Dequeue();
            BeforeReturningAvailability?.Invoke();
            return Task.FromResult(availability);
        }

        public void ShowUnavailable(AddAccountProviderAvailability availability) =>
            Unavailable.Add(availability);

        public ProviderId? ShowChooser(
            IReadOnlyList<ProviderEnrollmentPresentation> eligibleProviders,
            ProviderId? rememberedProvider)
        {
            ChooserCalls.Add(
                new ChooserCall(
                    eligibleProviders.Select(provider => provider.ProviderId).ToArray(),
                    rememberedProvider));
            return _selections.Dequeue();
        }

        public IAddAccountEnrollmentDraft CreateEnrollmentDraft(ProviderId providerId)
        {
            var behavior = _behaviors.TryGetValue(providerId, out var configured)
                ? configured
                : static _ => EnrollmentExit.Cancel;
            var draft = new FakeDraft(providerId, behavior);
            CreatedDrafts.Add(draft);
            return draft;
        }

        public Task EnrollAsync(
            ProviderId providerId,
            IAddAccountEnrollmentDraft draft,
            CancellationToken cancellationToken)
        {
            var fake = Assert.IsType<FakeDraft>(draft);
            Enrollments.Add((providerId, fake));
            return Task.CompletedTask;
        }
    }

    private sealed record ChooserCall(
        ProviderId[] EligibleProviderIds,
        ProviderId? RememberedProvider);

    private sealed class FakeDraft : IAddAccountEnrollmentDraft
    {
        private readonly Func<FakeDraft, EnrollmentExit> _onShow;

        internal FakeDraft(ProviderId providerId, Func<FakeDraft, EnrollmentExit> onShow)
        {
            ProviderId = providerId;
            _onShow = onShow;
        }

        internal ProviderId ProviderId { get; }

        internal int ShowCount { get; private set; }

        internal int CleanupCount { get; private set; }

        internal string Text { get; set; } = string.Empty;

        internal bool Consent { get; set; }

        public EnrollmentExit Show()
        {
            ShowCount++;
            return _onShow(this);
        }

        public void Cleanup() => CleanupCount++;
    }
}
