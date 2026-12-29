using System.Text;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountProviderSecretTests
{
    [Fact]
    public async Task KeyBoundEnrollmentWritesBothProtectedEntriesAndNoSecretInJson()
    {
        using var context = new AccountBindingTestContext();
        await AssertSecretPersistedAsync(context, Encoding.UTF8.GetBytes("oc_sk_fixture_secret"));
    }

    private static async Task AssertSecretPersistedAsync(
        AccountBindingTestContext context,
        byte[] key)
    {
        var result = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            KeyEnrollment("one"),
            key,
            CancellationToken.None);
        var configuration = await context.LoadAsync();
        Assert.True(result.IsSuccess);
        Assert.NotNull(configuration?.ProviderSecretKeyId);
        Assert.Equal(2, context.Keys.Count);
        Assert.True(context.Keys.Contains(ProviderSecretTarget(configuration)));
        Assert.Equal(key, context.Binding.ReadProviderSecret(configuration));
        Assert.DoesNotContain(
            Encoding.UTF8.GetString(key),
            await File.ReadAllTextAsync(context.Store.FilePath),
            StringComparison.Ordinal);
        Assert.Equal(1, context.Activation.Calls);
    }

    [Fact]
    public async Task ActivationFailureRemovesBothProtectedEntriesAndTheRecord()
    {
        using var context = new AccountBindingTestContext();
        context.Activation.Fail = true;

        var result = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            KeyEnrollment("one"),
            Encoding.UTF8.GetBytes("oc_sk_fixture_secret"),
            CancellationToken.None);

        Assert.True(result.IsStorageFailure);
        Assert.Null(await context.LoadAsync());
        Assert.Equal(0, context.Keys.Count);
    }

    [Fact]
    public async Task RemoveDeletesTheProviderSecretAndBindingKey()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            KeyEnrollment("one"),
            Encoding.UTF8.GetBytes("oc_sk_fixture_secret"),
            CancellationToken.None);
        var configuration = await context.LoadAsync();
        Assert.NotNull(configuration);

        var result = await context.Workflow.RemoveAsync(configuration, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
        Assert.Null(context.Binding.ReadProviderSecret(configuration));
    }

    [Fact]
    public async Task UserSuppliedKeyRebindIsRejectedWithoutChangingTheBinding()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            KeyEnrollment("one"),
            Encoding.UTF8.GetBytes("oc_sk_fixture_secret"),
            CancellationToken.None);
        var configuration = await context.LoadAsync();
        Assert.NotNull(configuration);

        var result = await context.Workflow.RebindAsync(
            configuration,
            AccountBindingTestContext.Input,
            KeyEnrollment("two"),
            CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(QuotaFailureKind.Unsupported, result.Failure?.Kind);
        Assert.Equal(1, context.Activation.Calls);
        Assert.Equal(2, context.Keys.Count);
        var restored = await context.LoadAsync();
        Assert.NotNull(restored);
        Assert.Equal(configuration.AccountId, restored.AccountId);
        Assert.Equal(configuration.BindingKeyId, restored.BindingKeyId);
        Assert.Equal(configuration.BindingFingerprint, restored.BindingFingerprint);
        Assert.Equal(configuration.ProviderSecretKeyId, restored.ProviderSecretKeyId);
    }

    [Fact]
    public async Task MissingProviderSecretInputFailsClosedBeforePersisting()
    {
        using var context = new AccountBindingTestContext();

        var result = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            KeyEnrollment("one"),
            CancellationToken.None);

        Assert.Equal(QuotaFailureKind.BindingUnavailable, result.Failure?.Kind);
        Assert.Null(await context.LoadAsync());
        Assert.Equal(0, context.Keys.Count);
        Assert.Equal(0, context.Activation.Calls);
    }

    private static QuotaEnrollment KeyEnrollment(string suffix) =>
        new(
            new ProviderId("opencode-go"),
            QuotaAuthorizationKind.UserSuppliedKey,
            new QuotaSource("OpenCode Go usage", null, QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts("opencode-go", suffix),
            planLabel: null);

    private static string ProviderSecretTarget(AccountConfiguration configuration) =>
        AccountKeyTarget.CreateProviderSecret(
            configuration.ProviderId,
            configuration.AccountId,
            configuration.ProviderSecretKeyId ??
                throw new InvalidOperationException("The provider secret reference is missing."));
}
