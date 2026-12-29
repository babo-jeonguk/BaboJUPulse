using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;

namespace BaboJUPulse.Core.Tests;

public sealed class SettingsAccountOrderPreviewTests
{
    private static readonly Guid First = CoordinatorEnvironment.First;
    private static readonly Guid Second = CoordinatorEnvironment.Second;
    private static readonly Guid Third = CoordinatorEnvironment.Third;

    [Theory]
    [InlineData(SettingsApplyOutcome.NoChanges, false, "No changes to apply.")]
    [InlineData(SettingsApplyOutcome.Declined, false, "Declined.")]
    [InlineData(SettingsApplyOutcome.Failed, false, "Failed.")]
    [InlineData(SettingsApplyOutcome.Applied, false, "Applied another section.")]
    [InlineData(SettingsApplyOutcome.Partial, false, "Applied another section.")]
    [InlineData(SettingsApplyOutcome.Canceled, false, null)]
    [InlineData(SettingsApplyOutcome.Partial, true, "Applied the order.")]
    [InlineData(SettingsApplyOutcome.Canceled, true, null)]
    public void AReturnedResultRestoresTheSavedOrderOnlyWithoutAccountAcceptance(
        SettingsApplyOutcome outcome,
        bool accountApplied,
        string? announcement)
    {
        var list = CreateSavedList();
        var preview = new SettingsAccountOrderPreview(list, static () => false);
        preview.Show([Third, Second, First]);

        var announced = preview.CompleteApply(
            new SettingsApplyResult(outcome, accountApplied, false, false, announcement),
            static () => true);

        Assert.Equal(announcement, announced);
        Assert.Equal(accountApplied, list.HasAccountOrderPreview);
        AccountListPreviewSupport.AssertOrder(
            list,
            accountApplied ? [Third, Second, First] : [First, Second, Third]);
    }

    [Fact]
    public void StoppingLeavesTheCleanupToTheShutdownClose()
    {
        var stopping = false;
        var list = CreateSavedList();
        var preview = new SettingsAccountOrderPreview(list, () => stopping);
        preview.Show([Third, Second, First]);
        stopping = true;

        preview.Show([Second, First, Third]);
        Assert.Null(preview.CompleteApply(FailedResult(), static () => true));
        preview.EndDialog(forShutdown: false);
        AccountListPreviewSupport.AssertOrder(list, Third, Second, First);

        preview.EndDialog(forShutdown: true);
        preview.EndDialog(forShutdown: true);
        Assert.False(list.HasAccountOrderPreview);
        AccountListPreviewSupport.AssertOrder(list, First, Second, Third);
    }

    [Fact]
    public void EndingTheDialogRestoresTheConcreteOrderWhenNothingIsSaved()
    {
        var list = AccountListPreviewSupport.CreateList(Second, First);
        var preview = new SettingsAccountOrderPreview(list, static () => false);
        var original = list.Items.Select(item => item.AccountId.Value).ToArray();
        preview.Show([.. original.Reverse()]);

        preview.EndDialog(forShutdown: false);

        Assert.False(list.HasAccountOrderPreview);
        AccountListPreviewSupport.AssertOrder(list, original);
    }

    [Fact]
    public async Task AClosedDialogsFailureLeavesTheNextDialogsPreview()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        environment.FailDisplayWrites();
        var (order, result) = await ApplyAcrossDialogsAsync(environment);

        Assert.False(result.AccountApplied);
        Assert.Null(order.Complete(result, isCurrentDialog: false));
        order.AssertOrder(isPreviewed: true, Third, Second, First);
    }

    [Fact]
    public async Task AClosedDialogsAcceptedOrderStillBecomesTheBaseline()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var (order, result) = await ApplyAcrossDialogsAsync(environment);

        Assert.True(result.AccountApplied);
        Assert.Null(order.Complete(result, isCurrentDialog: false));
        order.AssertOrder(isPreviewed: false, Second, First, Third);
    }

    [Fact]
    public async Task ACanceledSnapshotReturnsAResultThatRestoresTheSavedOrder()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageAll(environment);
        var order = new StagedAccountOrder(environment, draft);
        using var cancellation = new CancellationTokenSource();
        environment.BlockSnapshotLoads();

        var apply = environment.ApplyAsync(draft, cancellation.Token);
        await environment.SnapshotLoadEntered;
        await cancellation.CancelAsync();
        var result = await apply;

        Assert.Equal(SettingsApplyOutcome.Canceled, result.Outcome);
        Assert.Null(order.Complete(result));
        order.AssertOrder(isPreviewed: false, First, Second, Third);
    }

    [Fact]
    public async Task AFaultWhilePublishingIsNotTreatedAsAFailedAttempt()
    {
        using var environment = await CoordinatorEnvironment.CreateAsync();
        var draft = CoordinatorStaging.StageAll(environment);
        var order = new StagedAccountOrder(environment, draft);
        environment.AccountOrderPublished = static _ =>
            throw new InvalidOperationException("Injected publication failure.");

        await Assert.ThrowsAsync<InvalidOperationException>(() => environment.ApplyAsync(draft));

        Assert.False(draft.IsAccountSectionPending);
        Assert.True(order.IsPreviewed);
        Assert.Equal(0, environment.NotificationWriteAttempts);

        var next = await environment.ApplyAsync(draft);
        Assert.True(next.NotificationApplied);
        Assert.False(next.AccountApplied);
    }

    private static AccountListViewModel CreateSavedList()
    {
        var list = AccountListPreviewSupport.CreateList(First, Second, Third);
        list.ApplyAccountOrder([First, Second, Third]);
        return list;
    }

    /// <summary>
    /// The first dialog ends while its Apply still waits for the account snapshot, and the
    /// next dialog stages another order before that Apply continues.
    /// </summary>
    private static async Task<(StagedAccountOrder Order, SettingsApplyResult Result)> ApplyAcrossDialogsAsync(
        CoordinatorEnvironment environment)
    {
        var draft = environment.CreateDraft();
        Assert.True(draft.MoveAccountUp(Second));
        var order = new StagedAccountOrder(environment, draft);
        environment.BlockSnapshotLoads();

        var apply = environment.ApplyAsync(draft);
        await environment.SnapshotLoadEntered;
        order.EndDialog();
        order.AssertOrder(isPreviewed: false, First, Second, Third);
        order.Stage(Third, Second, First);
        environment.ReleaseSnapshotLoad();

        return (order, await apply);
    }

    private static SettingsApplyResult FailedResult() =>
        new(SettingsApplyOutcome.Failed, false, false, false, "Failed.");
}
