using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class TrayPopupAccountListTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void DuplicateAliasesStayDistinctAndSelectionUsesTheAccountId()
    {
        var viewModel = CreateViewModel();
        var firstId = QuotaAccountId.New();
        var secondId = QuotaAccountId.New();
        viewModel.UpdateQuota(
            firstId,
            State(firstId, "same-alias", "provider-a", QuotaRefreshStatus.Ready),
            isEnabled: true);
        viewModel.UpdateQuota(
            secondId,
            State(secondId, "same-alias", "provider-b", QuotaRefreshStatus.AuthRequired),
            isEnabled: true);

        Assert.Equal(2, viewModel.AccountList.Items.Count);
        Assert.Equal(firstId.Value, viewModel.AccountList.SelectedAccountId);
        Assert.Equal("provider-a", viewModel.AccountList.Items[0].ProviderName);
        Assert.Equal("provider-b", viewModel.AccountList.Items[1].ProviderName);
        Assert.Equal("Current", viewModel.AccountList.Items[0].StatusText);
        Assert.Equal("Sign-in required", viewModel.AccountList.Items[1].StatusText);

        viewModel.AccountList.SelectedAccount = viewModel.AccountList.Items[1];

        Assert.Equal(secondId.Value, viewModel.AccountList.SelectedAccountId);
        Assert.Equal("provider-b", viewModel.AccountList.SelectedAccount?.ProviderName);
    }

    [Fact]
    public void DuplicateAliasesReceiveADistinctLocalIdDisambiguator()
    {
        var viewModel = CreateViewModel();
        var firstId = QuotaAccountId.New();
        var secondId = QuotaAccountId.New();
        viewModel.UpdateQuota(firstId, State(firstId, "same-alias", "codex", QuotaRefreshStatus.Ready), true);
        viewModel.UpdateQuota(secondId, State(secondId, "same-alias", "codex", QuotaRefreshStatus.Ready), true);

        var first = viewModel.AccountList.Items[0];
        var second = viewModel.AccountList.Items[1];

        Assert.NotEqual(first.DisplayAlias, second.DisplayAlias);
        Assert.StartsWith("same-alias (", first.DisplayAlias, StringComparison.Ordinal);
        Assert.StartsWith("same-alias (", second.DisplayAlias, StringComparison.Ordinal);
    }

    [Fact]
    public void DuplicateAliasDisambiguatorClearsWhenTheSiblingIsRemoved()
    {
        var viewModel = CreateViewModel();
        var firstId = QuotaAccountId.New();
        var secondId = QuotaAccountId.New();
        viewModel.UpdateQuota(firstId, State(firstId, "same-alias", "codex", QuotaRefreshStatus.Ready), true);
        viewModel.UpdateQuota(secondId, State(secondId, "same-alias", "codex", QuotaRefreshStatus.Ready), true);

        viewModel.UpdateQuota(secondId, state: null, isEnabled: false);

        Assert.Single(viewModel.AccountList.Items);
        Assert.Equal("same-alias", viewModel.AccountList.Items[0].DisplayAlias);
    }

    [Fact]
    public void RemovingTheSelectedAccountSelectsAnotherWithoutRedirectingAnOperation()
    {
        var viewModel = CreateViewModel();
        var firstId = QuotaAccountId.New();
        var secondId = QuotaAccountId.New();
        viewModel.UpdateQuota(firstId, State(firstId, "first", "provider-a", QuotaRefreshStatus.Ready), true);
        viewModel.UpdateQuota(secondId, State(secondId, "second", "provider-b", QuotaRefreshStatus.Ready), true);
        viewModel.AccountList.SelectedAccount = viewModel.AccountList.Items[0];
        var operationAccount = viewModel.AccountList.SelectedAccount?.AccountId;

        viewModel.UpdateQuota(firstId, state: null, isEnabled: false);

        Assert.Single(viewModel.AccountList.Items);
        Assert.Equal(secondId.Value, viewModel.AccountList.SelectedAccountId);
        Assert.Equal(firstId, operationAccount);
    }

    [Fact]
    public void RemovingTheLastAccountClearsTheSelectionAndTheActionNotice()
    {
        var viewModel = CreateViewModel();
        var accountId = QuotaAccountId.New();
        viewModel.UpdateQuota(
            accountId,
            State(accountId, "only", "provider-a", QuotaRefreshStatus.AuthRequired),
            true);
        viewModel.ShowQuotaNotice("A transient account action notice.");

        viewModel.UpdateQuota(accountId, state: null, isEnabled: false);

        Assert.Empty(viewModel.AccountList.Items);
        Assert.Null(viewModel.AccountList.SelectedAccount);
        Assert.False(viewModel.HasQuotaNotice);
        Assert.Empty(viewModel.QuotaNoticeText);
    }

    [Fact]
    public void ContextUnavailableIsShownEvenWhenTheAccountIsNotEnabled()
    {
        var viewModel = CreateViewModel();
        var accountId = QuotaAccountId.New();
        viewModel.UpdateQuota(
            accountId,
            State(accountId, "claude", "claude-code", QuotaRefreshStatus.ContextUnavailable),
            isEnabled: false);

        var item = viewModel.AccountList.Items[0];
        Assert.Equal("Context unavailable", item.StatusText);
        Assert.Contains("Context unavailable", item.AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public void RefreshKeepsEachAccountsIndependentPublishedStatus()
    {
        var viewModel = CreateViewModel();
        var firstId = QuotaAccountId.New();
        var secondId = QuotaAccountId.New();
        viewModel.UpdateQuota(
            firstId,
            State(firstId, "first", "provider-a", QuotaRefreshStatus.Ready, isStale: false),
            true);
        viewModel.UpdateQuota(
            secondId,
            State(secondId, "second", "provider-b", QuotaRefreshStatus.Ready, isStale: true),
            true);

        QuotaPresentationFixtures.TickWithoutCurrentState(viewModel);

        Assert.Equal("Current", viewModel.AccountList.Items[0].StatusText);
        Assert.Equal("Stale", viewModel.AccountList.Items[1].StatusText);
    }

    [Fact]
    public void RefreshingAndRemovingAnOpenCodeGoAccountKeepsItsSiblingsMonthlyQuotaAndSelection()
    {
        var viewModel = CreateViewModel();
        var firstId = new QuotaAccountId(Guid.Parse("11111111-1111-1111-1111-111111111111"));
        var secondId = new QuotaAccountId(Guid.Parse("22222222-2222-2222-2222-222222222222"));
        viewModel.UpdateQuota(firstId, OpenCodeGoState(firstId, 95m), isEnabled: true);
        viewModel.UpdateQuota(secondId, OpenCodeGoState(secondId, 25m), isEnabled: true);
        var first = viewModel.AccountList.Items[0];
        var second = viewModel.AccountList.Items[1];
        var secondAlias = second.DisplayAlias;
        viewModel.AccountList.SelectedAccount = second;

        Assert.Equal(95d, first.MonthlyQuota?.UsedPercent);
        Assert.Equal(25d, second.MonthlyQuota?.UsedPercent);
        Assert.NotEqual(first.DisplayAlias, secondAlias);

        viewModel.UpdateQuota(firstId, OpenCodeGoState(firstId, monthlyUsed: null), isEnabled: true);
        QuotaPresentationFixtures.TickWithoutCurrentState(viewModel);

        Assert.False(Assert.IsType<MonthlyQuotaMeter>(first.MonthlyQuota).HasMeter);
        Assert.Equal(25d, second.MonthlyQuota?.UsedPercent);
        Assert.Equal(secondAlias, second.DisplayAlias);
        Assert.Same(second, viewModel.AccountList.SelectedAccount);

        viewModel.UpdateQuota(firstId, state: null, isEnabled: false);

        Assert.Same(second, Assert.Single(viewModel.AccountList.Items));
        Assert.Equal("same-alias", second.DisplayAlias);
        Assert.Equal(25d, second.MonthlyQuota?.UsedPercent);
        Assert.Contains("25% used", second.AccessibleHelpText, StringComparison.Ordinal);
        Assert.Same(second, viewModel.AccountList.SelectedAccount);
    }

    [Fact]
    public void CollectionRecoveryNoticeSurvivesUnavailableRenderingAndFreshness()
    {
        var viewModel = CreateViewModel();
        const string message =
            "The saved account collection needs recovery. Quota monitoring is paused; no account was changed.";

        viewModel.ShowQuotaNotice("A transient account action notice.");
        viewModel.ShowQuotaUnavailable(message);
        QuotaPresentationFixtures.TickWithoutCurrentState(viewModel);
        QuotaPresentationFixtures.TickWithoutCurrentState(viewModel);

        Assert.True(viewModel.HasAccountCollectionNotice);
        Assert.Equal(message, viewModel.AccountCollectionNoticeText);
        Assert.False(viewModel.HasQuotaNotice);
        Assert.Empty(viewModel.QuotaNoticeText);
    }

    [Fact]
    public void HealthyAccountPublicationClearsAStaleCollectionRecoveryNotice()
    {
        var viewModel = CreateViewModel();
        viewModel.ShowQuotaUnavailable("The saved account collection needs recovery.");
        var accountId = QuotaAccountId.New();

        viewModel.UpdateQuota(
            accountId,
            State(accountId, "healthy", "codex", QuotaRefreshStatus.Ready),
            isEnabled: true);

        Assert.False(viewModel.HasAccountCollectionNotice);
        Assert.Empty(viewModel.AccountCollectionNoticeText);
        Assert.Equal(accountId.Value, viewModel.AccountList.SelectedAccountId);
    }

    [Fact]
    public void RepublishedExistingAccountDoesNotClearCollectionRecoveryNotice()
    {
        var viewModel = CreateViewModel();
        var accountId = QuotaAccountId.New();
        viewModel.UpdateQuota(
            accountId,
            State(accountId, "existing", "codex", QuotaRefreshStatus.Ready),
            isEnabled: true);
        viewModel.ShowAccountCollectionNotice("The saved account collection needs recovery.");

        viewModel.UpdateQuota(
            accountId,
            State(accountId, "existing", "codex", QuotaRefreshStatus.Ready),
            isEnabled: true);
        QuotaPresentationFixtures.TickWithoutCurrentState(viewModel);

        Assert.True(viewModel.HasAccountCollectionNotice);
        Assert.Equal(
            "The saved account collection needs recovery.",
            viewModel.AccountCollectionNoticeText);
    }

    [Fact]
    public void TransientActionNoticeStillClearsWithoutASelection()
    {
        var viewModel = CreateViewModel();

        viewModel.ShowQuotaNotice("The account was removed.");
        QuotaPresentationFixtures.TickWithoutCurrentState(viewModel);

        Assert.False(viewModel.HasQuotaNotice);
        Assert.Empty(viewModel.QuotaNoticeText);
        Assert.False(viewModel.HasAccountCollectionNotice);
    }

    private static TrayPopupViewModel CreateViewModel() =>
        TestProviders.Popup(new ManualTimeProvider(Start), TimeSpan.FromSeconds(3));

    private static QuotaAccountState OpenCodeGoState(QuotaAccountId id, decimal? monthlyUsed)
    {
        var account = new QuotaAccount(
            id, new ProviderId("opencode-go"), "same-alias", QuotaAuthorizationKind.UserSuppliedKey);
        QuotaWindow[] windows = monthlyUsed is decimal percent
            ? [new QuotaWindow("monthly", "Monthly", QuotaWindowDirection.Consumed, QuotaWindowValueKind.Percent,
                percent, null, Start.AddDays(1), null)]
            : [];
        return new QuotaAccountState
        {
            Account = account,
            Status = QuotaRefreshStatus.Ready,
            Observation = QuotaObservation.WithAcquisitionFallback(
                account, new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand), Start, windows, null, null),
        };
    }

    private static QuotaAccountState State(
        QuotaAccountId accountId,
        string alias,
        string providerId,
        QuotaRefreshStatus status,
        bool isStale = false) =>
        new()
        {
            Account = new QuotaAccount(
                accountId,
                new ProviderId(providerId),
                alias,
                QuotaAuthorizationKind.DelegatedProviderLogin),
            Status = status,
            IsStale = isStale,
            IsSuspended = status is QuotaRefreshStatus.AuthRequired,
            CanRequestManualRefresh = status == QuotaRefreshStatus.Ready,
        };
}
