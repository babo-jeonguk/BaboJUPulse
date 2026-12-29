using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountOrderApplyPreviewTests
{
    [Fact]
    public async Task AccountOrderSaveFailureRestoresPreviewAndRetryPersistsNonAuthoritativeUnknownIds()
    {
        using var environment = await CreateEnvironmentAsync();
        var draft = environment.CreateDraft();
        Assert.Equal(
            [CoordinatorEnvironment.First, CoordinatorEnvironment.Second],
            draft.AccountOrderIds);
        var list = CreatePreviewList(environment, draft);
        var preview = new SettingsAccountOrderPreview(list, static () => false);
        preview.Show(draft.AccountOrderIds);
        AccountListPreviewSupport.AssertOrder(
            list,
            CoordinatorEnvironment.Second,
            CoordinatorEnvironment.First,
            CoordinatorEnvironment.Third);
        environment.AccountOrderPublished = list.ApplyAccountOrder;
        environment.Snapshot = CreateNonAuthoritativeSnapshot();
        environment.FailDisplayWrites();

        var failed = await environment.ApplyAsync(draft);
        Assert.Equal(failed.Announcement, preview.CompleteApply(failed, static () => true));

        await AssertFailedAttemptAsync(environment, draft, list, failed);

        environment.AllowDisplayWrites();
        var retry = await environment.ApplyAsync(draft);

        Assert.Equal(retry.Announcement, preview.CompleteApply(retry, static () => true));
        await AssertRetryAsync(environment, draft, list, retry);
    }

    private static Task<CoordinatorEnvironment> CreateEnvironmentAsync()
    {
        var savedDisplay = DisplayPreferences.Default with
        {
            AccountOrder =
            [
                CoordinatorEnvironment.Unknown,
                CoordinatorEnvironment.First,
                CoordinatorEnvironment.Second,
            ],
        };
        return CoordinatorEnvironment.CreateAsync(
            rawDisplayJson: DisplayPreferencesValidator.Serialize(savedDisplay));
    }

    private static AccountListViewModel CreatePreviewList(
        CoordinatorEnvironment environment,
        SettingsDraft draft)
    {
        var list = AccountListPreviewSupport.CreateList(
            CoordinatorEnvironment.First,
            CoordinatorEnvironment.Second,
            CoordinatorEnvironment.Third);
        list.ApplyAccountOrder(environment.AppliedDisplay.AccountOrder);
        Assert.Equal(
            [CoordinatorEnvironment.First, CoordinatorEnvironment.Second, CoordinatorEnvironment.Third],
            list.Items.Select(item => item.AccountId.Value));
        Assert.True(draft.MoveAccountUp(CoordinatorEnvironment.Second));
        return list;
    }

    private static AccountOrderSnapshot CreateNonAuthoritativeSnapshot() =>
        new(
            [
                new AccountOrderEntry(CoordinatorEnvironment.First, "Codex", "first", Enabled: true),
                new AccountOrderEntry(CoordinatorEnvironment.Second, "Codex", "second", Enabled: true),
                new AccountOrderEntry(CoordinatorEnvironment.Third, "Codex", "third", Enabled: true),
            ],
            IsAuthoritative: false);

    private static async Task AssertFailedAttemptAsync(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        AccountListViewModel list,
        SettingsApplyResult failed)
    {
        Assert.Equal(SettingsApplyOutcome.Failed, failed.Outcome);
        Assert.False(failed.AccountApplied);
        Assert.Equal(1, environment.SnapshotLoads);
        Assert.Equal(1, environment.DisplayWriteAttempts);
        Assert.Equal(0, environment.DisplayReplaceCount);
        Assert.Equal(0, environment.AppliedOrderCount);
        Assert.Equal(
            [CoordinatorEnvironment.First, CoordinatorEnvironment.Second, CoordinatorEnvironment.Third],
            list.Items.Select(item => item.AccountId.Value));
        Assert.Equal(
            [CoordinatorEnvironment.Second, CoordinatorEnvironment.First],
            draft.AccountOrderIds);
        Assert.True(draft.HasAccountSectionError);
        var persisted = await environment.LoadPersistedDisplayAsync();
        Assert.Equal(
            [CoordinatorEnvironment.Unknown, CoordinatorEnvironment.First, CoordinatorEnvironment.Second],
            persisted.Preferences.AccountOrder);
    }

    private static async Task AssertRetryAsync(
        CoordinatorEnvironment environment,
        SettingsDraft draft,
        AccountListViewModel list,
        SettingsApplyResult retry)
    {
        Assert.Equal(SettingsApplyOutcome.Applied, retry.Outcome);
        Assert.True(retry.AccountApplied);
        Assert.False(retry.NotificationApplied);
        Assert.False(retry.StartupApplied);
        Assert.Equal(2, environment.SnapshotLoads);
        Assert.Equal(["write", "replace"], environment.DisplayOperations);
        Assert.Equal(1, environment.DisplayReplaceCount);
        Assert.Equal(2, environment.DisplayWriteAttempts);
        var expectedOrder = new[]
        {
            CoordinatorEnvironment.Unknown,
            CoordinatorEnvironment.Second,
            CoordinatorEnvironment.First,
            CoordinatorEnvironment.Third,
        };
        var persisted = await environment.LoadPersistedDisplayAsync();
        Assert.Equal(expectedOrder, persisted.Preferences.AccountOrder);
        Assert.Equal(expectedOrder, environment.SingleAppliedOrder);
        Assert.Equal(
            [CoordinatorEnvironment.Second, CoordinatorEnvironment.First, CoordinatorEnvironment.Third],
            list.Items.Select(item => item.AccountId.Value));
        Assert.Equal(
            [CoordinatorEnvironment.Second, CoordinatorEnvironment.First, CoordinatorEnvironment.Third],
            draft.AccountOrderIds);
        Assert.False(list.HasAccountOrderPreview);
        Assert.False(draft.HasAccountSectionError);
        Assert.False(draft.IsAccountSectionPending);
        Assert.False(draft.IsDirty);
    }
}
