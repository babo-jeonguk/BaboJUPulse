using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>What a caller gets when the lifecycle changes while its state is being captured.</summary>
public sealed class AccountRuntimeStampRaceTests
{
    [Fact]
    public async Task AReadOvertakenByALocalFailureReturnsTheFailure()
    {
        using var race = new StampRace();
        await race.ActivateAsync();
        race.Time.BlockNextGetUtcNow();
        var read = Task.Run(race.Runtime.GetCurrentState);
        try
        {
            await race.Time.WaitForBlockedGetUtcNowAsync();
            await BoundedWait.ForAsync(Task.Run(race.Runtime.PublishBindingFailure), "the local failure");
        }
        finally
        {
            race.Time.ReleaseBlockedGetUtcNow();
        }

        var state = await BoundedWait.ForAsync(read, "the overtaken read");

        Assert.NotNull(state);
        Assert.Equal(QuotaRefreshStatus.BindingUnavailable, state.Status);
        Assert.False(state.IsEnabled);
        Assert.Equal(race.LastPublished?.LifecycleVersion, state.LifecycleVersion);
    }

    [Fact]
    public async Task AnAdmissionOvertakenByADisableStaysAdmittedWithoutAState()
    {
        using var race = new StampRace();
        await race.ActivateAsync();
        var reserved = race.HoldTheNextRefreshingPublication();
        var request = Task.Run(() =>
            (Admitted: race.Runtime.TryRequestRowRefresh(out var admission), Admission: admission));
        Task? disable = null;
        try
        {
            await BoundedWait.ForAsync(reserved, "the reservation to be published");
            disable = Task.Run(race.Runtime.PublishDisabled);
            await RuntimeManualWaits.WaitForDisabledAsync(race.Runtime);
        }
        finally
        {
            race.Time.ReleaseBlockedGetUtcNow();
        }

        var result = await BoundedWait.ForAsync(request, "the overtaken admission");
        await BoundedWait.ForAsync(disable, "the disable");

        Assert.True(result.Admitted);
        Assert.Null(result.Admission);
        Assert.False(race.Runtime.GetCurrentState()?.IsEnabled);
    }

    private sealed class StampRace : IDisposable
    {
        private readonly TestAccount _account = TestAccount.Create("antigravity", "Manual");
        private TaskCompletionSource? _reserved;

        internal StampRace()
        {
            Runtime = AccountRuntimeFactory.Create(
                Time,
                new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
                new ManualComposition(
                    _account.Configuration.ProviderId,
                    () => RuntimeManualSupport.CreateProvider(_account.Configuration)),
                Publish);
        }

        internal GatedTimeProvider Time { get; } =
            new(new ManualTimeProvider(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero)));

        internal AccountRuntime Runtime { get; }

        internal QuotaAccountState? LastPublished { get; private set; }

        internal Task<QuotaActivationOutcome> ActivateAsync() =>
            BoundedWait.ForAsync(
                Runtime.ActivateAsync(_account.Configuration, _account.Key, CancellationToken.None),
                "the account activation");

        /// <summary>Holds that publication until the gated clock is released.</summary>
        internal Task HoldTheNextRefreshingPublication()
        {
            _reserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return _reserved.Task;
        }

        public void Dispose() => Runtime.Dispose();

        private void Publish(QuotaAccountState? state, bool isEnabled)
        {
            Assert.Equal(state?.IsEnabled ?? false, isEnabled);
            LastPublished = state;
            if (state?.Status == QuotaRefreshStatus.Refreshing &&
                Interlocked.Exchange(ref _reserved, null) is { } reserved)
            {
                Time.BlockNextGetUtcNow();
                reserved.SetResult();
                _ = Time.GetUtcNow();
            }
        }
    }
}
