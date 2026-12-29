using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record RetiredReadGateResult(
    bool OldRuntimeDeferred,
    int EnrollmentReadsWhileRunning,
    bool NewEnrollmentSucceededWhileRunning,
    int EnrollmentReadsAfterCompletion);

internal static class AccountRuntimeRetiredReadScenario
{
    internal static async Task<RetiredReadGateResult> RunAsync()
    {
        using var context = new AccountSettingsTestContext(CreatePolicy(), TimeProvider.System);
        var provider = CreateBlockingProvider();
        await BindAndStartBlockedReadAsync(context, provider);

        var runtime = await RemoveAccountAsync(context);
        var deferred = !await runtime.PrepareForEnrollmentAsync(CancellationToken.None);
        var enrollmentWhileRunning = await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        var readsWhileRunning = context.Composition.EnrollCalls;

        provider.ReleaseSuccess();
        return new RetiredReadGateResult(
            deferred,
            readsWhileRunning,
            enrollmentWhileRunning.IsSuccess,
            context.Composition.EnrollCalls);
    }

    private static async Task<AccountRuntime> RemoveAccountAsync(AccountSettingsTestContext context)
    {
        var runtime = context.Runtime;
        var configuration = await context.Binding.LoadAsync();
        Assert.NotNull(configuration);
        _ = await context.Runtimes.RemoveAsync(new QuotaAccountId(configuration.AccountId));
        _ = await context.Binding.Store.RemoveAsync(configuration.AccountId, CancellationToken.None);
        return runtime;
    }

    private static QuotaRefreshPolicy CreatePolicy() =>
        new(
            interval: TimeSpan.FromMinutes(10),
            staleAfter: TimeSpan.FromMinutes(30),
            minimumManualRefreshAge: TimeSpan.FromMinutes(2),
            readTimeout: TimeSpan.FromMilliseconds(100),
            cleanupGrace: TimeSpan.FromMilliseconds(100),
            activationCompletionGrace: TimeSpan.FromMilliseconds(100));

    private static QuotaRefreshFakeProvider CreateBlockingProvider()
    {
        var account = ProviderAgnosticActivationData.CreateAccount();
        var provider = new QuotaRefreshFakeProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
        provider.Blocks();
        return provider;
    }

    private static async Task BindAndStartBlockedReadAsync(
        AccountSettingsTestContext context,
        QuotaRefreshFakeProvider provider)
    {
        context.Composition.ProviderFactory = (_, _) => provider;
        var result = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        Assert.True(result.IsSuccess);
        await provider.WaitForCallsAsync(1);
    }

}
