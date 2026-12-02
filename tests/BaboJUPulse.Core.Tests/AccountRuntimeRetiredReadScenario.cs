using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record RetiredReadGateResult(
    bool DeferredWhileRunning,
    bool ReadyAfterCompletion,
    int EnrollmentReadsWhileRunning,
    bool RetriedEnrollmentSucceeded,
    int EnrollmentReadsAfterCompletion);

internal static class AccountRuntimeRetiredReadScenario
{
    internal static async Task<RetiredReadGateResult> RunAsync()
    {
        using var context = new AccountSettingsTestContext(CreatePolicy(), TimeProvider.System);
        var provider = CreateBlockingProvider();
        await BindAndStartBlockedReadAsync(context, provider);

        await context.Runtime.RemoveAsync();
        await context.Binding.Store.SaveAsync(null, CancellationToken.None);
        var deferred = !await context.Runtime.PrepareForEnrollmentAsync(CancellationToken.None);
        var enrollmentWhileRunning = context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        await WaitForDeferralAsync(enrollmentWhileRunning);
        var readsWhileRunning = context.Composition.EnrollCalls;

        provider.ReleaseSuccess();
        var ready = await WaitForPreparationAsync(context.Runtime);
        var retried = await context.Enrollment.EnrollAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        return new RetiredReadGateResult(
            deferred,
            ready,
            readsWhileRunning,
            retried.IsSuccess,
            context.Composition.EnrollCalls);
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

    private static async Task WaitForDeferralAsync(Task<AccountOperationResult> operation)
    {
        var result = await operation.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(result.IsDeferredActivation);
    }

    private static async Task<bool> WaitForPreparationAsync(AccountRuntime runtime)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await runtime.PrepareForEnrollmentAsync(CancellationToken.None))
            {
                return true;
            }

            await Task.Delay(10);
        }

        return false;
    }
}
