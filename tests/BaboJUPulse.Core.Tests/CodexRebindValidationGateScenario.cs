using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record RebindValidationGateResult(
    AccountOperationResult First,
    int EnrollmentReadsWhileRunning,
    AccountOperationResult Second,
    int EnrollmentReadsAfterCompletion);

internal static class CodexRebindValidationGateScenario
{
    internal static async Task<RebindValidationGateResult> RunAsync()
    {
        using var context = new AccountSettingsTestContext(CreatePolicy(), TimeProvider.System);
        var provider = CreateBlockingProvider();
        context.Composition.ProviderFactory = (_, _) => provider;
        Assert.True((await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None)).IsSuccess);
        await provider.WaitForCallsAsync(1);

        var first = await context.Enrollment.RebindAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        var readsWhileRunning = context.Composition.EnrollCalls;

        provider.ReleaseSuccess();
        await WaitForReleaseAsync(context);
        var second = await context.Enrollment.RebindAsync(
            AccountBindingTestContext.Input,
            CancellationToken.None);
        return new RebindValidationGateResult(
            first,
            readsWhileRunning,
            second,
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

    private static async Task WaitForReleaseAsync(AccountSettingsTestContext context)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await context.Runtime.PrepareForEnrollmentAsync(CancellationToken.None))
            {
                return;
            }

            await Task.Delay(10);
        }
    }
}
