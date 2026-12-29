using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed class AccountSettingsTestContext : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly ManualTimeProvider _time;
    private readonly TimeProvider _clock;

    internal AccountSettingsTestContext(
        QuotaRefreshPolicy? policy = null,
        TimeProvider? timeProvider = null)
    {
        _time = new ManualTimeProvider(Start);
        _clock = timeProvider ?? _time;
        Runtimes = CreateRuntimes(policy);
        Workflow = new AccountBindingWorkflow(Binding.Store, Binding.Binding, Runtimes);
        Settings = new AccountSettingsService(
            Binding.Store,
            Runtimes,
            Binding.Binding,
            Workflow,
            _ => { });
        Enrollment = new AccountEnrollmentWorkflow(
            Runtimes,
            Workflow,
            Composition,
            Runtimes.OperationLimiter,
            TestProviders.Reservations());
    }

    internal AccountBindingTestContext Binding { get; } = new();

    internal FakeQuotaProviderComposition Composition { get; } = new();

    internal AccountRuntimeSet Runtimes { get; }

    internal AccountRuntime Runtime => Runtimes.Runtimes[0];

    internal bool HasPendingTimer(TimeSpan dueIn) => _time.HasPendingTimer(dueIn);

    internal void Advance(TimeSpan duration) => _time.Advance(duration);

    internal AccountBindingWorkflow Workflow { get; }

    internal AccountSettingsService Settings { get; }

    internal AccountEnrollmentWorkflow Enrollment { get; }

    internal AccountRuntime SetLocalAccount(AccountConfiguration configuration)
    {
        var runtime = Runtimes.GetOrCreate(configuration);
        runtime.SetLocalAccount(configuration);
        return runtime;
    }

    internal void WriteCorruptKey(AccountConfiguration configuration)
    {
        var target = AccountKeyTarget.Create(configuration.ProviderId, configuration.AccountId, configuration.BindingKeyId);
        Binding.Keys.Write(target, new byte[] { 1, 2, 3 });
    }

    internal async Task<bool> RunDisableEnableCyclesAsync(int cycles)
    {
        for (var index = 0; index < cycles; index++)
        {
            if (!(await Settings.DisableAsync(CancellationToken.None)).IsSuccess ||
                !(await Settings.EnableAsync(CancellationToken.None)).IsSuccess)
            {
                return false;
            }
        }

        return true;
    }

    private AccountRuntimeSet CreateRuntimes(QuotaRefreshPolicy? policy) =>
        new(
            _clock,
            policy ?? QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver([Composition]),
            (_, _, _) => { });

    public void Dispose()
    {
        Runtimes.Dispose();
        Binding.Dispose();
    }
}
