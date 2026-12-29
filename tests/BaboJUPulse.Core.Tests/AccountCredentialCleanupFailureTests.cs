using System.Text;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountCredentialCleanupFailureTests
{
    [Fact]
    public async Task PartialSecretWriteFailureRollsBackTheWrittenEntry()
    {
        var keys = new FaultingAccountKeyStore();
        keys.FailWriteOnCall(2);
        using var context = new AccountBindingTestContext(keys);

        var result = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            KeyEnrollment("one"),
            Encoding.UTF8.GetBytes("oc_sk_partial_write"),
            CancellationToken.None);

        Assert.True(result.IsStorageFailure);
        Assert.Equal(0, keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task FailedActivationCleanupIsExplicitAndCanBeRetried()
    {
        var keys = new FaultingAccountKeyStore();
        using var context = new AccountBindingTestContext(keys);
        context.Activation.Fail = true;
        keys.FailDeleteOnCall(1);

        var result = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            KeyEnrollment("one"),
            Encoding.UTF8.GetBytes("oc_sk_cleanup_failure"),
            CancellationToken.None);
        var configuration = await context.LoadAsync();
        Assert.True(result.IsCleanupIncomplete);
        Assert.NotNull(configuration);

        context.Activation.Fail = false;
        var retry = await context.Workflow.RemoveAsync(configuration, CancellationToken.None);

        Assert.True(retry.IsSuccess);
        Assert.Equal(0, keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task OldBindingDeletionFailureIsRecoveredByRemoval()
    {
        var keys = new FaultingAccountKeyStore();
        using var context = new AccountBindingTestContext(keys);
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var previous = await context.LoadAsync();
        Assert.NotNull(previous);
        keys.FailDeleteOnCall(1);

        var rebind = await context.Workflow.RebindAsync(
            previous,
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("two"),
            CancellationToken.None);
        Assert.True(rebind.IsCleanupIncomplete);
        var updated = await context.LoadAsync();
        Assert.NotNull(updated);

        var retry = await context.Workflow.RemoveAsync(updated, CancellationToken.None);
        Assert.True(retry.IsSuccess);
        Assert.Equal(0, keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task EnrollmentCleanupDeletionFailureRetainsARecoverableConfiguration()
    {
        var keys = new FaultingAccountKeyStore();
        keys.FailWriteOnCall(2);
        keys.FailDeleteOnCall(1);
        using var context = new AccountBindingTestContext(keys);

        var enrollment = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            KeyEnrollment("one"),
            Encoding.UTF8.GetBytes("oc_sk_partial_cleanup"),
            CancellationToken.None);
        Assert.True(enrollment.IsCleanupIncomplete);
        var configuration = await context.LoadAsync();
        Assert.NotNull(configuration);

        var retry = await context.Workflow.RemoveAsync(configuration, CancellationToken.None);
        Assert.True(retry.IsSuccess);
        Assert.Equal(0, keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task RebindCancellationWithCleanupFailureIsExplicitAndRecoverable()
    {
        var keys = new FaultingAccountKeyStore();
        using var context = new AccountBindingTestContext(keys);
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var previous = await context.LoadAsync();
        Assert.NotNull(previous);
        context.Activation.Cancel = true;
        keys.FailDeleteOnCall(1);

        await Assert.ThrowsAsync<AccountCleanupException>(
            () => context.Workflow.RebindAsync(
                previous,
                AccountBindingTestContext.Input,
                AccountBindingTestContext.Enrollment("two"),
                CancellationToken.None));
        var updated = await context.LoadAsync();
        Assert.NotNull(updated);

        context.Activation.Cancel = false;
        var retry = await context.Workflow.RemoveAsync(updated, CancellationToken.None);
        Assert.True(retry.IsSuccess);
        Assert.Equal(0, keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task SuccessfulRebindAlsoDrainsOlderPendingTargets()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var previous = await context.LoadAsync();
        Assert.NotNull(previous);
        var extraTarget = AccountKeyTarget.Create(
            previous.ProviderId,
            previous.AccountId,
            Guid.NewGuid());
        context.Keys.Write(extraTarget, [1, 2, 3]);
        previous = previous with { PendingCleanupTargets = [extraTarget] };

        var result = await context.Workflow.RebindAsync(
            previous,
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("two"),
            CancellationToken.None);
        var updated = await context.LoadAsync();

        Assert.True(result.IsSuccess);
        Assert.NotNull(updated);
        Assert.Null(updated.PendingCleanupTargets);
        Assert.False(context.Keys.Contains(extraTarget));
    }

    [Fact]
    public async Task ConfigurationRollbackFailureIsExplicitAndCanBeRetried()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var previous = await context.LoadAsync();
        Assert.NotNull(previous);
        context.Activation.Defer = true;
        context.Activation.OnActivate = context.BreakStore;

        var result = await context.Workflow.RebindAsync(
            previous,
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("two"),
            CancellationToken.None);
        Assert.True(result.IsCleanupIncomplete);

        context.RestoreStore();
        context.Activation.Defer = false;
        context.Activation.OnActivate = null;
        var updated = await context.LoadAsync();
        Assert.NotNull(updated);
        var retry = await context.Workflow.RemoveAsync(updated, CancellationToken.None);
        Assert.True(retry.IsSuccess);
        Assert.Equal(0, context.Keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task ForeignPendingTargetIsRejectedAndNeverDeleted()
    {
        using var context = new AccountBindingTestContext();
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var configuration = await context.LoadAsync();
        Assert.NotNull(configuration);
        var foreignTarget = AccountKeyTarget.Create(
            "codex",
            Guid.NewGuid(),
            Guid.NewGuid());
        context.Keys.Write(foreignTarget, [1, 2, 3]);
        var corrupt = configuration with
        {
            PendingCleanupTargets = [foreignTarget, "BaboJUPulse/fake/not-a-guid/x"],
        };

        Assert.False(corrupt.IsUsable(out _));
        var result = await context.Workflow.RemoveAsync(corrupt, CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(context.Keys.Contains(foreignTarget));
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task FalseDeleteResultIsExplicitAndCanBeRetried()
    {
        var keys = new FaultingAccountKeyStore();
        using var context = new AccountBindingTestContext(keys);
        _ = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("one"),
            CancellationToken.None);
        var configuration = await context.LoadAsync();
        Assert.NotNull(configuration);
        keys.ReturnFalseOnDelete = true;

        var first = await context.Workflow.RemoveAsync(configuration, CancellationToken.None);
        Assert.True(first.IsCleanupIncomplete);
        Assert.NotNull(await context.LoadAsync());

        keys.ReturnFalseOnDelete = false;
        var retry = await context.Workflow.RemoveAsync(configuration, CancellationToken.None);
        Assert.True(retry.IsSuccess);
        Assert.Equal(0, keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    [Fact]
    public async Task CancellationWithFailedCleanupThrowsExplicitCleanupException()
    {
        var keys = new FaultingAccountKeyStore();
        using var context = new AccountBindingTestContext(keys);
        context.Activation.Cancel = true;
        keys.FailDeleteOnCall(1);

        await Assert.ThrowsAsync<AccountCleanupException>(
            () => context.Workflow.BindNewAsync(
                AccountBindingTestContext.Input,
                KeyEnrollment("one"),
                Encoding.UTF8.GetBytes("oc_sk_cancel_cleanup"),
                CancellationToken.None));
        var configuration = await context.LoadAsync();
        Assert.NotNull(configuration);

        context.Activation.Cancel = false;
        var retry = await context.Workflow.RemoveAsync(configuration, CancellationToken.None);
        Assert.True(retry.IsSuccess);
        Assert.Equal(0, keys.Count);
        Assert.Null(await context.LoadAsync());
    }

    private static QuotaEnrollment KeyEnrollment(string suffix) =>
        new(
            new ProviderId("opencode-go"),
            QuotaAuthorizationKind.UserSuppliedKey,
            new QuotaSource("OpenCode Go usage", null, QuotaDeliveryMode.OnDemand),
            QuotaBindingMaterial.FromStableParts("opencode-go", suffix),
            planLabel: null);
}
