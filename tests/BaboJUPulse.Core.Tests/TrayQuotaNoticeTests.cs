using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;
using static BaboJUPulse.Core.Tests.QuotaPresentationFixtures;

namespace BaboJUPulse.Core.Tests;

public sealed class TrayQuotaNoticeTests
{
    private const string Notice = "The account was updated.";

    [Theory]
    [InlineData(QuotaRefreshStatus.Waiting, false)]
    [InlineData(QuotaRefreshStatus.NotChecked, false)]
    [InlineData(QuotaRefreshStatus.Refreshing, false)]
    [InlineData(QuotaRefreshStatus.Ready, false)]
    [InlineData(QuotaRefreshStatus.WaitingForData, true)]
    [InlineData(QuotaRefreshStatus.BindingUnavailable, true)]
    [InlineData(QuotaRefreshStatus.AuthRequired, true)]
    [InlineData(QuotaRefreshStatus.TransientFailure, true)]
    public void WithoutAnObservationTheSelectedStatusDecidesWhetherTheNoticeStays(
        QuotaRefreshStatus status,
        bool stays)
    {
        var viewModel = CreateViewModel();
        var state = Publish(viewModel, State(status));

        viewModel.ShowQuotaNotice(Notice);
        AssertNotice(viewModel, stays: true);
        TickWithoutCurrentState(viewModel);
        AssertNotice(viewModel, stays);

        viewModel.ShowQuotaNotice(Notice);
        Publish(viewModel, state);
        AssertNotice(viewModel, stays);
    }

    [Fact]
    public void AnyObservationOfTheSelectedAccountClearsTheNotice()
    {
        var viewModel = CreateViewModel();
        Publish(viewModel, State(
            QuotaRefreshStatus.TransientFailure,
            isStale: true,
            failure: new QuotaReadFailure(QuotaFailureKind.Transient),
            observation: Observation(QuotaAuthorizationKind.DelegatedProviderLogin, bankedResets: null)));

        viewModel.ShowQuotaNotice(Notice);
        TickWithoutCurrentState(viewModel);

        AssertNotice(viewModel, stays: false);
    }

    [Fact]
    public void ATickChecksTheNoticeAgainstTheStateFromBeforeItsReads()
    {
        var viewModel = CreateViewModel();
        var ready = Publish(viewModel, State(QuotaRefreshStatus.Ready));
        var accountId = ready.Account.AccountId;
        var delivery = new QuotaDisplayDelivery(
            viewModel,
            (QuotaAccountId _, out QuotaAccountState? state) =>
            {
                state = State(QuotaRefreshStatus.AuthRequired, accountId: accountId) with { IsEnabled = true };
                return true;
            });

        viewModel.ShowQuotaNotice(Notice);
        delivery.ReconcileVisible();
        AssertNotice(viewModel, stays: false);

        viewModel.ShowQuotaNotice(Notice);
        delivery.ReconcileVisible();
        AssertNotice(viewModel, stays: true);
    }

    [Fact]
    public void OnlyTheSelectedAccountDecidesWhetherTheNoticeStays()
    {
        var viewModel = CreateViewModel();
        Publish(viewModel, State(QuotaRefreshStatus.AuthRequired));
        var failing = Publish(viewModel, State(QuotaRefreshStatus.BindingUnavailable));
        var ready = Publish(viewModel, State(QuotaRefreshStatus.Ready));
        viewModel.ShowQuotaNotice(Notice);

        Publish(viewModel, ready);
        AssertNotice(viewModel, stays: true);

        Select(viewModel, failing);
        AssertNotice(viewModel, stays: true);

        Select(viewModel, ready);
        AssertNotice(viewModel, stays: false);
    }

    [Fact]
    public void CollectionRecoveryReplacesTheNoticeAndALaterNoticeCanStandBesideIt()
    {
        const string recovery = "The saved account collection needs recovery.";
        var viewModel = CreateViewModel();
        Publish(viewModel, State(QuotaRefreshStatus.AuthRequired));
        viewModel.ShowQuotaNotice(Notice);

        viewModel.ShowQuotaUnavailable(recovery);

        AssertNotice(viewModel, stays: false);
        Assert.Single(viewModel.AccountList.Items);
        Assert.Null(viewModel.AccountList.SelectedAccount);
        Assert.Equal(recovery, viewModel.AccountCollectionNoticeText);

        viewModel.ShowQuotaNotice(Notice);
        AssertNotice(viewModel, stays: true);
        Assert.True(viewModel.HasAccountCollectionNotice);
    }

    [Fact]
    public void ABlankMessageChangesNothing()
    {
        var viewModel = CreateViewModel();
        Publish(viewModel, State(QuotaRefreshStatus.AuthRequired));
        viewModel.ShowQuotaNotice(Notice);

        Assert.Throws<ArgumentException>(() => viewModel.ShowQuotaNotice(" "));
        Assert.Throws<ArgumentException>(() => viewModel.ShowQuotaUnavailable(" "));

        AssertNotice(viewModel, stays: true);
        Assert.NotNull(viewModel.AccountList.SelectedAccount);
        Assert.False(viewModel.HasAccountCollectionNotice);
    }

    [Fact]
    public void BindingsHearTheTextBeforeTheVisibilityAndOnlyWhenItChanges()
    {
        var viewModel = CreateViewModel();
        var changes = new List<string?>();
        viewModel.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        viewModel.ShowQuotaNotice(Notice);
        viewModel.ShowQuotaNotice(Notice);

        Assert.Equal(
            [nameof(TrayPopupViewModel.QuotaNoticeText), nameof(TrayPopupViewModel.HasQuotaNotice)],
            changes);
    }

    private static TrayPopupViewModel CreateViewModel() =>
        TestProviders.Popup(new ManualTimeProvider(Start), TimeSpan.FromSeconds(3));

    private static QuotaAccountState Publish(TrayPopupViewModel viewModel, QuotaAccountState state)
    {
        viewModel.UpdateQuota(state.Account.AccountId, state, isEnabled: true);
        return state;
    }

    private static void Select(TrayPopupViewModel viewModel, QuotaAccountState state) =>
        viewModel.AccountList.SelectedAccount =
            viewModel.AccountList.Items.Single(item => item.AccountId == state.Account.AccountId);

    private static void AssertNotice(TrayPopupViewModel viewModel, bool stays)
    {
        Assert.Equal(stays, viewModel.HasQuotaNotice);
        Assert.Equal(stays ? Notice : string.Empty, viewModel.QuotaNoticeText);
    }
}
