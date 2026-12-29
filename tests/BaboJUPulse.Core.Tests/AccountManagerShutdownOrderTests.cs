using System.Collections.Concurrent;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountManagerShutdownOrderTests
{
    [Fact]
    public async Task RuntimesThenTheStoreThenOwnershipEndOnlyAfterTheRead()
    {
        var account = ProviderAgnosticActivationData.CreateAccount();
        var provider = AccountRuntimeStopCompletionScenario.CreateBlockingProvider(account);
        using var limiter = new ProviderOperationLimiter(1);
        using var runtimes = AccountRuntimeStopCompletionScenario.CreateSet(account, provider, limiter);
        await StartReadAsync(runtimes, account, provider);
        var log = new ShutdownLog();
        using var store = new CallbackDisposable(() => log.Add($"store with {runtimes.Runtimes.Count} runtimes"));
        using var ownership = new CallbackDisposable(() => log.End("ownership"));
        try
        {
            AccountManagerShutdown.Dispose(runtimes, store, ownership);
            Assert.True(await runtimes.StopAllAsync());
            await log.AssertNothingEndsAsync();
        }
        finally
        {
            provider.ReleaseSuccess();
        }

        await log.Ended.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(["store with 0 runtimes", "ownership"], log.Events);
    }

    private static async Task StartReadAsync(
        AccountRuntimeSet runtimes,
        QuotaAccount account,
        QuotaRefreshFakeProvider provider)
    {
        var key = new byte[32];
        var configuration = ProviderAgnosticActivationData.CreateConfiguration(account, key);
        Assert.Equal(QuotaActivationOutcome.Activated, await runtimes.ActivateAsync(configuration, key));
        await provider.WaitForCallsAsync(1);
    }

    private sealed class ShutdownLog
    {
        private readonly ConcurrentQueue<string> _events = new();
        private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal string[] Events => _events.ToArray();

        internal Task Ended => _ended.Task;

        /// <summary>The stop timed out, so only the unfinished read holds the shutdown back.</summary>
        internal async Task AssertNothingEndsAsync()
        {
            await Assert.ThrowsAsync<TimeoutException>(() => Ended.WaitAsync(TimeSpan.FromMilliseconds(250)));
            Assert.Empty(Events);
        }

        internal void Add(string value) => _events.Enqueue(value);

        internal void End(string value)
        {
            Add(value);
            _ended.TrySetResult();
        }
    }

    private sealed class CallbackDisposable(Action onDispose) : IDisposable
    {
        private Action? _onDispose = onDispose;

        public void Dispose() => Interlocked.Exchange(ref _onDispose, null)?.Invoke();
    }
}
