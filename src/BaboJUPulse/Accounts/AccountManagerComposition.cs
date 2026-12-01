using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Accounts;

internal sealed record AccountManagerComponents(
    AccountRuntime Runtime,
    AccountEnrollmentCoordinator Enrollment,
    AccountSettingsService Settings);

internal static class AccountManagerComposition
{
    internal static AccountManagerComponents Create(
        LocalAccountStore store,
        TimeProvider timeProvider,
        IReadOnlyList<IQuotaProviderComposition> compositions,
        SemaphoreSlim operationGate,
        Action<QuotaAccountState?, bool> publish,
        Action<string> showMessage)
    {
        var binding = CreateBinding(timeProvider);
        var runtime = CreateRuntime(timeProvider, compositions, publish, binding);
        var bindingWorkflow = new AccountBindingWorkflow(store, binding, runtime);
        return new AccountManagerComponents(
            runtime,
            CreateEnrollment(runtime, bindingWorkflow, compositions, operationGate),
            CreateSettings(store, runtime, binding, bindingWorkflow, showMessage, operationGate));
    }

    private static AccountBindingService CreateBinding(TimeProvider timeProvider) =>
        new(new WindowsAccountKeyStore(), timeProvider);

    private static AccountRuntime CreateRuntime(
        TimeProvider timeProvider,
        IReadOnlyList<IQuotaProviderComposition> compositions,
        Action<QuotaAccountState?, bool> publish,
        AccountBindingService binding) =>
        AccountRuntimeFactory.Create(
            timeProvider,
            QuotaRefreshPolicy.Default,
            new QuotaProviderCompositionResolver(compositions),
            publish,
            configuration => binding.ReadProviderSecret(configuration));

    private static AccountEnrollmentCoordinator CreateEnrollment(
        AccountRuntime runtime,
        AccountBindingWorkflow bindingWorkflow,
        IReadOnlyList<IQuotaProviderComposition> compositions,
        SemaphoreSlim operationGate) =>
        new(runtime, bindingWorkflow, compositions, operationGate);

    private static AccountSettingsService CreateSettings(
        LocalAccountStore store,
        AccountRuntime runtime,
        AccountBindingService binding,
        AccountBindingWorkflow bindingWorkflow,
        Action<string> showMessage,
        SemaphoreSlim operationGate) =>
        new(store, runtime, binding, bindingWorkflow, showMessage, operationGate);
}
