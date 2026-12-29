using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountBindingWorkflowTests
{
    [Fact]
    public async Task BindNewWritesOneKeyAndConfigurationThenActivates()
    {
        using var context = new AccountBindingTestContext();
        var enrollment = AccountBindingTestContext.Enrollment("one");

        var result = await context.Workflow.BindNewAsync(AccountBindingTestContext.Input, enrollment, CancellationToken.None);
        var configuration = await context.LoadAsync();

        Assert.True(result.IsSuccess);
        Assert.NotNull(configuration);
        Assert.Equal(1, context.Keys.Count);
        Assert.Equal(1, context.Activation.Calls);
        Assert.NotNull(context.Activation.LastKey);
        var target = AccountKeyTarget.Create(configuration.ProviderId, configuration.AccountId, configuration.BindingKeyId);
        Assert.True(context.Keys.Contains(target));
        Assert.Equal(
            QuotaBindingFingerprint.Create(context.Activation.LastKey, enrollment.BindingMaterial),
            configuration.BindingFingerprint);
    }

    [Fact]
    public async Task BindNewActivationFailureRemovesTheNewKeyAndConfiguration()
    {
        using var context = new AccountBindingTestContext();
        context.Activation.Fail = true;

        var result = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);

        Assert.True(result.IsStorageFailure);
        Assert.Null(await context.LoadAsync());
        Assert.Equal(0, context.Keys.Count);
        Assert.Equal(1, context.Activation.Calls);
    }

    [Fact]
    public async Task SaveFailureBeforeLocalStateCreationDoesNotInvokeCleanup()
    {
        using var context = new AccountBindingTestContext();
        ProviderId? cleanedProvider = null;
        var workflow = CreateFailingStoreWorkflow(
            context,
            cleanupSucceeds: true,
            providerId => cleanedProvider = providerId);

        var result = await workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);

        Assert.True(result.IsStorageFailure);
        Assert.Null(cleanedProvider);
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task RemovalWithStaleConfigurationDoesNotDeleteANewerRecord()
    {
        using var context = new AccountBindingTestContext();
        var enrollment = AccountBindingTestContext.Enrollment("one");
        Assert.True((await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            enrollment,
            CancellationToken.None)).IsSuccess);
        var original = await context.LoadAsync();
        Assert.NotNull(original);

        var replacementKey = new byte[32];
        var newer = original with
        {
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = QuotaBindingFingerprint.Create(
                replacementKey,
                enrollment.BindingMaterial),
        };
        Assert.True((await context.Store.UpdateAsync(original, newer, CancellationToken.None)).IsSuccess);

        var result = await context.Workflow.RemoveAsync(original, CancellationToken.None);

        Assert.True(result.IsCleanupIncomplete);
        var persisted = await context.LoadAsync();
        Assert.NotNull(persisted);
        Assert.Equal(newer.BindingKeyId, persisted.BindingKeyId);
        Assert.Equal(newer.BindingFingerprint, persisted.BindingFingerprint);
    }

    [Fact]
    public async Task LocalStateCreationFailureAfterSaveReportsStorageFailureAndRemovesTheAccount()
    {
        using var context = new AccountBindingTestContext();

        var result = await CreateLocalStateFailureWorkflow(context, creationSucceeds: false, cleanupSucceeds: true)
            .BindNewAsync(
                AccountBindingTestContext.Input,
                AccountBindingTestContext.Enrollment("one"),
                CancellationToken.None);

        Assert.True(result.IsStorageFailure);
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task LocalStateCreationFailureWithFailedCleanupRetainsTheSavedReference()
    {
        using var context = new AccountBindingTestContext();

        var result = await CreateLocalStateFailureWorkflow(context, creationSucceeds: false, cleanupSucceeds: false)
            .BindNewAsync(
                AccountBindingTestContext.Input,
                AccountBindingTestContext.Enrollment("one"),
                CancellationToken.None);

        Assert.True(result.IsCleanupIncomplete);
        Assert.Equal(1, context.Keys.Count);
        Assert.NotNull(await context.LoadAsync());
    }

    [Fact]
    public async Task LocalStateCreationIsAttemptedOnlyAfterTheConfigurationIsSaved()
    {
        using var context = new AccountBindingTestContext();
        var configurationSavedBeforeCreation = false;
        var workflow = new AccountBindingWorkflow(
            context.Store,
            context.Binding,
            context.Activation,
            localState: new AccountLocalState((_, _, _) => Task.FromResult(true),
                (_, _, _) =>
            {
                configurationSavedBeforeCreation = File.Exists(context.Store.FilePath);
                return Task.FromResult(true);
            }));

        var result = await workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(configurationSavedBeforeCreation);
    }

    private static AccountBindingWorkflow CreateFailingStoreWorkflow(
        AccountBindingTestContext context,
        bool cleanupSucceeds,
        Action<ProviderId>? observe)
    {
        Directory.CreateDirectory(context.Store.FilePath);
        return new AccountBindingWorkflow(
            context.Store,
            context.Binding,
            context.Activation,
            new AccountLocalState((providerId, _, _) =>
            {
                observe?.Invoke(providerId);
                return Task.FromResult(cleanupSucceeds);
            }));
    }

    private static AccountBindingWorkflow CreateLocalStateFailureWorkflow(
        AccountBindingTestContext context,
        bool creationSucceeds,
        bool cleanupSucceeds) =>
        new(
            context.Store,
            context.Binding,
            context.Activation,
            new AccountLocalState(
                (_, _, _) => Task.FromResult(cleanupSucceeds),
                (_, _, _) => Task.FromResult(creationSucceeds)));

    [Fact]
    public async Task CancellationDuringNewBindRemovesTheNewKeyAndConfiguration()
    {
        using var context = new AccountBindingTestContext();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => context.Workflow.BindNewAsync(
                AccountBindingTestContext.Input,
                AccountBindingTestContext.Enrollment("one"),
                cancellation.Token));

        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task CancellationDuringRebindRestoresThePreviousKeyAndConfiguration()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var oldConfiguration = await context.LoadAsync();
        Assert.NotNull(oldConfiguration);
        var oldTarget = AccountKeyTarget.Create(oldConfiguration.ProviderId, oldConfiguration.AccountId, oldConfiguration.BindingKeyId);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => context.Workflow.RebindAsync(
                oldConfiguration,
                AccountBindingTestContext.Input,
                AccountBindingTestContext.Enrollment("two"),
                cancellation.Token));

        var restored = await context.LoadAsync();
        Assert.NotNull(restored);
        Assert.Equal(oldConfiguration.BindingKeyId, restored.BindingKeyId);
        Assert.True(context.Keys.Contains(oldTarget));
        Assert.Equal(1, context.Keys.Count);
    }

    [Fact]
    public async Task RebindRotatesTheKeyAndDeletesTheOldOneOnlyAfterActivation()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var oldConfiguration = await context.LoadAsync();
        Assert.NotNull(oldConfiguration);
        var oldTarget = AccountKeyTarget.Create(oldConfiguration.ProviderId, oldConfiguration.AccountId, oldConfiguration.BindingKeyId);

        var result = await context.Workflow.RebindAsync(
            oldConfiguration,
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("two"),
            CancellationToken.None);
        var updated = await context.LoadAsync();

        Assert.True(result.IsSuccess);
        Assert.NotNull(updated);
        Assert.NotEqual(oldConfiguration.BindingKeyId, updated.BindingKeyId);
        Assert.False(context.Keys.Contains(oldTarget));
        Assert.True(context.Keys.Contains(AccountKeyTarget.Create(updated.ProviderId, updated.AccountId, updated.BindingKeyId)));
        Assert.Equal(2, context.Activation.Calls);
    }

    [Fact]
    public async Task RebindActivationFailureRestoresThePreviousConfigurationAndKey()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var oldConfiguration = await context.LoadAsync();
        Assert.NotNull(oldConfiguration);
        var oldTarget = AccountKeyTarget.Create(oldConfiguration.ProviderId, oldConfiguration.AccountId, oldConfiguration.BindingKeyId);
        context.Activation.Fail = true;

        var result = await context.Workflow.RebindAsync(
            oldConfiguration,
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("two"),
            CancellationToken.None);
        var restored = await context.LoadAsync();

        Assert.True(result.IsStorageFailure);
        Assert.NotNull(restored);
        Assert.Equal(oldConfiguration.BindingKeyId, restored.BindingKeyId);
        Assert.True(context.Keys.Contains(oldTarget));
        Assert.Equal(1, context.Keys.Count);
    }

    [Fact]
    public async Task BindNewDeferredActivationRemovesTheNewKeyAndConfiguration()
    {
        using var context = new AccountBindingTestContext();
        context.Activation.Defer = true;

        var result = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);

        Assert.True(result.IsDeferredActivation);
        Assert.False(result.IsSuccess);
        Assert.Null(await context.LoadAsync());
        Assert.Equal(0, context.Keys.Count);
        Assert.Equal(1, context.Activation.Calls);
    }

    [Fact]
    public async Task RebindDeferredActivationRestoresThePreviousConfigurationAndKey()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var oldConfiguration = await context.LoadAsync();
        Assert.NotNull(oldConfiguration);
        var oldTarget = AccountKeyTarget.Create(
            oldConfiguration.ProviderId,
            oldConfiguration.AccountId,
            oldConfiguration.BindingKeyId);
        context.Activation.Defer = true;

        var result = await context.Workflow.RebindAsync(
            oldConfiguration,
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("two"),
            CancellationToken.None);
        var restored = await context.LoadAsync();

        Assert.True(result.IsDeferredActivation);
        Assert.False(result.IsSuccess);
        Assert.NotNull(restored);
        Assert.Equal(oldConfiguration.BindingKeyId, restored.BindingKeyId);
        Assert.True(context.Keys.Contains(oldTarget));
        Assert.Equal(1, context.Keys.Count);
    }

    [Fact]
    public async Task RemoveDeletesTheCurrentKeyAndLocalRecord()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var configuration = await context.LoadAsync();
        Assert.NotNull(configuration);

        var result = await context.Workflow.RemoveAsync(configuration, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Null(await context.LoadAsync());
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(context.Binding.ReadKey(configuration));
    }
}
