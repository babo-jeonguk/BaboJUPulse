using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class OpenCodeMultiAccountBindingTests
{
    [Fact]
    public async Task TwoOpenCodeAccountsUseSeparateProtectedTargetsAndRemovalPreservesTheSibling()
    {
        var result = await OpenCodeMultiAccountScenario.RunAsync();

        Assert.True(result.BothBound);
        Assert.Equal(2, result.LocalAccountCount);
        Assert.True(result.DistinctProtectedTargets);
        Assert.True(result.FirstTargetRemoved);
        Assert.True(result.SiblingTargetRetained);
        Assert.Equal(1, result.RemainingAccountCount);
    }
}

internal sealed record OpenCodeMultiAccountResult(
    bool BothBound,
    int LocalAccountCount,
    bool DistinctProtectedTargets,
    bool FirstTargetRemoved,
    bool SiblingTargetRetained,
    int RemainingAccountCount);

internal static class OpenCodeMultiAccountScenario
{
    internal static async Task<OpenCodeMultiAccountResult> RunAsync()
    {
        using var context = new AccountBindingTestContext();
        var firstId = QuotaAccountId.New();
        var secondId = QuotaAccountId.New();
        var first = await BindAsync(context, "first", firstId, "oc_sk_first_0123456789");
        var second = await BindAsync(context, "second", secondId, "oc_sk_second_0123456789");
        var firstConfiguration = await FindAsync(context, firstId);
        var secondConfiguration = await FindAsync(context, secondId);
        var firstTarget = ProviderSecretTarget(firstConfiguration);
        var secondTarget = ProviderSecretTarget(secondConfiguration);
        var bothBound = first.IsSuccess && second.IsSuccess;
        var beforeRemoval = await context.Store.LoadAsync(CancellationToken.None);

        var removal = await context.Workflow.RemoveAsync(firstConfiguration, CancellationToken.None);
        var remaining = await context.Store.LoadAsync(CancellationToken.None);
        return new OpenCodeMultiAccountResult(
            bothBound,
            beforeRemoval.Accounts.Count,
            !string.Equals(firstTarget, secondTarget, StringComparison.Ordinal),
            removal.IsSuccess && !context.Keys.Contains(firstTarget),
            context.Keys.Contains(secondTarget),
            remaining.Accounts.Count);
    }

    private static Task<AccountOperationResult> BindAsync(
        AccountBindingTestContext context,
        string suffix,
        QuotaAccountId accountId,
        string key) =>
        context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            CreateEnrollment(suffix),
            accountId,
            System.Text.Encoding.UTF8.GetBytes(key),
            CancellationToken.None);

    private static async Task<AccountConfiguration> FindAsync(
        AccountBindingTestContext context,
        QuotaAccountId accountId)
    {
        var load = await context.Store.LoadAsync(CancellationToken.None);
        return load.Accounts.Single(account => account.AccountId == accountId.Value);
    }

    private static QuotaEnrollment CreateEnrollment(string suffix) =>
        new(
            new ProviderId("opencode-go"),
            QuotaAuthorizationKind.UserSuppliedKey,
            new QuotaSource("OpenCode Go", "test", QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts("opencode-go", suffix),
            planLabel: null);

    private static string ProviderSecretTarget(AccountConfiguration configuration) =>
        AccountKeyTarget.CreateProviderSecret(
            configuration.ProviderId,
            configuration.AccountId,
            configuration.ProviderSecretKeyId ??
                throw new InvalidOperationException("The provider secret reference is missing."));
}
