using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

internal sealed record AccountManagerComponents(
    LocalAccountStore Store,
    AccountRuntimeSet Runtimes,
    AccountEnrollmentCoordinator Enrollment,
    AccountSettingsService Settings);

internal sealed record AccountManagerInputs(
    LocalAccountStore Store,
    IAccountKeyStore KeyStore,
    TimeProvider TimeProvider,
    ProviderCatalog Providers,
    IReadOnlyList<IQuotaProviderComposition> Compositions,
    Action<QuotaAccountId, QuotaAccountState?, bool> Publish,
    Action<string> ShowMessage);

internal static class AccountManagerComposition
{
    internal static AccountManagerComponents Create(AccountManagerInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.Compositions.Count == 0)
        {
            throw new ArgumentException("At least one provider composition is required.", nameof(inputs));
        }

        var binding = new AccountBindingService(inputs.KeyStore, inputs.TimeProvider);
        var resolver = new QuotaProviderCompositionResolver(inputs.Compositions);
        var runtimes = CreateRuntimes(inputs, binding, resolver);
        var bindingWorkflow = CreateBindingWorkflow(inputs, binding, runtimes, resolver);
        return new AccountManagerComponents(
            inputs.Store,
            runtimes,
            CreateEnrollment(inputs, runtimes, bindingWorkflow),
            CreateSettings(inputs, binding, runtimes, bindingWorkflow, resolver));
    }

    private static AccountRuntimeSet CreateRuntimes(
        AccountManagerInputs inputs,
        AccountBindingService binding,
        QuotaProviderCompositionResolver resolver) =>
        new(
            inputs.TimeProvider,
            QuotaRefreshPolicy.Default,
            resolver,
            inputs.Publish,
            configuration => binding.ReadProviderSecret(configuration));

    private static AccountBindingWorkflow CreateBindingWorkflow(
        AccountManagerInputs inputs,
        AccountBindingService binding,
        AccountRuntimeSet runtimes,
        QuotaProviderCompositionResolver resolver) =>
        new(
            inputs.Store,
            binding,
            runtimes,
            new AccountLocalState(
                CreateLocalStateCleanup(resolver),
                CreateLocalStateEnrollment(resolver)));

    private static AccountSettingsService CreateSettings(
        AccountManagerInputs inputs,
        AccountBindingService binding,
        AccountRuntimeSet runtimes,
        AccountBindingWorkflow bindingWorkflow,
        QuotaProviderCompositionResolver resolver) =>
        new(
            inputs.Store,
            runtimes,
            binding,
            bindingWorkflow,
            inputs.ShowMessage,
            resolver);

    private static AccountEnrollmentCoordinator CreateEnrollment(
        AccountManagerInputs inputs,
        AccountRuntimeSet runtimes,
        AccountBindingWorkflow bindingWorkflow) =>
        new(
            runtimes,
            bindingWorkflow,
            inputs.Compositions,
            runtimes.OperationLimiter,
            new AccountEnrollmentReservations(inputs.Providers));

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
}
