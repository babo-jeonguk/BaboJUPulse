using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed class AccountSettingsTestContext : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly ManualTimeProvider _time;
    private readonly TimeProvider _clock;

    internal AccountSettingsTestContext(
        QuotaRefreshPolicy? policy = null,
        TimeProvider? timeProvider = null)
    {
        _time = new ManualTimeProvider(Start);
        _clock = timeProvider ?? _time;
        Runtime = CreateRuntime(policy);
        Workflow = new AccountBindingWorkflow(Binding.Store, Binding.Binding, Runtime);
        Settings = new AccountSettingsService(
            Binding.Store,
            Runtime,
            Binding.Binding,
            Workflow,
            _ => { },
            _operationGate);
        Enrollment = new AccountEnrollmentWorkflow(
            Runtime,
            Workflow,
            Composition,
            _operationGate);
    }

    internal AccountBindingTestContext Binding { get; } = new();

    internal FakeQuotaProviderComposition Composition { get; } = new();

    internal AccountRuntime Runtime { get; }

    internal bool HasPendingTimer(TimeSpan dueIn) => _time.HasPendingTimer(dueIn);

    internal void Advance(TimeSpan duration) => _time.Advance(duration);

    internal AccountBindingWorkflow Workflow { get; }

    internal AccountSettingsService Settings { get; }

    internal AccountEnrollmentWorkflow Enrollment { get; }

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

    private AccountRuntime CreateRuntime(QuotaRefreshPolicy? policy) =>
        AccountRuntimeFactory.Create(
            _clock,
            policy ?? QuotaRefreshPolicy.Default,
            Composition,
            (_, _) => { });

    public void Dispose()
    {
        Runtime.Dispose();
        _operationGate.Dispose();
        Binding.Dispose();
    }
}
