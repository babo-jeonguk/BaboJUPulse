using BaboJUPulse.Core.SharedDomain.Accounts;

namespace BaboJUPulse.Core.Tests;

internal static class AccountSettingsTestSupport
{
    internal static async Task<AccountConfiguration> BindAndSetLocalAsync(
        AccountSettingsTestContext context)
    {
        _ = await context.Binding.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var configuration = await context.Binding.LoadAsync() ??
            throw new InvalidOperationException("The test account was not persisted.");
        context.SetLocalAccount(configuration);
        return configuration;
    }

    internal static void UseFixedProvider(AccountSettingsTestContext context)
    {
        context.Composition.ProviderFactory = (configuration, _) =>
        {
            var account = configuration.CreateQuotaAccount();
            return new FixedTestQuotaProvider(
                account.ProviderId,
                ProviderAgnosticActivationData.CreateObservation(account));
        };
    }
}
