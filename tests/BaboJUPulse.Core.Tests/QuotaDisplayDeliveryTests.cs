using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaDisplayDeliveryTests
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ARejectedOrAutomaticRequestNeitherReadsNorChangesTheRow(bool admitted, bool isExplicitManual)
    {
        var display = new DisplayHarness();
        var row = display.AddRow(QuotaRefreshStatus.NotChecked, isExplicitManual);
        display.Reads.Clear();

        display.Delivery.PresentRowRefresh(row, admitted, DisplayHarness.Manual(row.AccountId, QuotaRefreshStatus.Refreshing));
        display.Delivery.PresentRowRefresh(row, admitted, explicitAdmission: null);

        Assert.Equal("Not checked", row.StatusText);
        Assert.Empty(display.Reads);
    }

    [Fact]
    public void AnAdmissionWithoutAStateFallsBackToOneCurrentRead()
    {
        var display = new DisplayHarness();
        var row = display.AddRow(QuotaRefreshStatus.NotChecked);
        display.Reads.Clear();

        display.Source.Remove(row.AccountId);
        display.Delivery.PresentRowRefresh(row, admitted: true, explicitAdmission: null);
        Assert.Equal("Not checked", row.StatusText);

        display.Source[row.AccountId] = DisplayHarness.Manual(row.AccountId, QuotaRefreshStatus.Refreshing);
        display.Delivery.PresentRowRefresh(row, admitted: true, explicitAdmission: null);
        Assert.Equal("Refreshing", row.StatusText);

        display.Source[row.AccountId] = null;
        display.Delivery.PresentRowRefresh(row, admitted: true, explicitAdmission: null);
        Assert.Empty(display.ViewModel.AccountList.Items);

        Assert.Equal([row.AccountId, row.AccountId, row.AccountId], display.Reads);
    }

    [Fact]
    public void AFailedClickReadIsNotKeptForTheNextTick()
    {
        var display = new DisplayHarness();
        var row = display.AddRow(QuotaRefreshStatus.NotChecked);
        display.Source.Remove(row.AccountId);

        display.Delivery.PresentRowRefresh(row, admitted: true, explicitAdmission: null);
        display.Hide(row.AccountId);
        display.Reads.Clear();
        display.Delivery.ReconcileVisible(publishVisible: null);

        Assert.Empty(display.Reads);
    }

    [Fact]
    public void AClickLeavesAnUnresolvedAccountPending()
    {
        var display = new DisplayHarness();
        var row = display.AddRow(QuotaRefreshStatus.NotChecked);
        display.Source.Remove(row.AccountId);
        display.Delivery.ReconcileDirty([row.AccountId]);

        display.Delivery.PresentRowRefresh(
            row,
            admitted: true,
            DisplayHarness.Manual(row.AccountId, QuotaRefreshStatus.Refreshing));
        Assert.Equal("Refreshing", row.StatusText);

        display.Hide(row.AccountId);
        display.Reads.Clear();
        display.Delivery.ReconcileVisible(publishVisible: null);
        Assert.Equal([row.AccountId], display.Reads);
    }

    [Fact]
    public void AnAdmissionOvertakenByAReplacementOrARemovalIsCorrectedByTheNextDrain()
    {
        var display = new DisplayHarness();
        var row = display.AddRow(QuotaRefreshStatus.NotChecked);
        var admission = DisplayHarness.Manual(row.AccountId, QuotaRefreshStatus.Refreshing);

        display.Source[row.AccountId] = DisplayHarness.Manual(row.AccountId, QuotaRefreshStatus.NotChecked);
        display.Delivery.PresentRowRefresh(row, admitted: true, admission);
        Assert.Equal("Refreshing", row.StatusText);
        display.Delivery.ReconcileDirty([row.AccountId]);
        Assert.Equal("Not checked", row.StatusText);

        display.Source[row.AccountId] = null;
        display.Delivery.PresentRowRefresh(row, admitted: true, admission);
        Assert.Equal("Refreshing", row.StatusText);
        display.Delivery.ReconcileDirty([row.AccountId]);
        Assert.Empty(display.ViewModel.AccountList.Items);
    }

    [Fact]
    public void ATickVisitsVisibleRowsInOrderThenPendingAccountsAndPublishesOnlyVisibleStates()
    {
        var display = new DisplayHarness();
        var ready = display.AddRow(QuotaRefreshStatus.NotChecked);
        var disabled = display.AddRow(QuotaRefreshStatus.NotChecked);
        var unresolved = display.AddRow(QuotaRefreshStatus.NotChecked);
        var removed = display.AddRow(QuotaRefreshStatus.NotChecked);
        var pending = QuotaAccountId.New();
        display.Source.Remove(unresolved.AccountId);
        display.Delivery.ReconcileDirty([pending, unresolved.AccountId]);
        display.Source[ready.AccountId] = DisplayHarness.Manual(ready.AccountId, QuotaRefreshStatus.Ready);
        display.Source[disabled.AccountId] =
            DisplayHarness.Manual(disabled.AccountId, QuotaRefreshStatus.NotChecked) with { IsEnabled = false };
        display.Source[removed.AccountId] = null;
        display.Source[pending] = DisplayHarness.Manual(pending, QuotaRefreshStatus.Ready);
        display.Reads.Clear();
        var published = new List<(QuotaAccountId Id, string RowStatus, int ReadsSoFar)>();

        display.Delivery.ReconcileVisible((id, state) =>
        {
            Assert.Same(display.Source[id], state);
            published.Add((id, display.Row(id).StatusText, display.Reads.Count));
        });

        Assert.Equal(
            [ready.AccountId, disabled.AccountId, unresolved.AccountId, removed.AccountId, pending],
            display.Reads);
        Assert.Equal(
            [(ready.AccountId, "Current (unverified)", 1), (disabled.AccountId, "Disabled", 2)],
            published);
        Assert.Equal(
            [ready.AccountId, disabled.AccountId, unresolved.AccountId, pending],
            display.ViewModel.AccountList.Items.Select(item => item.AccountId));
    }

    [Fact]
    public void APendingAccountThatTurnsOutToBeAbsentIsNotReadAgain()
    {
        var display = new DisplayHarness();
        var pending = QuotaAccountId.New();
        display.Delivery.ReconcileDirty([pending]);
        display.Source[pending] = null;

        display.Delivery.ReconcileVisible(publishVisible: null);
        display.Delivery.ReconcileVisible(publishVisible: null);

        Assert.Equal([pending, pending], display.Reads);
        Assert.Empty(display.ViewModel.AccountList.Items);
    }

    [Fact]
    public void StoppingEndsReconciliationButNotAnAdmittedClick()
    {
        var display = new DisplayHarness();
        var row = display.AddRow(QuotaRefreshStatus.NotChecked);
        display.Source[row.AccountId] = DisplayHarness.Manual(row.AccountId, QuotaRefreshStatus.Ready);
        display.Reads.Clear();

        display.Delivery.StopReconciliation();
        display.Delivery.StopReconciliation();
        display.Delivery.ReconcileDirty([row.AccountId]);
        display.Delivery.ReconcileVisible((_, _) => Assert.Fail("A stopped display must not publish."));

        Assert.Empty(display.Reads);
        Assert.Equal("Not checked", row.StatusText);

        display.Delivery.PresentRowRefresh(
            row,
            admitted: true,
            DisplayHarness.Manual(row.AccountId, QuotaRefreshStatus.Refreshing));
        Assert.Equal("Refreshing", row.StatusText);
    }
}
