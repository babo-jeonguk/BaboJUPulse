using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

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
        var reservations = new AccountEnrollmentReservations();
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

internal sealed class SuccessfulComposition : IQuotaProviderComposition
{
    internal SuccessfulComposition(string providerId) => ProviderId = new ProviderId(providerId);

    public ProviderId ProviderId { get; }

    public Task<QuotaEnrollmentResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        _ = cancellationToken;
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
