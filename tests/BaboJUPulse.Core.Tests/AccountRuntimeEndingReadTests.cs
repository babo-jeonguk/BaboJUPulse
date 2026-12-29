using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRuntimeEndingReadTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AReadThatOutlivesBothGracesKeepsTheOldObservationUntilARetrySucceeds(
        bool enrollment,
        bool canceled)
    {
        using var fixture = await EndingReadFixture.CreateAsync();
        var retained = fixture.Runtime.GetCurrentState()?.Observation;
        Assert.NotNull(retained);
        await fixture.StartBlockedReadAsync();
        using var cancellation = new CancellationTokenSource();

        var attempt = fixture.ReplaceAsync(enrollment, cancellation.Token);
        await fixture.ExpireAsync(EndingReadFixture.StopGrace);
        await fixture.WaitForTimerAsync(EndingReadFixture.CompletionGrace);
        if (canceled)
        {
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => attempt);
        }
        else
        {
            await fixture.ExpireAsync(EndingReadFixture.CompletionGrace);
            Assert.False(await attempt);
        }

        Assert.Equal(!canceled, fixture.Published(QuotaRefreshStatus.ActivationDeferred));
        Assert.Same(retained, fixture.Runtime.GetCurrentState()?.Observation);
        Assert.False(fixture.Runtime.IsEnabled);
        Assert.False(fixture.Runtime.Completion.IsCompleted);
        Assert.True(fixture.Runtime.RetiredReadsCompletion.IsCompleted);

        var early = fixture.ReplaceAsync(enrollment, CancellationToken.None);
        await fixture.ExpireAsync(EndingReadFixture.CompletionGrace);
        Assert.False(await early);
        Assert.Equal(2, fixture.Provider.Calls);

        fixture.Provider.ReleaseSuccess();
        await BoundedWait.ForAsync(fixture.Runtime.Completion, "the old read to end");
        Assert.False(fixture.Runtime.IsEnabled);
        Assert.True(await BoundedWait.ForAsync(
            fixture.ReplaceAsync(enrollment, CancellationToken.None),
            "the retry after the old read ended"));
        Assert.Equal(!enrollment, fixture.Runtime.IsEnabled);
        Assert.Equal(2, fixture.Provider.Calls);
    }

    [Fact]
    public async Task DisposalKeepsTheRunningReadsProviderUntilTheReadEnds()
    {
        using var fixture = await EndingReadFixture.CreateAsync();
        await fixture.StartBlockedReadAsync();
        var completion = fixture.Runtime.Completion;
        var publications = fixture.PublicationCount;

        fixture.Runtime.Dispose();
        fixture.Runtime.Dispose();
        var stop = fixture.Runtime.StopAsync();
        await fixture.ExpireAsync(EndingReadFixture.StopGrace);

        Assert.True(await stop);
        Assert.Equal(publications, fixture.PublicationCount);
        Assert.True(fixture.Runtime.RetiredReadsCompletion.IsCompleted);
        await fixture.AssertProviderReleasedOnlyAfterAsync(completion);
        Assert.Equal(publications, fixture.PublicationCount);
    }

    [Fact]
    public async Task RemovalReportsTheRunningReadAndKeepsItsProviderUntilTheReadEnds()
    {
        using var fixture = await EndingReadFixture.CreateAsync();
        await fixture.StartBlockedReadAsync();

        var removal = fixture.Runtime.RemoveAsync();
        await fixture.ExpireAsync(EndingReadFixture.StopGrace);

        Assert.True(await removal);
        var retired = fixture.RetiredReadsAtRemoval;
        Assert.NotNull(retired);
        await fixture.AssertProviderReleasedOnlyAfterAsync(retired);
        await BoundedWait.UntilAsync(
            () => fixture.Runtime.RetiredReadsCompletion.IsCompleted,
            "the ended read to be forgotten");
        Assert.Null(fixture.Runtime.GetCurrentState());
    }

    [Fact]
    public async Task ARetiredReadThatFaultsHasEndedButStillReportsItsFault()
    {
        var reads = new QuotaRetiredReads();
        var faulting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var other = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        reads.Add(faulting.Task);
        reads.Add(other.Task);
        var completion = reads.Completion;

        var wait = reads.WaitAsync(TimeSpan.FromMinutes(1), TimeProvider.System, CancellationToken.None);
        var failure = new InvalidOperationException("Injected read failure.");
        faulting.SetException(failure);
        Assert.False(wait.IsCompleted);
        other.SetResult();

        Assert.True(await BoundedWait.ForAsync(wait, "both retired reads to end"));
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => completion));
        Assert.True(reads.Completion.IsCompletedSuccessfully);
    }
}

internal sealed class EndingReadFixture : IDisposable
{
    internal static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(2);
    internal static readonly TimeSpan CompletionGrace = TimeSpan.FromSeconds(3);

    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly TestAccount _account = TestAccount.Create("antigravity", "Ending");
    private readonly object _publicationGate = new();
    private readonly List<QuotaRefreshStatus?> _publications = [];
    private int _providerReleases;

    private EndingReadFixture()
    {
        Provider = RuntimeManualSupport.CreateProvider(_account.Configuration);
        Runtime = AccountRuntimeFactory.Create(
            _time,
            new QuotaRefreshPolicy(
                minimumManualRefreshAge: TimeSpan.Zero,
                cleanupGrace: TimeSpan.FromMilliseconds(100),
                activationCompletionGrace: CompletionGrace),
            new ManualComposition(_account.Configuration.ProviderId, CreateOwnedProvider),
            (state, _) => Record(state?.Status));
    }

    internal AccountRuntime Runtime { get; }

    internal QuotaRefreshFakeProvider Provider { get; }

    /// <summary>
    /// The retired reads a subscriber sees when the removal is published.
    /// </summary>
    internal Task? RetiredReadsAtRemoval { get; private set; }

    internal int PublicationCount
    {
        get
        {
            lock (_publicationGate)
            {
                return _publications.Count;
            }
        }
    }

    private int ProviderReleases => Volatile.Read(ref _providerReleases);

    internal static async Task<EndingReadFixture> CreateAsync()
    {
        var fixture = new EndingReadFixture();
        Assert.True(await fixture.ReplaceAsync(enrollment: false, CancellationToken.None));
        Assert.True(fixture.Runtime.TryRequestRowRefresh(out _));
        _ = await RuntimeManualWaits.WaitForStatusAsync(fixture.Runtime, QuotaRefreshStatus.Ready);
        return fixture;
    }

    internal async Task StartBlockedReadAsync()
    {
        Provider.Blocks();
        await BoundedWait.UntilAsync(
            () => Runtime.TryRequestRowRefresh(out _),
            "the second read to be admitted");
        await Provider.WaitForCallsAsync(2);
    }

    internal async Task<bool> ReplaceAsync(bool enrollment, CancellationToken cancellationToken) =>
        enrollment
            ? await Runtime.PrepareForEnrollmentAsync(cancellationToken)
            : await Runtime.ActivateAsync(_account.Configuration, _account.Key, cancellationToken) ==
                QuotaActivationOutcome.Activated;

    internal Task WaitForTimerAsync(TimeSpan dueIn) =>
        BoundedWait.UntilAsync(() => _time.HasPendingTimer(dueIn), $"the timer due in {dueIn}");

    internal async Task ExpireAsync(TimeSpan dueIn)
    {
        await WaitForTimerAsync(dueIn);
        _time.Advance(dueIn);
    }

    internal bool Published(QuotaRefreshStatus status)
    {
        lock (_publicationGate)
        {
            return _publications.Contains(status);
        }
    }

    internal async Task AssertProviderReleasedOnlyAfterAsync(Task completion)
    {
        Assert.False(completion.IsCompleted);
        Assert.Equal(0, ProviderReleases);

        Provider.ReleaseSuccess();
        await BoundedWait.ForAsync(completion, "the running read to end");
        await BoundedWait.UntilAsync(() => ProviderReleases > 0, "the provider to be released");
        Assert.Equal(1, ProviderReleases);
    }

    public void Dispose()
    {
        Provider.ReleaseSuccess();
        Runtime.Dispose();
    }

    private OwnedProvider CreateOwnedProvider() =>
        new(Provider, () => Interlocked.Increment(ref _providerReleases));

    private void Record(QuotaRefreshStatus? status)
    {
        lock (_publicationGate)
        {
            if (status is null)
            {
                RetiredReadsAtRemoval = Runtime.RetiredReadsCompletion;
            }

            _publications.Add(status);
        }
    }

    private sealed class OwnedProvider(IQuotaProvider inner, Action onDispose) : IQuotaProvider, IDisposable
    {
        public ProviderId ProviderId => inner.ProviderId;

        public Task<QuotaReadResult> ReadQuotaAsync(QuotaAccount account, CancellationToken cancellationToken) =>
            inner.ReadQuotaAsync(account, cancellationToken);

        public void Dispose() => onDispose();
    }
}
