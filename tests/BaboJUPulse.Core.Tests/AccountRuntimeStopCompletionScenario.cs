using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record StopCompletionResult(
    bool TimedOut,
    bool CompletionBeforeRelease,
    bool CompletionAfterRelease,
    bool SlotReleasedAfterCompletion);

internal sealed record AdmittedRuntimeStopResult(
    bool CompletedBeforeRelease,
    bool CompletedAfterRelease,
    bool SlotReleasedAfterCompletion);

internal static class AccountRuntimeStopCompletionScenario
{
    internal static async Task<StopCompletionResult> RunAsync()
    {
        var account = ProviderAgnosticActivationData.CreateAccount();
        var provider = CreateBlockingProvider(account);
        var limiter = new ProviderOperationLimiter(1);
        var set = CreateSet(account, provider, limiter);
        try
        {
            var key = new byte[32];
            var configuration = ProviderAgnosticActivationData.CreateConfiguration(account, key);
            Assert.Equal(
                QuotaActivationOutcome.Activated,
                await set.ActivateAsync(configuration, key));
            await provider.WaitForCallsAsync(1);

            var timedOut = await set.StopAllAsync();
            var completionBeforeRelease = set.Completion.IsCompleted;
            provider.ReleaseSuccess();
            await set.Completion.WaitAsync(TimeSpan.FromSeconds(10));
            return new StopCompletionResult(
                timedOut,
                completionBeforeRelease,
                set.Completion.IsCompleted,
                limiter.AvailableSlots == 1);
        }
        finally
        {
            provider.ReleaseSuccess();
            set.Dispose();
            limiter.Dispose();
        }
    }

    internal static async Task<AdmittedRuntimeStopResult> RunAdmittedRuntimeAsync()
    {
        var account = ProviderAgnosticActivationData.CreateAccount();
        var provider = CreateBlockingProvider(account);
        var limiter = new ProviderOperationLimiter(1);
        var set = CreateSet(account, provider, limiter);
        var operation = set.TryBeginOperation();
        Assert.NotNull(operation);
        try
        {
            var stopTask = set.StopAndCompleteAsync();
            var key = new byte[32];
            var configuration = ProviderAgnosticActivationData.CreateConfiguration(account, key);
            Assert.Equal(
                QuotaActivationOutcome.Activated,
                await set.ActivateAsync(configuration, key));
            await provider.WaitForCallsAsync(1);
            operation.Dispose();

            await WaitForRuntimeStoppedAsync(set, account.AccountId);
            var completedBeforeRelease = stopTask.IsCompleted;
            provider.ReleaseSuccess();
            await stopTask.WaitAsync(TimeSpan.FromSeconds(10));
            return new AdmittedRuntimeStopResult(
                completedBeforeRelease,
                stopTask.IsCompleted,
                limiter.AvailableSlots == 1);
        }
        finally
        {
            provider.ReleaseSuccess();
            set.Dispose();
            limiter.Dispose();
        }
    }

    private static async Task WaitForRuntimeStoppedAsync(
        AccountRuntimeSet set,
        QuotaAccountId accountId)
    {
        for (var attempt = 0; attempt < 500; attempt++)
        {
            if (set.TryGet(accountId, out var runtime) && !runtime.IsEnabled)
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException("The runtime created by admitted work was not stopped.");
    }

    internal static AccountRuntimeSet CreateSet(
        QuotaAccount account,
        QuotaRefreshFakeProvider provider,
        ProviderOperationLimiter limiter) =>
        new(
            TimeProvider.System,
            new QuotaRefreshPolicy(
                readTimeout: TimeSpan.FromMilliseconds(50),
                cleanupGrace: TimeSpan.FromMilliseconds(20)),
            new QuotaProviderCompositionResolver([new FixedComposition(account.ProviderId.Value, provider)]),
            static (_, _, _) => { },
            operationLimiter: limiter);

    internal static QuotaRefreshFakeProvider CreateBlockingProvider(QuotaAccount account)
    {
        var provider = new QuotaRefreshFakeProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
        provider.Blocks();
        return provider;
    }
}
