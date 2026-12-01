using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed class AccountSettingsTestContext : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly ManualTimeProvider _time;

    internal AccountSettingsTestContext(QuotaRefreshPolicy? policy = null)
    {
        _time = new ManualTimeProvider(Start);
        Runtime = new AccountRuntime(
            _time,
            policy ?? QuotaRefreshPolicy.Default,
            Composition,
            (_, _) => { });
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

    internal async Task<AccountConfiguration> BindAndSetLocalAsync()
    {
        _ = await Binding.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var configuration = await Binding.LoadAsync() ??
            throw new InvalidOperationException("The test account was not persisted.");
        Runtime.SetLocalAccount(configuration);
        return configuration;
    }

    internal void WriteCorruptKey(AccountConfiguration configuration)
    {
        var target = AccountKeyTarget.Create(configuration.ProviderId, configuration.AccountId, configuration.BindingKeyId);
        Binding.Keys.Write(target, new byte[] { 1, 2, 3 });
    }

    internal void UseFixedProvider()
    {
        Composition.ProviderFactory = (configuration, _) =>
        {
            var account = configuration.CreateQuotaAccount();
            return new FixedTestQuotaProvider(
                account.ProviderId,
                ProviderAgnosticActivationData.CreateObservation(account));
        };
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

    public void Dispose()
    {
        Runtime.Dispose();
        _operationGate.Dispose();
        Binding.Dispose();
    }
}
