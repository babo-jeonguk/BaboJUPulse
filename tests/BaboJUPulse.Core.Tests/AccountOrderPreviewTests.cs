using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountOrderPreviewTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PreviewReordersItemsWithoutChangingSavedOrderAndPreservesSelection()
    {
        var first = Account("00000000-0000-0000-0000-000000000001", "first");
        var second = Account("00000000-0000-0000-0000-000000000002", "second");
        var third = Account("00000000-0000-0000-0000-000000000003", "third");
        var list = CreateList(first, second, third);
        list.ApplyAccountOrder([first.Value, second.Value, third.Value]);
        var selected = list.Items.Single(item => item.AccountId == second);
        var firstItem = list.Items.Single(item => item.AccountId == first);
        list.SelectedAccount = selected;

        list.PreviewAccountOrder([third.Value, second.Value, first.Value]);

        Assert.True(list.HasAccountOrderPreview);
        Assert.Equal(
            [third.Value, second.Value, first.Value],
            list.Items.Select(item => item.AccountId.Value));
        Assert.Equal(first.Value, list.AccountOrder[0]);
        Assert.Same(selected, list.SelectedAccount);
        Assert.Same(firstItem, list.Items.Single(item => item.AccountId == first));

        list.ClearAccountOrderPreview();

        Assert.False(list.HasAccountOrderPreview);
        Assert.Equal(
            [first.Value, second.Value, third.Value],
            list.Items.Select(item => item.AccountId.Value));
        Assert.Same(selected, list.SelectedAccount);
    }

    [Fact]
    public void CommittingANewOrderReplacesTheSavedBaselineAndClearsPreview()
    {
        var first = Account("00000000-0000-0000-0000-000000000001", "first");
        var second = Account("00000000-0000-0000-0000-000000000002", "second");
        var third = Account("00000000-0000-0000-0000-000000000003", "third");
        var list = CreateList(first, second, third);
        list.ApplyAccountOrder([first.Value, second.Value, third.Value]);
        list.PreviewAccountOrder([second.Value, third.Value, first.Value]);

        list.ApplyAccountOrder([second.Value, third.Value, first.Value]);

        Assert.False(list.HasAccountOrderPreview);
        Assert.Equal(
            [second.Value, third.Value, first.Value],
            list.Items.Select(item => item.AccountId.Value));
        Assert.Equal(
            [second.Value, third.Value, first.Value],
            list.AccountOrder);
    }

    [Fact]
    public void ApplyingAnEmptyOrderClearsPreviewAndRestoresTheConcreteEmptyBaseline()
    {
        var first = Account("00000000-0000-0000-0000-000000000001", "first");
        var second = Account("00000000-0000-0000-0000-000000000002", "second");
        var third = Account("00000000-0000-0000-0000-000000000003", "third");
        var list = CreateList(first, second, third);
        Assert.Empty(list.AccountOrder);
        list.PreviewAccountOrder([third.Value, second.Value, first.Value]);
        Assert.Equal(
            [third.Value, second.Value, first.Value],
            list.Items.Select(item => item.AccountId.Value));

        list.ApplyAccountOrder([]);

        Assert.False(list.HasAccountOrderPreview);
        Assert.Equal(
            [first.Value, second.Value, third.Value],
            list.Items.Select(item => item.AccountId.Value));
    }

    [Fact]
    public void ClearingPreviewRestoresEmptyBaselineAndKeepsNewcomers()
    {
        var first = Account("00000000-0000-0000-0000-000000000001", "first");
        var second = Account("00000000-0000-0000-0000-000000000002", "second");
        var newcomer = Account("00000000-0000-0000-0000-000000000003", "newcomer");
        var list = CreateList(first, second);
        list.PreviewAccountOrder([second.Value, first.Value]);
        list.Update(newcomer, State(newcomer, "newcomer"), isEnabled: true);

        list.ClearAccountOrderPreview();

        Assert.Equal(
            [first.Value, second.Value, newcomer.Value],
            list.Items.Select(item => item.AccountId.Value));
    }

    [Fact]
    public void NewcomersAppearInPreviewOrderWhilePreviewIsActive()
    {
        var first = Account("00000000-0000-0000-0000-000000000001", "first");
        var second = Account("00000000-0000-0000-0000-000000000002", "second");
        var newcomer = Account("00000000-0000-0000-0000-000000000003", "newcomer");
        var list = CreateList(first, second);
        list.ApplyAccountOrder([second.Value, first.Value]);
        list.PreviewAccountOrder([first.Value, second.Value]);

        list.Update(newcomer, State(newcomer, "newcomer"), isEnabled: true);

        Assert.Equal(
            [first.Value, second.Value, newcomer.Value],
            list.Items.Select(item => item.AccountId.Value));
    }

    [Fact]
    public void PreviewingAnEmptyOrderRestoresTheConcreteBaselineAndClearingRestoresSavedOrder()
    {
        var first = Account("00000000-0000-0000-0000-000000000001", "first");
        var second = Account("00000000-0000-0000-0000-000000000002", "second");
        var third = Account("00000000-0000-0000-0000-000000000003", "third");
        var list = CreateList(first, second, third);
        list.ApplyAccountOrder([second.Value, first.Value, third.Value]);
        list.PreviewAccountOrder([third.Value, first.Value]);
        Assert.Equal(
            [third.Value, first.Value, second.Value],
            list.Items.Select(item => item.AccountId.Value));

        list.PreviewAccountOrder([]);

        Assert.True(list.HasAccountOrderPreview);
        Assert.Equal(
            [second.Value, first.Value, third.Value],
            list.Items.Select(item => item.AccountId.Value));

        list.ClearAccountOrderPreview();

        Assert.False(list.HasAccountOrderPreview);
        Assert.Equal(
            [second.Value, first.Value, third.Value],
            list.Items.Select(item => item.AccountId.Value));
        Assert.Equal([second.Value, first.Value, third.Value], list.AccountOrder);
    }

    [Fact]
    public void ClearingPreviewRestoresSavedOrderAndSelection()
    {
        var first = Account("00000000-0000-0000-0000-000000000001", "first");
        var second = Account("00000000-0000-0000-0000-000000000002", "second");
        var list = CreateList(first, second);
        list.ApplyAccountOrder([second.Value, first.Value]);
        list.SelectedAccount = list.Items.Single(item => item.AccountId == first);
        list.PreviewAccountOrder([first.Value, second.Value]);

        list.ClearAccountOrderPreview();

        Assert.Equal(
            [second.Value, first.Value],
            list.Items.Select(item => item.AccountId.Value));
        Assert.Equal(first.Value, list.SelectedAccountId);
    }

    private static QuotaAccountId Account(string id, string alias) =>
        new(Guid.Parse(id));

    private static AccountListViewModel CreateList(params QuotaAccountId[] accountIds)
    {
        var list = TestProviders.List(Start);
        foreach (var accountId in accountIds)
        {
            list.Update(accountId, State(accountId, accountId.Value.ToString("N")[..6]), isEnabled: true);
        }

        return list;
    }

    private static QuotaAccountState State(QuotaAccountId accountId, string alias) =>
        new()
        {
            Account = new QuotaAccount(
                accountId,
                new ProviderId("codex"),
                alias,
                QuotaAuthorizationKind.DelegatedProviderLogin),
            Status = QuotaRefreshStatus.Ready,
            CanRequestManualRefresh = true,
        };
}
