using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

/// <summary>What one tick does to rows whose quota windows reach their reset time.</summary>
public sealed class QuotaDisplayTickTests
{
    [Fact]
    public void ATickShowsAFoundStateWithoutExpiringTheOldOneFirst()
    {
        var display = new DisplayHarness();
        var row = display.AddWindowRow(used: 68m);
        display.ReplaceWindow(row, used: 25m);
        display.Time.Advance(TimeSpan.FromHours(1));
        var shown = new List<string>();
        row.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AccountListItemViewModel.PrimaryPercentText))
            {
                shown.Add(row.PrimaryPercentText);
            }
        };

        display.Delivery.ReconcileVisible();

        Assert.Equal(["25%"], shown);
    }

    [Fact]
    public void AnUnresolvedRowExpiresOnTheTickButNotOnADrain()
    {
        var display = new DisplayHarness();
        var row = display.AddWindowRow(used: 68m);
        display.Source.Remove(row.AccountId);
        display.Time.Advance(TimeSpan.FromHours(1));

        display.Delivery.ReconcileDirty([row.AccountId]);
        Assert.Equal("68%", row.PrimaryPercentText);

        display.Delivery.ReconcileVisible();
        Assert.Equal("Expired", row.PrimaryPercentText);
        Assert.False(row.ShowTwinMeters);
        Assert.Same(row, Assert.Single(display.ViewModel.AccountList.Items));
    }

    [Fact]
    public void AnUnresolvedTickAgesOnlyWhatTheRowShowsAndIsRetriedWithoutTheRow()
    {
        var display = new DisplayHarness();
        var row = display.AddWindowRow(used: 68m);
        display.ViewModel.UpdateQuota(row.AccountId, display.Source[row.AccountId], isEnabled: false);
        display.ViewModel.ShowQuotaUnavailable("The saved account collection needs recovery.");
        display.ReplaceWindow(row, used: 25m);
        display.Unresolved.Add(row.AccountId);
        display.Time.Advance(TimeSpan.FromHours(1));

        display.Delivery.ReconcileVisible();

        Assert.Same(row, Assert.Single(display.ViewModel.AccountList.Items));
        Assert.Equal("Expired", row.PrimaryPercentText);
        Assert.Equal("Disabled", row.StatusText);
        Assert.False(row.CanRefresh);
        Assert.Null(display.ViewModel.AccountList.SelectedAccount);
        Assert.True(display.ViewModel.HasAccountCollectionNotice);

        display.Hide(row.AccountId);
        display.Unresolved.Clear();
        display.Reads.Clear();
        display.Delivery.ReconcileVisible();

        Assert.Equal([row.AccountId], display.Reads);
        Assert.Equal("25%", display.Row(row.AccountId).PrimaryPercentText);
    }

    [Fact]
    public void ATickKeepsItsRowsAndOrderWhenTheListChangesDuringIt()
    {
        var display = new DisplayHarness();
        var first = display.AddWindowRow(used: 68m);
        var second = display.AddWindowRow(used: 68m);
        var third = display.AddWindowRow(used: 68m);
        var added = QuotaAccountId.New();
        display.ReplaceWindow(first, used: 25m);
        display.Reads.Clear();
        first.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AccountListItemViewModel.PrimaryPercentText))
            {
                display.ReplaceWindow(second, used: 25m);
                display.ViewModel.UpdateQuota(
                    added, DisplayHarness.Manual(added, QuotaRefreshStatus.Ready), isEnabled: true);
                display.ViewModel.AccountList.ApplyAccountOrder(
                    [added.Value, third.AccountId.Value, second.AccountId.Value, first.AccountId.Value]);
            }
        };

        display.Delivery.ReconcileVisible();

        Assert.Equal([first.AccountId, second.AccountId, third.AccountId], display.Reads);
        Assert.Equal("25%", second.PrimaryPercentText);
        Assert.Equal(
            [added, third.AccountId, second.AccountId, first.AccountId],
            display.ViewModel.AccountList.Items.Select(item => item.AccountId));
    }

    [Theory]
    [InlineData(QuotaRefreshStatus.BindingUnavailable, true)]
    [InlineData(QuotaRefreshStatus.Ready, false)]
    [InlineData(null, false)]
    public void RemovingTheSelectedRowLetsItsSuccessorDecideTheNotice(
        QuotaRefreshStatus? successorStatus,
        bool stays)
    {
        var display = new DisplayHarness();
        var selected = display.AddRow(QuotaRefreshStatus.AuthRequired);
        var successor = successorStatus is { } status ? display.AddRow(status) : null;
        display.ViewModel.ShowQuotaNotice("The account was updated.");
        display.Source[selected.AccountId] = null;

        display.Delivery.ReconcileVisible();

        Assert.Same(successor, display.ViewModel.AccountList.SelectedAccount);
        Assert.Equal(stays, display.ViewModel.HasQuotaNotice);
    }

    [Fact]
    public void AStoppedDisplayNeitherAgesARowNorClearsTheNotice()
    {
        var display = new DisplayHarness();
        var row = display.AddWindowRow(used: 68m);
        display.ViewModel.ShowQuotaNotice("The account was updated.");
        display.Source.Remove(row.AccountId);
        display.Time.Advance(TimeSpan.FromHours(1));
        display.Reads.Clear();

        display.Delivery.StopReconciliation();
        display.Delivery.ReconcileVisible();

        Assert.Empty(display.Reads);
        Assert.Equal("68%", row.PrimaryPercentText);
        Assert.True(display.ViewModel.HasQuotaNotice);
    }

    [Fact]
    public void ARowRemovedDuringItsUnresolvedReadStaysRemoved()
    {
        var display = new DisplayHarness();
        var kept = display.AddWindowRow(used: 68m);
        var removed = display.AddWindowRow(used: 68m);
        display.Source.Remove(removed.AccountId);
        display.OnRead = id =>
        {
            if (id == removed.AccountId)
            {
                display.Hide(id);
            }
        };

        display.Delivery.ReconcileVisible();

        Assert.Same(kept, Assert.Single(display.ViewModel.AccountList.Items));
    }

    [Fact]
    public void AFailedReadEndsTheTickWithoutAgeingTheLaterRows()
    {
        var display = new DisplayHarness();
        var first = display.AddWindowRow(used: 68m);
        var second = display.AddWindowRow(used: 68m);
        var last = display.AddWindowRow(used: 68m);
        display.ReplaceWindow(first, used: 25m);
        display.ReplaceWindow(second, used: 25m);
        display.Source.Remove(last.AccountId);
        display.Time.Advance(TimeSpan.FromHours(1));
        display.Reads.Clear();
        display.OnRead = id =>
        {
            if (id == second.AccountId)
            {
                throw new InvalidOperationException("Synthetic failure.");
            }
        };

        Assert.Throws<InvalidOperationException>(display.Delivery.ReconcileVisible);

        Assert.Equal([first.AccountId, second.AccountId], display.Reads);
        Assert.Equal("25%", first.PrimaryPercentText);
        Assert.Equal("68%", second.PrimaryPercentText);
        Assert.Equal("68%", last.PrimaryPercentText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoppingDuringAReadDropsItsResultAndTheRestOfTheTick(bool isResolved)
    {
        var display = new DisplayHarness();
        var row = display.AddWindowRow(used: 68m);
        var unvisited = display.AddWindowRow(used: 68m);
        if (isResolved)
        {
            display.ReplaceWindow(row, used: 25m);
        }
        else
        {
            display.Source.Remove(row.AccountId);
        }

        display.Time.Advance(TimeSpan.FromHours(1));
        display.Reads.Clear();
        display.OnRead = _ => display.Delivery.StopReconciliation();

        display.Delivery.ReconcileVisible();
        display.Delivery.ReconcileVisible();

        Assert.Equal([row.AccountId], display.Reads);
        Assert.Equal("68%", row.PrimaryPercentText);
        Assert.Equal("68%", unvisited.PrimaryPercentText);
    }
}
