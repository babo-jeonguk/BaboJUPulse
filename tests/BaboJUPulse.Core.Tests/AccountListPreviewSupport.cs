using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.Settings;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

internal static class AccountListPreviewSupport
{
    internal static AccountListViewModel CreateList(params Guid[] accountIds)
    {
        var list = TestProviders.List();
        AddAccounts(list, accountIds);
        return list;
    }

    internal static TrayPopupViewModel CreatePopup(params Guid[] accountIds)
    {
        var popup = TestProviders.Popup(TimeProvider.System, TimeSpan.FromSeconds(3));
        AddAccounts(popup.AccountList, accountIds);
        return popup;
    }

    private static void AddAccounts(AccountListViewModel list, Guid[] accountIds)
    {
        foreach (var accountId in accountIds)
        {
            var id = new QuotaAccountId(accountId);
            list.Update(
                id,
                new QuotaAccountState
                {
                    Account = new QuotaAccount(
                        id,
                        new ProviderId("codex"),
                        "account",
                        QuotaAuthorizationKind.DelegatedProviderLogin),
                    Status = QuotaRefreshStatus.Ready,
                    CanRequestManualRefresh = true,
                },
                isEnabled: true);
        }
    }

    internal static void AssertOrder(AccountListViewModel list, params Guid[] expected) =>
        Assert.Equal(expected, list.Items.Select(item => item.AccountId.Value));
}

/// <summary>
/// A popup list with a saved order and one dialog's staged order, wired to the real Apply.
/// </summary>
internal sealed class StagedAccountOrder
{
    private readonly AccountListViewModel _list;
    private readonly SettingsAccountOrderPreview _preview;

    internal StagedAccountOrder(CoordinatorEnvironment environment, SettingsDraft draft)
    {
        _list = AccountListPreviewSupport.CreateList(
            CoordinatorEnvironment.First,
            CoordinatorEnvironment.Second,
            CoordinatorEnvironment.Third);
        _list.ApplyAccountOrder(
            [CoordinatorEnvironment.First, CoordinatorEnvironment.Second, CoordinatorEnvironment.Third]);
        environment.AccountOrderPublished = _list.ApplyAccountOrder;
        _preview = new SettingsAccountOrderPreview(_list, static () => false);
        _preview.Show(draft.AccountOrderIds);
    }

    internal bool IsPreviewed => _list.HasAccountOrderPreview;

    internal void Stage(params Guid[] accountOrder) => _preview.Show(accountOrder);

    internal string? Complete(SettingsApplyResult result, bool isCurrentDialog = true) =>
        _preview.CompleteApply(result, () => isCurrentDialog);

    internal void EndDialog() => _preview.EndDialog(forShutdown: false);

    internal void AssertOrder(bool isPreviewed, params Guid[] expected)
    {
        Assert.Equal(isPreviewed, IsPreviewed);
        AccountListPreviewSupport.AssertOrder(_list, expected);
    }
}
