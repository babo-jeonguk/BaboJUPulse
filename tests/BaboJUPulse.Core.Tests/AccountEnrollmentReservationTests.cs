using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountEnrollmentReservationTests
{
    [Fact]
    public async Task SecondEnrollmentForTheSameProviderIsRejectedBeforeAProviderRead()
    {
        var result = await SameProviderEnrollmentScenario.RunAsync();

        Assert.True(result.FirstSucceeded);
        Assert.False(result.SecondSucceeded);
        Assert.Equal(result.ReadsAfterFirst, result.ReadsAfterSecond);
        Assert.Equal(1, result.AccountCount);
    }

    [Fact]
    public async Task ConcurrentEnrollmentsCreateExactlyOneAccount()
    {
        var result = await ConcurrentEnrollmentScenario.RunAsync();

        Assert.Equal(1, result.SuccessCount);
        Assert.Equal(1, result.AccountCount);
    }

    [Fact]
    public async Task DifferentProvidersCanBeEnrolledAndOperatedIndependently()
    {
        var result = await DifferentProviderEnrollmentScenario.RunAsync();

        Assert.True(result.BothSucceeded);
        Assert.Equal(2, result.AccountCount);
        Assert.Equal(2, result.RuntimeCount);
    }

    [Fact]
    public void PendingReservationsShareTheThirtyTwoAccountLimitAcrossProviders()
    {
        var reservations = TestProviders.Reservations();

        Assert.True(reservations.TryReserve("codex", existingAccountCount: 31));
        Assert.False(reservations.TryReserve("opencode-go", existingAccountCount: 31));
        reservations.Release("codex");
        Assert.True(reservations.TryReserve("opencode-go", existingAccountCount: 31));
        Assert.False(reservations.TryReserve("codex", existingAccountCount: 32));
    }

    [Fact]
    public void SingleAccountProvidersRejectAConcurrentReservationUntilRelease()
    {
        var reservations = TestProviders.Reservations();

        Assert.True(reservations.TryReserve("antigravity", existingAccountCount: 0));
        Assert.False(reservations.TryReserve("antigravity", existingAccountCount: 0));
        reservations.Release("antigravity");
        Assert.True(reservations.TryReserve("antigravity", existingAccountCount: 0));
    }

    [Fact]
    public async Task MultipleCodexEnrollmentsCreateDistinctLocalAccounts()
    {
        using var environment = MultiAccountEnrollmentEnvironment.Create("codex");
        var first = await environment.EnrollAsync("Work");
        var second = await environment.EnrollAsync("Personal");

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.NotNull(first.AccountId);
        Assert.NotNull(second.AccountId);
        Assert.NotEqual(first.AccountId, second.AccountId);
        Assert.Equal(2, await environment.AccountCountAsync());
    }

    [Fact]
    public async Task ConcurrentCodexEnrollmentsDoNotCollapseIntoOneRecord()
    {
        using var environment = MultiAccountEnrollmentEnvironment.Create("codex");
        var results = await Task.WhenAll(
            environment.EnrollAsync("Work"),
            environment.EnrollAsync("Personal"));

        Assert.All(results, result => Assert.True(result.IsSuccess));
        Assert.Equal(2, await environment.AccountCountAsync());
    }

    [Fact]
    public async Task ContextConflictDiscoveredInsideTheWriteLeaseRejectsTheDurableWrite()
    {
        using var environment = MultiAccountEnrollmentEnvironment.Create("codex");
        environment.Composition.FailOnValidationCall = 2;

        var result = await environment.EnrollAsync("Work");

        Assert.False(result.IsSuccess);
        Assert.Equal(QuotaFailureKind.DuplicateContext, result.Failure?.Kind);
        Assert.Equal(0, await environment.AccountCountAsync());
        Assert.Equal(1, environment.Composition.EnrollCalls);
    }

    [Fact]
    public async Task PassiveProviderStillRejectsASecondEnrollment()
    {
        using var environment = MultiAccountEnrollmentEnvironment.Create("antigravity");
        var first = await environment.EnrollAsync("Work");
        var readsAfterFirst = environment.Composition.EnrollCalls;
        var second = await environment.EnrollAsync("Personal");

        Assert.True(first.IsSuccess);
        Assert.False(second.IsSuccess);
        Assert.Equal(readsAfterFirst, environment.Composition.EnrollCalls);
        Assert.Equal(1, await environment.AccountCountAsync());
    }
}

internal sealed class MultiAccountEnrollmentEnvironment : IDisposable
{
    private readonly AccountStoreTestSupport.TempStore _store;
    private readonly AccountRuntimeSet _runtimes;
    private readonly AccountEnrollmentWorkflow _enrollment;

    private MultiAccountEnrollmentEnvironment(
        AccountStoreTestSupport.TempStore store,
        AccountRuntimeSet runtimes,
        SuccessfulComposition composition,
        AccountEnrollmentWorkflow enrollment)
    {
        _store = store;
        _runtimes = runtimes;
        Composition = composition;
        _enrollment = enrollment;
    }

    internal SuccessfulComposition Composition { get; }

    internal async Task<int> AccountCountAsync() =>
        (await _store.Store.LoadAsync(CancellationToken.None)).Accounts.Count;

    internal static MultiAccountEnrollmentEnvironment Create(string providerId)
    {
        var store = new AccountStoreTestSupport.TempStore();
        var composition = new SuccessfulComposition(providerId);
        var runtimes = CreateRuntimes(composition);
        var workflow = new AccountBindingWorkflow(store.Store, CreateBinding(), runtimes);
        var enrollment = CreateEnrollment(runtimes, workflow, composition);
        return new MultiAccountEnrollmentEnvironment(store, runtimes, composition, enrollment);
    }

    private static AccountRuntimeSet CreateRuntimes(SuccessfulComposition composition) =>
        new(
            TimeProvider.System,
            QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver([composition]),
            static (_, _, _) => { });

    private static AccountBindingService CreateBinding() =>
        new(new InMemoryAccountKeyStore(), TimeProvider.System);

    private static AccountEnrollmentWorkflow CreateEnrollment(
        AccountRuntimeSet runtimes,
        AccountBindingWorkflow workflow,
        SuccessfulComposition composition) =>
        new(
            runtimes,
            workflow,
            composition,
            runtimes.OperationLimiter,
            TestProviders.Reservations());

    internal Task<AccountOperationResult> EnrollAsync(string alias) =>
        _enrollment.EnrollAsync(
            new AccountEnrollmentRequest(
                alias,
                consentGranted: true,
                new Dictionary<string, string>(StringComparer.Ordinal)),
            CancellationToken.None);

    public void Dispose()
    {
        _runtimes.Dispose();
        _store.Dispose();
    }
}

internal sealed record SameProviderResult(
    bool FirstSucceeded,
    bool SecondSucceeded,
    int ReadsAfterFirst,
    int ReadsAfterSecond,
    int AccountCount);

internal static class SameProviderEnrollmentScenario
{
    internal static async Task<SameProviderResult> RunAsync()
    {
        using var context = new AccountSettingsTestContext();
        EnrollmentScenarioSupport.UseFixedProvider(context);
        var first = await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        var readsAfterFirst = context.Composition.EnrollCalls;
        var second = await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        var load = await context.Binding.Store.LoadAsync(CancellationToken.None);
        return new SameProviderResult(
            first.IsSuccess,
            second.IsSuccess,
            readsAfterFirst,
            context.Composition.EnrollCalls,
            load.Accounts.Count);
    }
}

internal sealed record ConcurrentEnrollmentResult(int SuccessCount, int AccountCount);

internal static class ConcurrentEnrollmentScenario
{
    internal static async Task<ConcurrentEnrollmentResult> RunAsync()
    {
        using var context = new AccountSettingsTestContext();
        EnrollmentScenarioSupport.UseFixedProvider(context);
        var results = await Task.WhenAll(
            context.Enrollment.EnrollAsync(AccountBindingTestContext.Input, CancellationToken.None),
            context.Enrollment.EnrollAsync(AccountBindingTestContext.Input, CancellationToken.None));
        var load = await context.Binding.Store.LoadAsync(CancellationToken.None);
        return new ConcurrentEnrollmentResult(
            results.Count(result => result.IsSuccess),
            load.Accounts.Count);
    }
}

internal static class EnrollmentScenarioSupport
{
    internal static void UseFixedProvider(AccountSettingsTestContext context) =>
        context.Composition.ProviderFactory = (configuration, _) =>
            new FixedTestQuotaProvider(
                configuration.CreateQuotaAccount().ProviderId,
                ProviderAgnosticActivationData.CreateObservation(configuration.CreateQuotaAccount()));
}

internal sealed record DifferentProviderResult(bool BothSucceeded, int AccountCount, int RuntimeCount);

internal static class DifferentProviderEnrollmentScenario
{
    internal static async Task<DifferentProviderResult> RunAsync()
    {
        using var environment = DifferentProviderEnvironment.Create();
        return await environment.ExerciseAsync();
    }
}

internal sealed class DifferentProviderEnvironment : IDisposable
{
    private readonly AccountStoreTestSupport.TempStore _store;
    private readonly AccountRuntimeSet _runtimes;
    private readonly AccountEnrollmentWorkflow _first;
    private readonly AccountEnrollmentWorkflow _second;

    private DifferentProviderEnvironment(
        AccountStoreTestSupport.TempStore store,
        AccountRuntimeSet runtimes,
        AccountEnrollmentWorkflow first,
        AccountEnrollmentWorkflow second)
    {
        _store = store;
        _runtimes = runtimes;
        _first = first;
        _second = second;
    }

    internal static DifferentProviderEnvironment Create()
    {
        var store = new AccountStoreTestSupport.TempStore();
        var binding = new AccountBindingService(new InMemoryAccountKeyStore(), TimeProvider.System);
        var firstComposition = new SuccessfulComposition("provider-a");
        var secondComposition = new SuccessfulComposition("provider-b");
        var runtimes = CreateRuntimes(firstComposition, secondComposition);
        var workflow = new AccountBindingWorkflow(store.Store, binding, runtimes);
        var reservations = TestProviders.Reservations();
        return new DifferentProviderEnvironment(
            store,
            runtimes,
            CreateEnrollment(runtimes, workflow, firstComposition, reservations),
            CreateEnrollment(runtimes, workflow, secondComposition, reservations));
    }

    private static AccountRuntimeSet CreateRuntimes(
        SuccessfulComposition first,
        SuccessfulComposition second) =>
        new(
            TimeProvider.System,
            QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver([first, second]),
            static (_, _, _) => { });

    private static AccountEnrollmentWorkflow CreateEnrollment(
        AccountRuntimeSet runtimes,
        AccountBindingWorkflow workflow,
        SuccessfulComposition composition,
        AccountEnrollmentReservations reservations) =>
        new(
            runtimes,
            workflow,
            composition,
            runtimes.OperationLimiter,
            reservations);

    internal async Task<DifferentProviderResult> ExerciseAsync()
    {
        var first = await _first.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        var second = await _second.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        var load = await _store.Store.LoadAsync(CancellationToken.None);
        return new DifferentProviderResult(
            first.IsSuccess && second.IsSuccess,
            load.Accounts.Count,
            _runtimes.Runtimes.Count);
    }

    public void Dispose()
    {
        _runtimes.Dispose();
        _store.Dispose();
    }
}

internal sealed class SuccessfulComposition :
    IQuotaProviderComposition,
    IProviderEnrollmentContextValidator
{
    private int _enrollCalls;
    private int _validationCalls;

    internal SuccessfulComposition(string providerId) => ProviderId = new ProviderId(providerId);

    internal int EnrollCalls => Volatile.Read(ref _enrollCalls);

    internal int? FailOnValidationCall { get; set; }

    public ProviderId ProviderId { get; }

    public QuotaReadFailure? ValidateEnrollmentContext(
        AccountEnrollmentRequest request,
        IReadOnlyList<AccountConfiguration> existingAccounts,
        QuotaAccountId? rebindAccountId)
    {
        _ = request;
        _ = existingAccounts;
        _ = rebindAccountId;
        var call = Interlocked.Increment(ref _validationCalls);
        return FailOnValidationCall == call
            ? new QuotaReadFailure(QuotaFailureKind.DuplicateContext)
            : null;
    }

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        _ = Interlocked.Increment(ref _enrollCalls);
        var enrollment = new QuotaEnrollment(
            ProviderId,
            QuotaAuthorizationKind.DelegatedProviderLogin,
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts(ProviderId.Value, request.Alias),
            "Fake plan");
        return Task.FromResult(QuotaEnrollmentResult.Success(enrollment));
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
