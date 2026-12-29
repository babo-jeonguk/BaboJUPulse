using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountRuntimeManualAdmissionTests
{
    [Fact]
    public async Task ActivationOfAManualAccountPublishesNotCheckedAndReadsNothing()
    {
        using var fixture = new RuntimeManualFixture();
        await fixture.ActivateAsync();

        var state = fixture.Runtime.GetCurrentState();
        Assert.NotNull(state);
        Assert.Equal(QuotaRefreshStatus.NotChecked, state.Status);
        Assert.True(state.IsExplicitManual);
        Assert.False(state.IsNotificationEligible);
        await RuntimeManualWaits.AssertNoCallsAsync(fixture.Provider);

        Assert.False(fixture.Runtime.TryRequestRefresh(QuotaRefreshTrigger.Startup));
        Assert.False(fixture.Runtime.TryRequestRefresh(QuotaRefreshTrigger.Scheduled));
        Assert.False(fixture.Runtime.TryRequestRefresh(QuotaRefreshTrigger.PopupOpen));
        Assert.False(fixture.Runtime.TryRequestRefresh(QuotaRefreshTrigger.Manual));
        await RuntimeManualWaits.AssertNoCallsAsync(fixture.Provider);
    }

    [Fact]
    public async Task OneManualRequestStartsExactlyOneRead()
    {
        using var fixture = new RuntimeManualFixture();
        await fixture.ActivateAsync();

        Assert.True(fixture.RequestRowRefresh(out var admission));
        Assert.NotNull(admission);
        Assert.Equal(QuotaRefreshStatus.Refreshing, admission.Status);
        Assert.False(admission.CanRequestManualRefresh);
        Assert.True(admission.IsEnabled);
        Assert.True(admission.LifecycleVersion > 0);
        Assert.True(admission.RuntimeGeneration is not null);
        await fixture.Provider.WaitForCallsAsync(1);

        var state = await RuntimeManualWaits.WaitForObservationAsync(fixture.Runtime);
        Assert.NotNull(state.Observation);
        await RuntimeManualWaits.AssertNoAdditionalCallsAsync(fixture.Provider);
        Assert.Equal(1, fixture.Provider.Calls);
    }

    [Fact]
    public async Task ASecondRequestWhileActiveIsIgnoredAndNotQueued()
    {
        using var fixture = new RuntimeManualFixture();
        fixture.Provider.Blocks();
        await fixture.ActivateAsync();

        Assert.True(fixture.RequestRowRefresh(out var firstAdmission));
        Assert.NotNull(firstAdmission);
        Assert.False(fixture.RequestRowRefresh(out var rejectedAdmission));
        Assert.Null(rejectedAdmission);
        await fixture.Provider.WaitForCallsAsync(1);
        Assert.False(fixture.RequestRowRefresh(out var activeAdmission));
        Assert.Null(activeAdmission);

        fixture.Provider.ReleaseSuccess();
        await RuntimeManualWaits.WaitForObservationAsync(fixture.Runtime);
        await RuntimeManualWaits.AssertNoAdditionalCallsAsync(fixture.Provider);
        Assert.Equal(1, fixture.Provider.Calls);
    }

    [Fact]
    public async Task AStoppedCoordinatorStartsNothing()
    {
        using var fixture = new RuntimeManualFixture();
        await fixture.ActivateAsync();

        _ = await fixture.Runtime.StopAsync();

        Assert.False(fixture.Runtime.TryRequestRowRefresh(out var admission));
        Assert.Null(admission);
        await RuntimeManualWaits.AssertNoCallsAsync(fixture.Provider);
        var state = fixture.Runtime.GetCurrentState();
        Assert.NotNull(state);
        Assert.False(state.IsEnabled);
        Assert.NotEqual(QuotaRefreshStatus.Refreshing, state.Status);
        Assert.False(state.CanRequestManualRefresh);
    }

    [Fact]
    public async Task AReplacedCoordinatorStartsNothingAndTheReplacementStartsOneRead()
    {
        var account = TestAccount.Create("antigravity", "Manual");
        var firstProvider = RuntimeManualSupport.CreateProvider(account.Configuration);
        var secondProvider = RuntimeManualSupport.CreateProvider(account.Configuration);
        using var fixture = new RuntimeManualFixture(
            account,
            [firstProvider, secondProvider]);
        await fixture.ActivateAsync();
        await fixture.ActivateAsync();

        Assert.True(fixture.RequestRowRefresh(out var admission));
        Assert.NotNull(admission);
        await secondProvider.WaitForCallsAsync(1);
        await RuntimeManualWaits.WaitForObservationAsync(fixture.Runtime);
        Assert.Equal(0, firstProvider.Calls);
        Assert.Equal(1, secondProvider.Calls);
    }

    [Fact]
    public async Task DisableOrPrepareBetweenSelectionAndReservationRejectsOldLifecycle()
    {
        using var fixture = new RuntimeManualFixture();
        await BoundedWait.ForAsync(fixture.ActivateAsync(), "the account activation");
        fixture.Time.BlockNextGetUtcNow();
        var requestTask = Task.Run(() =>
            fixture.Runtime.TryRequestRowRefresh(out var admission) ? admission : null);
        try
        {
            await fixture.Time.WaitForBlockedGetUtcNowAsync();
            fixture.Runtime.PublishDisabled();
        }
        finally
        {
            fixture.Time.ReleaseBlockedGetUtcNow();
        }

        Assert.Null(await BoundedWait.ForAsync(requestTask, "the old lifecycle request rejection"));
        await RuntimeManualWaits.AssertNoCallsAsync(fixture.Provider);
        var state = fixture.Runtime.GetCurrentState();
        Assert.NotNull(state);
        Assert.False(state.IsEnabled);
        Assert.NotEqual(QuotaRefreshStatus.Refreshing, state.Status);
    }

    [Fact]
    public async Task PrepareBetweenSelectionAndReservationRejectsOldLifecycle()
    {
        using var fixture = new RuntimeManualFixture();
        await BoundedWait.ForAsync(fixture.ActivateAsync(), "the account activation");
        fixture.Time.BlockNextGetUtcNow();
        var requestTask = Task.Run(() =>
            fixture.Runtime.TryRequestRowRefresh(out var admission) ? admission : null);
        Task<bool>? prepareTask = null;
        try
        {
            await fixture.Time.WaitForBlockedGetUtcNowAsync();
            prepareTask = fixture.StartPrepareForEnrollment();
            await RuntimeManualWaits.WaitForDisabledAsync(fixture.Runtime);
        }
        finally
        {
            fixture.Time.ReleaseBlockedGetUtcNow();
        }

        Assert.Null(await RuntimeManualFixture.WaitForOldLifecycleRequestAsync(requestTask));
        if (prepareTask is null)
        {
            throw new InvalidOperationException("The prepare task was not started.");
        }

        Assert.True(await RuntimeManualFixture.WaitForPrepareAsync(prepareTask));
        await RuntimeManualWaits.AssertNoCallsAsync(fixture.Provider);
        var state = fixture.Runtime.GetCurrentState();
        Assert.NotNull(state);
        Assert.False(state.IsEnabled);
        Assert.NotEqual(QuotaRefreshStatus.Refreshing, state.Status);
    }

    [Fact]
    public async Task ReplacementAtFirstAdmissionDoesNotTransferItsSnapshot()
    {
        var result = await RuntimeManualScenarios.RunFirstAdmissionReplacementAsync();

        Assert.False(result.RequestAdmitted);
        Assert.Equal(QuotaActivationOutcome.Activated, result.Replacement);
        Assert.Equal(0, result.FirstCalls);
        Assert.Equal(0, result.SecondCalls);
        Assert.NotNull(result.State);
        Assert.Equal(QuotaRefreshStatus.NotChecked, result.State.Status);
        Assert.True(result.State.CanRequestManualRefresh);
        Assert.Null(result.State.LastAttemptAt);
        Assert.False(result.State.IsSuspended);
    }

    [Fact]
    public async Task DisabledRuntimeWithoutLocalStateNeverReportsBusy()
    {
        var account = TestAccount.Create("antigravity", "Manual");
        var firstProvider = RuntimeManualSupport.CreateProvider(account.Configuration);
        firstProvider.Blocks();
        var secondProvider = RuntimeManualSupport.CreateProvider(account.Configuration);
        using var fixture = new RuntimeManualFixture(
            account,
            [firstProvider, secondProvider],
            new QuotaRefreshPolicy(
                minimumManualRefreshAge: TimeSpan.Zero,
                cleanupGrace: TimeSpan.FromMilliseconds(50),
                activationCompletionGrace: TimeSpan.FromSeconds(1)));
        await fixture.ActivateAsync();
        Assert.True(fixture.RequestRowRefresh(out _));
        await firstProvider.WaitForCallsAsync(1);
        await RuntimeManualWaits.WaitForStatusAsync(fixture.Runtime, QuotaRefreshStatus.Refreshing);

        var replacement = fixture.Runtime.ActivateAsync(
            account.Configuration,
            account.Key,
            CancellationToken.None);
        await RuntimeManualWaits.WaitForTimerAsync(fixture.Time, TimeSpan.FromSeconds(2));
        var state = fixture.Runtime.GetCurrentState();
        Assert.NotNull(state);
        Assert.False(state.IsEnabled);
        Assert.True(state.IsSuspended);
        Assert.False(state.CanRequestManualRefresh);
        Assert.NotEqual(QuotaRefreshStatus.Refreshing, state.Status);

        firstProvider.ReleaseSuccess();
        Assert.Equal(
            QuotaActivationOutcome.Activated,
            await RuntimeManualFixture.WaitForReplacementActivationAsync(replacement));
    }

    [Fact]
    public async Task RetiredCompletionCannotPublishAfterNewActivation()
    {
        var result = await RuntimeManualScenarios.RunRetiredCompletionAsync();

        Assert.True(result.RemovalTimedOut);
        Assert.Equal(result.PublicationCountAfterOldCompletion, result.PublicationCountAfterNewActivation);
        Assert.Equal(0, result.SecondCalls);
    }

    [Fact]
    public async Task LocalInvalidationDoesNotDeadlockWithPublicationOrFreshnessRead()
    {
        var result = await LocalInvalidationScenario.RunAsync();

        Assert.True(result.InvalidationCompleted);
        Assert.False(result.RequestAdmitted);
        Assert.NotNull(result.State);
        Assert.False(result.State.IsEnabled);
        Assert.NotEqual(QuotaRefreshStatus.Refreshing, result.State.Status);
        Assert.NotNull(result.Retained);
        Assert.Same(result.Retained, result.State.Observation);
    }
}

internal sealed record LocalInvalidationResult(
    bool InvalidationCompleted,
    bool RequestAdmitted,
    QuotaObservation? Retained,
    QuotaAccountState? State);

internal static class LocalInvalidationScenario
{
    internal static async Task<LocalInvalidationResult> RunAsync()
    {
        using var fixture = LocalInvalidationFixture.Create();
        await BoundedWait.ForAsync(fixture.ActivateAsync(), "the account activation");
        Assert.True(fixture.Runtime.TryRequestRowRefresh(out _));
        var retained = (await RuntimeManualWaits.WaitForObservationAsync(fixture.Runtime)).Observation;
        fixture.Time.BlockNextGetUtcNow();
        var requestTask = Task.Run(() => fixture.Runtime.TryRequestRowRefresh(out _));
        Task? invalidation = null;
        Task<QuotaAccountState?>? freshness = null;
        var invalidationCompleted = false;
        try
        {
            await fixture.Time.WaitForBlockedGetUtcNowAsync();
            invalidation = Task.Run(fixture.Runtime.PublishDisabled);
            freshness = Task.Run(() => fixture.Runtime.GetCurrentState());
            var completed = await Task.WhenAny(invalidation, Task.Delay(TimeSpan.FromSeconds(2)));
            invalidationCompleted = ReferenceEquals(completed, invalidation);
        }
        finally
        {
            fixture.Time.ReleaseBlockedGetUtcNow();
        }

        if (invalidation is null || freshness is null)
        {
            throw new InvalidOperationException("The local invalidation tasks were not started.");
        }

        await BoundedWait.ForAsync(invalidation, "the local invalidation to complete under the held gate");
        var requestAdmitted = await BoundedWait.ForAsync(requestTask, "the old lifecycle request rejection");
        var state = await BoundedWait.ForAsync(freshness, "the freshness read");
        return new LocalInvalidationResult(invalidationCompleted, requestAdmitted, retained, state);
    }
}

internal sealed class LocalInvalidationFixture : IDisposable
{
    private readonly AccountRuntime _runtime;

    private LocalInvalidationFixture(
        TestAccount account,
        GatedTimeProvider time,
        AccountRuntime runtime)
    {
        Account = account;
        Time = time;
        _runtime = runtime;
    }

    internal TestAccount Account { get; }

    internal GatedTimeProvider Time { get; }

    internal AccountRuntime Runtime => _runtime;

    internal static LocalInvalidationFixture Create()
    {
        var account = TestAccount.Create("antigravity", "Manual");
        var time = new GatedTimeProvider(
            new ManualTimeProvider(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero)));
        var runtime = CreateRuntime(account, time);
        return new LocalInvalidationFixture(account, time, runtime);
    }

    internal Task ActivateAsync() =>
        _runtime.ActivateAsync(Account.Configuration, Account.Key, CancellationToken.None);

    public void Dispose() => _runtime.Dispose();

    private static AccountRuntime CreateRuntime(TestAccount account, GatedTimeProvider time)
    {
        var provider = RuntimeManualSupport.CreateProvider(account.Configuration);
        return AccountRuntimeFactory.Create(
            time,
            new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            new ManualComposition(
                account.Configuration.ProviderId,
                () => provider),
            static (_, _) => { });
    }
}

internal sealed record ReplacementAdmissionResult(
    bool RequestAdmitted,
    QuotaActivationOutcome Replacement,
    int FirstCalls,
    int SecondCalls,
    QuotaAccountState? State);

internal sealed record RetiredCompletionResult(
    bool RemovalTimedOut,
    int PublicationCountAfterNewActivation,
    int PublicationCountAfterOldCompletion,
    int SecondCalls);

internal static class RuntimeManualScenarios
{
    internal static async Task<ReplacementAdmissionResult> RunFirstAdmissionReplacementAsync()
    {
        using var fixture = CreateTwoProviderFixture();
        await fixture.ActivateAsync();
        fixture.Time.BlockNextGetUtcNow();
        var requestTask = Task.Run(() => fixture.Runtime.TryRequestRowRefresh(out _));
        Task<QuotaActivationOutcome>? replacement = null;
        try
        {
            await fixture.Time.WaitForBlockedGetUtcNowAsync();
            replacement = Task.Run(() => fixture.ActivateReplacementAsync());
            await RuntimeManualWaits.WaitForDisabledAsync(fixture.Runtime);
        }
        finally
        {
            fixture.Time.ReleaseBlockedGetUtcNow();
        }

        var requestAdmitted = await BoundedWait.ForAsync(requestTask, "the old lifecycle request rejection");
        if (replacement is null)
        {
            throw new InvalidOperationException("The replacement activation was not started.");
        }

        var outcome = await BoundedWait.ForAsync(replacement, "the replacement activation");
        return new ReplacementAdmissionResult(
            requestAdmitted,
            outcome,
            fixture.Providers[0].Calls,
            fixture.Providers[1].Calls,
            fixture.Runtime.GetCurrentState());
    }

    internal static async Task<RetiredCompletionResult> RunRetiredCompletionAsync()
    {
        using var fixture = CreateTwoProviderFixture("Replacement");
        fixture.Providers[0].Blocks();
        await fixture.ActivateAsync();
        var oldRuntime = fixture.Runtime;
        Assert.True(oldRuntime.TryRequestRowRefresh(out _));
        await BoundedWait.ForAsync(
            fixture.Providers[0].WaitForCallsAsync(1),
            "the old provider call");
        var accountId = new QuotaAccountId(fixture.Account.Configuration.AccountId);
        var removeTask = fixture.Set.RemoveAsync(accountId);
        var removalTimedOut = await CompleteRemovalTimeoutAsync(fixture.Time, removeTask);
        await BoundedWait.ForAsync(
            fixture.ActivateReplacementRuntimeAsync(),
            "the replacement runtime activation");
        var before = fixture.PublicationCount;
        fixture.Providers[0].ReleaseSuccess();
        await BoundedWait.ForAsync(oldRuntime.Completion, "the retired runtime completion");
        return new RetiredCompletionResult(
            removalTimedOut,
            before,
            fixture.PublicationCount,
            fixture.Providers[1].Calls);
    }

    private static async Task<bool> CompleteRemovalTimeoutAsync(
        GatedTimeProvider time,
        Task<bool> removeTask)
    {
        using var cancellation = new CancellationTokenSource(BoundedWait.StandardTimeout);
        while (!removeTask.IsCompleted)
        {
            if (time.HasPendingTimer(TimeSpan.FromSeconds(2)))
            {
                time.Advance(TimeSpan.FromSeconds(2));
            }

            try
            {
                await Task.Delay(10, cancellation.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                throw new TimeoutException("Timed out waiting for the removal stop timeout.");
            }
        }

        return await BoundedWait.ForAsync(removeTask, "the timed-out removal");
    }

    private static RuntimeManualFixture CreateTwoProviderFixture(string? secondAlias = null)
    {
        var account = TestAccount.Create("antigravity", "Manual");
        var firstProvider = RuntimeManualSupport.CreateProvider(account.Configuration);
        var secondProvider = RuntimeManualSupport.CreateProvider(account.Configuration, secondAlias);
        return new RuntimeManualFixture(account, [firstProvider, secondProvider]);
    }
}

internal sealed class RuntimeManualFixture : IDisposable
{
    private readonly List<(QuotaAccountState? State, bool Enabled)> _publications = [];
    private readonly object _publicationGate = new();
    private readonly GatedTimeProvider _time =
        new(new ManualTimeProvider(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero)));
    private readonly AccountRuntimeSet _set;

    internal RuntimeManualFixture(
        TestAccount? account = null,
        IReadOnlyList<QuotaRefreshFakeProvider>? providers = null,
        QuotaRefreshPolicy? policy = null)
    {
        Account = account ?? TestAccount.Create("antigravity", "Manual");
        var list = providers ?? [RuntimeManualSupport.CreateProvider(Account.Configuration)];
        if (list.Count == 0)
        {
            throw new ArgumentException("At least one test provider is required.", nameof(providers));
        }

        Providers = list;
        Provider = list[0];
        _set = CreateSet(list, policy);
        Runtime = _set.GetOrCreate(Account.Configuration);
    }

    internal TestAccount Account { get; }

    internal AccountRuntime Runtime { get; }

    internal AccountRuntimeSet Set => _set;

    internal QuotaRefreshFakeProvider Provider { get; }

    internal IReadOnlyList<QuotaRefreshFakeProvider> Providers { get; }

    internal GatedTimeProvider Time => _time;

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

    internal async Task ActivateAsync() =>
        Assert.Equal(
            QuotaActivationOutcome.Activated,
            await BoundedWait.ForAsync(
                Runtime.ActivateAsync(
                    Account.Configuration,
                    Account.Key,
                    CancellationToken.None),
                "the account activation"));

    internal Task<QuotaActivationOutcome> ActivateReplacementAsync() =>
        Runtime.ActivateAsync(Account.Configuration, Account.Key, CancellationToken.None);

    internal static Task<QuotaAccountState?> WaitForOldLifecycleRequestAsync(
        Task<QuotaAccountState?> task) =>
        BoundedWait.ForAsync(task, "the old lifecycle request rejection");

    internal Task<bool> StartPrepareForEnrollment() =>
        Task.Run(() => Runtime.PrepareForEnrollmentAsync(CancellationToken.None));

    internal static Task<bool> WaitForPrepareAsync(Task<bool> task) =>
        BoundedWait.ForAsync(task, "the enrollment preparation");

    internal static Task<QuotaActivationOutcome> WaitForReplacementActivationAsync(
        Task<QuotaActivationOutcome> task) =>
        BoundedWait.ForAsync(task, "the replacement activation");

    internal Task<QuotaActivationOutcome> ActivateReplacementRuntimeAsync()
    {
        var replacementConfiguration = Account.Configuration with { Alias = "Replacement" };
        var replacementRuntime = _set.GetOrCreate(replacementConfiguration);
        return replacementRuntime.ActivateAsync(
            replacementConfiguration,
            Account.Key,
            CancellationToken.None);
    }

    internal bool RequestRowRefresh(out QuotaAccountState? admission) =>
        Runtime.TryRequestRowRefresh(out admission);

    public void Dispose() => _set.Dispose();

    private AccountRuntimeSet CreateSet(
        IReadOnlyList<QuotaRefreshFakeProvider> list,
        QuotaRefreshPolicy? policy) =>
        new(
            _time,
            policy ?? new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            CreateComposition(list),
            Publish);

    private QuotaProviderCompositionResolver CreateComposition(
        IReadOnlyList<QuotaRefreshFakeProvider> list)
    {
        var providerIndex = 0;
        return new QuotaProviderCompositionResolver(
        [
            new ManualComposition(
                Account.Configuration.ProviderId,
                () => list[Math.Min(providerIndex++, list.Count - 1)]),
        ]);
    }

    private void Publish(QuotaAccountId _, QuotaAccountState? state, bool enabled)
    {
        lock (_publicationGate)
        {
            _publications.Add((state, enabled));
        }
    }
}

internal static class RuntimeManualSupport
{
    internal static QuotaRefreshFakeProvider CreateProvider(
        AccountConfiguration configuration,
        string? alias = null)
    {
        var configured = configuration.CreateQuotaAccount();
        var account = alias is null
            ? configured
            : new QuotaAccount(
                configured.AccountId,
                configured.ProviderId,
                alias,
                configured.AuthorizationKind);
        return new QuotaRefreshFakeProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
    }
}

internal static class RuntimeManualWaits
{
    internal static async Task<QuotaAccountState> WaitForObservationAsync(AccountRuntime runtime)
    {
        QuotaAccountState? found = null;
        await BoundedWait.UntilAsync(
            () => (found = runtime.GetCurrentState())?.Observation is not null,
            "the manual read to publish an observation");
        return found ?? throw new InvalidOperationException("The observation was not captured.");
    }

    internal static async Task<QuotaAccountState> WaitForStatusAsync(
        AccountRuntime runtime,
        QuotaRefreshStatus status)
    {
        QuotaAccountState? found = null;
        await BoundedWait.UntilAsync(
            () => (found = runtime.GetCurrentState())?.Status == status,
            $"the quota state to become {status}");
        return found ?? throw new InvalidOperationException("The quota state was not captured.");
    }

    internal static Task WaitForTimerAsync(GatedTimeProvider time, TimeSpan dueIn) =>
        BoundedWait.UntilAsync(
            () => time.HasPendingTimer(dueIn),
            $"the account timer due in {dueIn}");

    internal static Task WaitForDisabledAsync(AccountRuntime runtime) =>
        BoundedWait.UntilAsync(
            () => !runtime.IsEnabled,
            "the account to enter its disabled transition");

    internal static async Task AssertNoCallsAsync(QuotaRefreshFakeProvider provider)
    {
        await Task.Delay(100).ConfigureAwait(false);
        Assert.Equal(0, provider.Calls);
    }

    internal static async Task AssertNoAdditionalCallsAsync(QuotaRefreshFakeProvider provider)
    {
        var before = provider.Calls;
        await Task.Delay(100).ConfigureAwait(false);
        Assert.Equal(before, provider.Calls);
    }
}

internal sealed class ManualComposition : IQuotaProviderComposition, IProviderRefreshPolicy
{
    private readonly Func<IQuotaProvider> _providerFactory;

    internal ManualComposition(string providerId, Func<IQuotaProvider> providerFactory)
    {
        ProviderId = new ProviderId(providerId);
        _providerFactory = providerFactory;
    }

    public ProviderId ProviderId { get; }

    public QuotaRefreshCapability GetRefreshCapability(AccountConfiguration configuration)
    {
        _ = configuration;
        return QuotaRefreshCapability.ExplicitManual;
    }

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        _ = request;
        _ = cancellationToken;
        return Task.FromResult(QuotaEnrollmentResult.Failed(
            new QuotaReadFailure(QuotaFailureKind.Unsupported)));
    }

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        _ = configuration;
        _ = bindingVerifier;
        return _providerFactory();
    }
}

internal sealed class GatedTimeProvider : TimeProvider
{
    private readonly ManualTimeProvider _inner;
    private readonly object _gate = new();
    private TaskCompletionSource? _entered;
    private bool _blockNext;
    private bool _released = true;

    internal GatedTimeProvider(ManualTimeProvider inner)
    {
        _inner = inner;
    }

    internal bool HasPendingTimer(TimeSpan dueIn) => _inner.HasPendingTimer(dueIn);

    internal void Advance(TimeSpan duration) => _inner.Advance(duration);

    internal void BlockNextGetUtcNow()
    {
        lock (_gate)
        {
            _entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _released = false;
            _blockNext = true;
        }
    }

    internal Task WaitForBlockedGetUtcNowAsync()
    {
        TaskCompletionSource entered;
        lock (_gate)
        {
            entered = _entered ??
                throw new InvalidOperationException("No GetUtcNow block is armed.");
        }

        return BoundedWait.ForAsync(entered.Task, "the gated clock to be entered");
    }

    internal void ReleaseBlockedGetUtcNow()
    {
        lock (_gate)
        {
            _released = true;
            Monitor.PulseAll(_gate);
        }
    }

    public override long TimestampFrequency => _inner.TimestampFrequency;

    public override DateTimeOffset GetUtcNow()
    {
        TaskCompletionSource? entered = null;
        lock (_gate)
        {
            if (_blockNext)
            {
                _blockNext = false;
                entered = _entered;
            }
        }

        if (entered is not null)
        {
            _ = entered.TrySetResult();
            lock (_gate)
            {
                for (var attempt = 0; attempt < 100 && !_released; attempt++)
                {
                    _ = Monitor.Wait(_gate, TimeSpan.FromMilliseconds(100));
                }

                if (!_released)
                {
                    throw new TimeoutException("The gated clock was not released within 10 seconds.");
                }
            }
        }

        return _inner.GetUtcNow();
    }

    public override long GetTimestamp() => _inner.GetTimestamp();

    public override ITimer CreateTimer(
        TimerCallback callback,
        object? state,
        TimeSpan dueTime,
        TimeSpan period) =>
        _inner.CreateTimer(callback, state, dueTime, period);
}
