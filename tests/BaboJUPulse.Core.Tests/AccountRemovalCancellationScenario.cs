using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal sealed record CanceledRemovalResult(
    bool CleanupThrew,
    int AccountsAfterFailure,
    int KeysAfterFailure,
    bool SecondAccountPresentAfterFailure,
    bool RetrySucceeded,
    int AccountsAfterRetry,
    bool SecondAccountPresentAfterRetry,
    int KeysAfterRetry);

internal sealed record RemovalSnapshot(int AccountCount, int KeyCount, bool SecondAccountPresent);

internal sealed record CanceledCommitResult(
    Exception? Cancellation,
    bool RecordAfterCancellation,
    int KeysAfterCancellation,
    bool RetrySucceeded,
    bool RecordAfterRetry);

internal sealed record NewerBindingRollbackResult(
    bool CleanupIncomplete,
    Guid? NewerBindingKeyId,
    string? NewerBindingFingerprint,
    Guid? PersistedBindingKeyId,
    string? PersistedBindingFingerprint);

internal static class AccountRemovalCancellationScenario
{
    internal static async Task<CanceledRemovalResult> RunCanceledLocalCleanupAsync()
    {
        using var context = new AccountBindingTestContext();
        var fixture = await AccountRemovalCancellationFixture.CreateAsync(context);
        var workflow = new AccountBindingWorkflow(
            context.Store,
            context.Binding,
            context.Activation,
            new AccountLocalState(
                (_, _, _) => throw new OperationCanceledException("Injected capture cleanup cancellation.")));

        var cleanupThrew = await TryRemoveWithCanceledLocalCleanupAsync(workflow, fixture.First);
        var afterFailure = await SnapshotAsync(context, fixture.Second);
        var retry = await context.Workflow.RemoveAsync(fixture.First, CancellationToken.None);
        var afterRetry = await SnapshotAsync(context, fixture.Second);
        return new CanceledRemovalResult(
            cleanupThrew,
            afterFailure.AccountCount,
            afterFailure.KeyCount,
            afterFailure.SecondAccountPresent,
            retry.IsSuccess,
            afterRetry.AccountCount,
            afterRetry.SecondAccountPresent,
            afterRetry.KeyCount);
    }

    private static async Task<bool> TryRemoveWithCanceledLocalCleanupAsync(
        AccountBindingWorkflow workflow,
        AccountConfiguration configuration)
    {
        try
        {
            _ = await workflow.RemoveAsync(configuration, CancellationToken.None);
            return false;
        }
        catch (AccountCleanupException)
        {
            return true;
        }
    }

    private static async Task<RemovalSnapshot> SnapshotAsync(
        AccountBindingTestContext context,
        AccountConfiguration expectedSecond)
    {
        var load = await context.Store.LoadAsync(CancellationToken.None);
        return new RemovalSnapshot(
            load.Accounts.Count,
            context.Keys.Count,
            load.Accounts.Any(account => account.AccountId == expectedSecond.AccountId));
    }

    internal static async Task<CanceledCommitResult> RunAlreadyCanceledTokenAsync()
    {
        using var context = new AccountBindingTestContext();
        var configuration = await AccountRemovalCancellationFixture.BindAsync(context, "fake");
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        Exception? observed = null;
        try
        {
            _ = await context.Workflow.RemoveAsync(configuration, cancellation.Token);
        }
        catch (OperationCanceledException exception)
        {
            observed = exception;
        }

        var afterCancellation = await context.Store.LoadAsync(CancellationToken.None);
        var retry = await context.Workflow.RemoveAsync(configuration, CancellationToken.None);
        var afterRetry = await context.Store.LoadAsync(CancellationToken.None);
        return new CanceledCommitResult(
            observed,
            afterCancellation.Configuration is not null,
            context.Keys.Count,
            retry.IsSuccess,
            afterRetry.Configuration is not null);
    }

    internal static async Task<NewerBindingRollbackResult> RunNewerBindingRollbackAsync()
    {
        using var context = new AccountBindingTestContext();
        var previous = await AccountRemovalCancellationFixture.BindAsync(context, "fake");
        var activation = new NewerBindingActivation(context.Store);
        var workflow = new AccountBindingWorkflow(context.Store, context.Binding, activation);

        var result = await workflow.RebindAsync(
            previous,
            AccountBindingTestContext.Input,
            AccountBindingTestContext.Enrollment("two"),
            CancellationToken.None);
        var persisted = await context.Store.LoadAsync(CancellationToken.None);
        return new NewerBindingRollbackResult(
            result.IsCleanupIncomplete,
            activation.Newer?.BindingKeyId,
            activation.Newer?.BindingFingerprint,
            persisted.Configuration?.BindingKeyId,
            persisted.Configuration?.BindingFingerprint);
    }

}

internal sealed record AccountRemovalCancellationFixture(
    AccountConfiguration First,
    AccountConfiguration Second)
{
    internal static async Task<AccountRemovalCancellationFixture> CreateAsync(
        AccountBindingTestContext context)
    {
        var first = await BindAsync(context, "fake");
        var second = await BindAsync(context, "other");
        return new AccountRemovalCancellationFixture(first, second);
    }

    internal static async Task<AccountConfiguration> BindAsync(
        AccountBindingTestContext context,
        string providerId)
    {
        var result = await context.Workflow.BindNewAsync(
            AccountBindingTestContext.Input,
            CreateEnrollment(providerId),
            CancellationToken.None);
        Assert.True(result.IsSuccess);

        var load = await context.Store.LoadAsync(CancellationToken.None);
        return load.Accounts.Single(account => account.ProviderId == providerId);
    }

    private static QuotaEnrollment CreateEnrollment(string providerId) =>
        providerId == "fake"
            ? AccountBindingTestContext.Enrollment("one")
            : new QuotaEnrollment(
                new ProviderId(providerId),
                QuotaAuthorizationKind.DelegatedProviderLogin,
                new QuotaSource("Other provider", "test", QuotaDeliveryMode.OnDemand),
                QuotaBindingMaterial.FromStableParts(providerId, "other-account"),
                "Other plan");
}

internal sealed class NewerBindingActivation : IAccountActivation
{
    private readonly LocalAccountStore _store;

    internal NewerBindingActivation(LocalAccountStore store)
    {
        _store = store;
    }

    internal AccountConfiguration? Newer { get; private set; }

    public async Task<QuotaActivationOutcome> ActivateAsync(
        AccountConfiguration configuration,
        byte[] key,
        CancellationToken cancellationToken)
    {
        _ = key;
        var load = await _store.LoadAsync(cancellationToken);
        var current = load.Accounts.Single(
            account => account.AccountId == configuration.AccountId);
        Newer = current with
        {
            BindingKeyId = Guid.NewGuid(),
            BindingFingerprint = "CCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCC=",
        };
        Assert.True((await _store.UpdateAsync(current, Newer, cancellationToken)).IsSuccess);
        return QuotaActivationOutcome.Deferred;
    }
}
