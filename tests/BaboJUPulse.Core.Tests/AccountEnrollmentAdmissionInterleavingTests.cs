using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountEnrollmentAdmissionInterleavingTests
{
    [Fact]
    public async Task PendingReservationUsesTheSameAdmissionBoundAsConfiguredRecords()
    {
        using var environment = await EnrollmentAdmissionEnvironment.CreateAsync(existingCount: 31);
        var blocking = environment.CreateWorkflow(new BlockingEnrollmentComposition(blockProvider: true));
        var rejected = environment.CreateWorkflow(new BlockingEnrollmentComposition(blockProvider: false));

        var admitted = blocking.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        await blocking.Composition.ProviderEntered.WaitAsync(TimeSpan.FromSeconds(10));

        var rejectedResult = await rejected.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(QuotaFailureKind.EnrollmentLimitReached, rejectedResult.Failure?.Kind);
        Assert.Equal(0, rejected.Composition.EnrollCalls);

        blocking.Composition.ReleaseProvider();
        Assert.True((await admitted.WaitAsync(TimeSpan.FromSeconds(10))).IsSuccess);
        Assert.Equal(32, await environment.AccountCountAsync());
    }

    [Fact]
    public async Task AdmissionSnapshotCannotObserveACommitWithoutItsPendingSlot()
    {
        var result = await AdmissionSnapshotInterleavingScenario.RunAsync();

        Assert.Equal(QuotaFailureKind.EnrollmentLimitReached, result.SecondResult.Failure?.Kind);
        Assert.False(result.SecondWorkEntered);
        Assert.True(result.FirstSucceeded);
        Assert.True(result.FirstCommitBlockedDuringSecondSnapshot);
        Assert.True(result.FirstCommitted);
    }

    [Fact]
    public async Task CanceledAdmissionWaitDoesNotBlockLaterAdmissions()
    {
        var result = await AdmissionCancellationScenario.RunAsync();

        Assert.True(result.Canceled);
        Assert.False(result.CanceledWorkEntered);
        Assert.True(result.FirstSucceeded);
        Assert.True(result.ThirdSucceeded);
    }

    [Fact]
    public async Task CommittedReservationTransitionsBeforeActivationSoItIsNotDoubleCounted()
    {
        using var environment = await EnrollmentAdmissionEnvironment.CreateAsync(existingCount: 30);
        var first = environment.CreateWorkflow(
            new BlockingEnrollmentComposition(blockProvider: false),
            new BlockingAccountActivation());
        var second = environment.CreateWorkflow(
            new BlockingEnrollmentComposition(blockProvider: false));

        var firstEnrollment = first.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        var blockingActivation = first.BlockingActivation ??
            throw new InvalidOperationException("The blocking activation was not configured.");
        await blockingActivation.Entered.WaitAsync(TimeSpan.FromSeconds(10));

        var secondResult = await second.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(secondResult.IsSuccess);
        Assert.Equal(32, await environment.AccountCountAsync());

        blockingActivation.Release();
        Assert.True((await firstEnrollment.WaitAsync(TimeSpan.FromSeconds(10))).IsSuccess);
        Assert.Equal(32, await environment.AccountCountAsync());
    }
}

internal sealed record AdmissionCancellationResult(
    bool Canceled,
    bool CanceledWorkEntered,
    bool FirstSucceeded,
    bool ThirdSucceeded);

internal static class AdmissionCancellationScenario
{
    internal static async Task<AdmissionCancellationResult> RunAsync()
    {
        var reservations = TestProviders.Reservations();
        var firstLoadRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canceledWorkEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var first = reservations.RunAdmittedAsync(
            "codex",
            async _ =>
            {
                firstLoadRead.TrySetResult();
                await releaseFirstLoad.Task;
                return LocalAccountLoadResult.Missing;
            },
            (_, _, _) => Task.FromResult(AccountOperationResult.Success),
            CancellationToken.None);
        await firstLoadRead.Task.WaitAsync(TimeSpan.FromSeconds(10));

        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var canceledAdmission = reservations.RunAdmittedAsync(
            "codex",
            _ => Task.FromResult(LocalAccountLoadResult.Missing),
            (_, _, _) =>
            {
                canceledWorkEntered.TrySetResult();
                return Task.FromResult(AccountOperationResult.Success);
            },
            canceled.Token);
        var wasCanceled = false;
        try
        {
            _ = await canceledAdmission.WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (OperationCanceledException)
        {
            wasCanceled = true;
        }

        releaseFirstLoad.TrySetResult();
        var firstResult = await first.WaitAsync(TimeSpan.FromSeconds(10));
        var thirdResult = await reservations.RunAdmittedAsync(
            "codex",
            _ => Task.FromResult(LocalAccountLoadResult.Missing),
            (_, _, _) => Task.FromResult(AccountOperationResult.Success),
            CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10));

        return new AdmissionCancellationResult(
            wasCanceled,
            canceledWorkEntered.Task.IsCompleted,
            firstResult.IsSuccess,
            thirdResult.IsSuccess);
    }
}

internal sealed record AdmissionSnapshotInterleavingResult(
    AccountOperationResult SecondResult,
    bool SecondWorkEntered,
    bool FirstSucceeded,
    bool FirstCommitBlockedDuringSecondSnapshot,
    bool FirstCommitted);

internal sealed record AdmissionSnapshotInterleavingState(
    AccountEnrollmentReservations Reservations,
    LocalAccountLoadResult StaleLoad,
    TaskCompletionSource FirstWorkEntered,
    TaskCompletionSource ReleaseFirstCommit,
    TaskCompletionSource FirstCommitStarted,
    TaskCompletionSource FirstCommitted,
    TaskCompletionSource SecondLoadRead,
    TaskCompletionSource ReleaseSecondLoad,
    TaskCompletionSource SecondWorkEntered);

internal static class AdmissionSnapshotInterleavingScenario
{
    internal static async Task<AdmissionSnapshotInterleavingResult> RunAsync()
    {
        var state = CreateState();
        var first = state.Reservations.RunAdmittedAsync(
            "codex",
            _ => Task.FromResult(state.StaleLoad),
            async (_, onCommitted, _) =>
            {
                state.FirstWorkEntered.TrySetResult();
                await state.ReleaseFirstCommit.Task;
                state.FirstCommitStarted.TrySetResult();
                await onCommitted.NotifyAsync();
                state.FirstCommitted.TrySetResult();
                return AccountOperationResult.Success;
            },
            CancellationToken.None);
        await state.FirstWorkEntered.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var second = state.Reservations.RunAdmittedAsync(
            "codex",
            async _ =>
            {
                state.SecondLoadRead.TrySetResult();
                await state.ReleaseSecondLoad.Task;
                return state.StaleLoad;
            },
            (_, _, _) =>
            {
                state.SecondWorkEntered.TrySetResult();
                return Task.FromResult(AccountOperationResult.Success);
            },
            CancellationToken.None);
        await state.SecondLoadRead.Task.WaitAsync(TimeSpan.FromSeconds(10));

        state.ReleaseFirstCommit.TrySetResult();
        await state.FirstCommitStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var commitWasBlocked = !state.FirstCommitted.Task.IsCompleted;

        state.ReleaseSecondLoad.TrySetResult();
        var secondResult = await second.WaitAsync(TimeSpan.FromSeconds(10));
        var firstResult = await first.WaitAsync(TimeSpan.FromSeconds(10));

        return new AdmissionSnapshotInterleavingResult(
            secondResult,
            state.SecondWorkEntered.Task.IsCompleted,
            firstResult.IsSuccess,
            commitWasBlocked,
            state.FirstCommitted.Task.IsCompleted);
    }

    private static AdmissionSnapshotInterleavingState CreateState()
    {
        using var temp = new AccountStoreTestSupport.TempStore();
        var accounts = Enumerable
            .Range(0, 31)
            .Select(index => temp.CreateConfiguration(
                index % 2 == 0 ? "codex" : "opencode-go",
                $"Existing {index}"))
            .ToArray();
        var staleLoad = new LocalAccountLoadResult(accounts, [], false, false);
        return new AdmissionSnapshotInterleavingState(
            TestProviders.Reservations(),
            staleLoad,
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously),
            new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
    }
}

internal sealed class EnrollmentAdmissionEnvironment : IDisposable
{
    private readonly AccountStoreTestSupport.TempStore _store;
    private readonly AccountEnrollmentReservations _reservations = TestProviders.Reservations();
    private readonly List<WorkflowComponents> _components = [];

    private EnrollmentAdmissionEnvironment(AccountStoreTestSupport.TempStore store)
    {
        _store = store;
    }

    internal static async Task<EnrollmentAdmissionEnvironment> CreateAsync(int existingCount)
    {
        var store = new AccountStoreTestSupport.TempStore();
        for (var index = 0; index < existingCount; index++)
        {
            var configuration = store.CreateConfiguration(
                index % 2 == 0 ? "codex" : "opencode-go",
                $"Existing {index}");
            Assert.True((await store.Store.AddAsync(configuration, CancellationToken.None)).IsSuccess);
        }

        return new EnrollmentAdmissionEnvironment(store);
    }

    internal WorkflowComponents CreateWorkflow(
        BlockingEnrollmentComposition composition,
        BlockingAccountActivation? activation = null)
    {
        var runtimes = CreateRuntimes(composition);
        var bindingWorkflow = CreateBindingWorkflow(runtimes, activation);
        var enrollment = CreateEnrollment(runtimes, bindingWorkflow, composition);
        var components = new WorkflowComponents(
            runtimes,
            composition,
            activation,
            enrollment);
        _components.Add(components);
        return components;
    }

    private static AccountRuntimeSet CreateRuntimes(BlockingEnrollmentComposition composition) =>
        new(
            TimeProvider.System,
            QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver([composition]),
            static (_, _, _) => { });

    private AccountBindingWorkflow CreateBindingWorkflow(
        AccountRuntimeSet runtimes,
        BlockingAccountActivation? activation)
    {
        IAccountActivation resolvedActivation = activation is null
            ? new ImmediateAccountActivation()
            : activation;
        _ = runtimes;
        return new AccountBindingWorkflow(
            _store.Store,
            new AccountBindingService(new InMemoryAccountKeyStore(), TimeProvider.System),
            resolvedActivation);
    }

    private AccountEnrollmentWorkflow CreateEnrollment(
        AccountRuntimeSet runtimes,
        AccountBindingWorkflow bindingWorkflow,
        BlockingEnrollmentComposition composition) =>
        new(
            runtimes,
            bindingWorkflow,
            composition,
            runtimes.OperationLimiter,
            _reservations);

    internal async Task<int> AccountCountAsync() =>
        (await _store.Store.LoadAsync(CancellationToken.None)).Accounts.Count;

    public void Dispose()
    {
        foreach (var components in _components)
        {
            components.Dispose();
        }

        _store.Dispose();
    }
}

internal sealed class WorkflowComponents : IDisposable
{
    private readonly AccountRuntimeSet _runtimes;

    internal WorkflowComponents(
        AccountRuntimeSet runtimes,
        BlockingEnrollmentComposition composition,
        BlockingAccountActivation? activation,
        AccountEnrollmentWorkflow enrollment)
    {
        _runtimes = runtimes;
        Composition = composition;
        BlockingActivation = activation;
        Enrollment = enrollment;
    }

    internal BlockingEnrollmentComposition Composition { get; }

    internal BlockingAccountActivation? BlockingActivation { get; }

    internal AccountEnrollmentWorkflow Enrollment { get; }

    public void Dispose() => _runtimes.Dispose();
}

internal sealed class BlockingEnrollmentComposition : IQuotaProviderComposition
{
    private readonly bool _blockProvider;
    private readonly TaskCompletionSource _providerEntered =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _releaseProvider =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _enrollCalls;

    internal BlockingEnrollmentComposition(bool blockProvider)
    {
        _blockProvider = blockProvider;
    }

    public ProviderId ProviderId { get; } = new("codex");

    internal int EnrollCalls => Volatile.Read(ref _enrollCalls);

    internal Task ProviderEntered => _providerEntered.Task;

    internal void ReleaseProvider() => _releaseProvider.TrySetResult();

    public async Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _enrollCalls);
        if (_blockProvider)
        {
            _providerEntered.TrySetResult();
            await _releaseProvider.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        var enrollment = new QuotaEnrollment(
            ProviderId,
            QuotaAuthorizationKind.DelegatedProviderLogin,
            new QuotaSource("Admission provider", "1.0", QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts(ProviderId.Value, request.Alias),
            "Admission plan");
        return QuotaEnrollmentResult.Success(enrollment);
    }

    public IQuotaProvider CreateProvider(
        AccountConfiguration configuration,
        IQuotaBindingVerifier bindingVerifier)
    {
        _ = bindingVerifier;
        var account = configuration.CreateQuotaAccount();
        return new FixedTestQuotaProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
    }
}

internal sealed class BlockingAccountActivation : IAccountActivation
{
    private readonly TaskCompletionSource _entered =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _release =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task Entered => _entered.Task;

    internal void Release() => _release.TrySetResult();

    public async Task<QuotaActivationOutcome> ActivateAsync(
        AccountConfiguration configuration,
        byte[] key,
        CancellationToken cancellationToken)
    {
        _ = configuration;
        _ = key;
        _entered.TrySetResult();
        await _release.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        return QuotaActivationOutcome.Activated;
    }
}

internal sealed class ImmediateAccountActivation : IAccountActivation
{
    public Task<QuotaActivationOutcome> ActivateAsync(
        AccountConfiguration configuration,
        byte[] key,
        CancellationToken cancellationToken)
    {
        _ = configuration;
        _ = key;
        _ = cancellationToken;
        return Task.FromResult(QuotaActivationOutcome.Activated);
    }
}
