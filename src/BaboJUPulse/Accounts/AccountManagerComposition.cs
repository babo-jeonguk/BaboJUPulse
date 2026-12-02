using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Accounts;

internal sealed record AccountManagerComponents(
    AccountRuntime Runtime,
    AccountEnrollmentCoordinator Enrollment,
    AccountSettingsService Settings);

internal sealed record AccountManagerInputs(
    LocalAccountStore Store,
    TimeProvider TimeProvider,
    IReadOnlyList<IQuotaProviderComposition> Compositions,
    SemaphoreSlim OperationGate,
    Action<QuotaAccountState?, bool> Publish,
    Action<string> ShowMessage);

internal static class AccountManagerComposition
{
    internal static AccountManagerComponents Create(AccountManagerInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return CreateComponents(inputs);
    }

    private static AccountManagerComponents CreateComponents(AccountManagerInputs inputs)
    {
        var binding = CreateBinding(inputs.TimeProvider);
        var resolver = new QuotaProviderCompositionResolver(inputs.Compositions);
        var runtime = CreateRuntime(inputs, binding, resolver);
        return CreateComponents(
            inputs,
            binding,
            runtime,
            CreateBindingWorkflow(inputs, binding, runtime, resolver));
    }

    private static AccountBindingWorkflow CreateBindingWorkflow(
        AccountManagerInputs inputs,
        AccountBindingService binding,
        AccountRuntime runtime,
        QuotaProviderCompositionResolver resolver) =>
        new(
            inputs.Store,
            binding,
            runtime,
            new AccountLocalState(
                CreateLocalStateCleanup(resolver),
                CreateLocalStateEnrollment(resolver)));

    private static AccountManagerComponents CreateComponents(
        AccountManagerInputs inputs,
        AccountBindingService binding,
        AccountRuntime runtime,
        AccountBindingWorkflow bindingWorkflow) =>
        new(
            runtime,
            CreateEnrollment(runtime, bindingWorkflow, inputs),
            CreateSettings(binding, runtime, bindingWorkflow, inputs));

    private static AccountBindingService CreateBinding(TimeProvider timeProvider) =>
        new(new WindowsAccountKeyStore(), timeProvider);

    private static AccountRuntime CreateRuntime(
        AccountManagerInputs inputs,
        AccountBindingService binding,
        QuotaProviderCompositionResolver resolver) =>
        AccountRuntimeFactory.Create(
            inputs.TimeProvider,
            QuotaRefreshPolicy.Default,
            resolver,
            inputs.Publish,
            configuration => binding.ReadProviderSecret(configuration));

    private static Func<ProviderId, IReadOnlyDictionary<string, string>, CancellationToken, Task<bool>>
        CreateLocalStateCleanup(QuotaProviderCompositionResolver resolver) =>
        (providerId, settings, cancellationToken) =>
        {
            var composition = resolver.Find(providerId);
            return composition is IProviderLocalStateCleanup cleanup
                ? cleanup.RemoveLocalStateAsync(settings, cancellationToken)
                : Task.FromResult(true);
        };

    private static Func<ProviderId, IReadOnlyDictionary<string, string>, CancellationToken, Task<bool>>
        CreateLocalStateEnrollment(QuotaProviderCompositionResolver resolver) =>
        (providerId, settings, cancellationToken) =>
        {
            var composition = resolver.Find(providerId);
            return composition is IProviderLocalStateEnrollment enrollment
                ? enrollment.CreateLocalStateAsync(settings, cancellationToken)
                : Task.FromResult(true);
        };

    private static AccountEnrollmentCoordinator CreateEnrollment(
        AccountRuntime runtime,
        AccountBindingWorkflow bindingWorkflow,
        AccountManagerInputs inputs) =>
        new(runtime, bindingWorkflow, inputs.Compositions, inputs.OperationGate);

    private static AccountSettingsService CreateSettings(
        AccountBindingService binding,
        AccountRuntime runtime,
        AccountBindingWorkflow bindingWorkflow,
        AccountManagerInputs inputs) =>
        new(
            inputs.Store,
            runtime,
            binding,
            bindingWorkflow,
            inputs.ShowMessage,
            inputs.OperationGate);
}
