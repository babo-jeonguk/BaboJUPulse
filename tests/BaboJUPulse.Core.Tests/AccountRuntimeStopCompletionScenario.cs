using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record StopCompletionResult(
    bool TimedOut,
    bool CompletionBeforeRelease,
    bool CompletionAfterRelease,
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

    private static AccountRuntimeSet CreateSet(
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

    private static QuotaRefreshFakeProvider CreateBlockingProvider(QuotaAccount account)
    {
        var provider = new QuotaRefreshFakeProvider(
            account.ProviderId,
            ProviderAgnosticActivationData.CreateObservation(account));
        provider.Blocks();
        return provider;
    }
}
