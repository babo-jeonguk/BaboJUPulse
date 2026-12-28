using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class TrayFeedbackNoticeTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private const string WarningMessage =
        "The account operation did not clean up all local or protected state. Retry removal before re-enrolling, and follow the provider guidance if retry cannot complete.";
    private const string InformationMessage =
        "The previous quota read is still finishing. Quota monitoring was not started; try again after it completes.";

    [Fact]
    public void DistinctFallbackNoticesSurviveRefreshWithSeverityUntilDismissed()
    {
        var viewModel = CreateViewModel();
        var changedProperties = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changedProperties.Add(e.PropertyName);
        viewModel.ShowQuotaNotice("Regular quota notice.");
        viewModel.ShowFeedbackNotice(WarningMessage, TrayNoticeSeverity.Warning);
        viewModel.ShowFeedbackNotice(InformationMessage, TrayNoticeSeverity.Information);

        QuotaPresentationFixtures.TickWithoutCurrentState(viewModel);

        Assert.Contains(nameof(TrayPopupViewModel.HasFeedbackNotices), changedProperties);
        Assert.False(viewModel.HasQuotaNotice);
        Assert.Empty(viewModel.QuotaNoticeText);
        Assert.True(viewModel.HasFeedbackNotices);
        Assert.Equal(2, viewModel.FeedbackNotices.Count);

        var warning = viewModel.FeedbackNotices[0];
        Assert.Equal(WarningMessage, warning.Message);
        Assert.Equal(TrayNoticeSeverity.Warning, warning.Severity);
        Assert.Equal("Warning", warning.SeverityLabel);
        Assert.Equal("Warning: " + WarningMessage, warning.AccessibleName);
        Assert.Equal("Dismiss warning notice: " + WarningMessage, warning.DismissAccessibleName);

        var information = viewModel.FeedbackNotices[1];
        Assert.Equal(InformationMessage, information.Message);
        Assert.Equal(TrayNoticeSeverity.Information, information.Severity);
        Assert.Equal("Information", information.SeverityLabel);
        Assert.Equal("Information: " + InformationMessage, information.AccessibleName);
        Assert.Equal("Dismiss information notice: " + InformationMessage, information.DismissAccessibleName);

        viewModel.ShowQuotaNotice("Updated regular quota notice.");
        Assert.True(viewModel.HasQuotaNotice);
        Assert.Equal("Updated regular quota notice.", viewModel.QuotaNoticeText);
        Assert.Equal(2, viewModel.FeedbackNotices.Count);

        var accountId = QuotaAccountId.New();
        viewModel.UpdateQuota(accountId, State(accountId), isEnabled: true);
        Assert.False(viewModel.HasQuotaNotice);
        Assert.Empty(viewModel.QuotaNoticeText);
        Assert.Equal(2, viewModel.FeedbackNotices.Count);

        QuotaPresentationFixtures.TickWithoutCurrentState(viewModel);
        viewModel.ShowQuotaUnavailable("The saved account collection needs recovery.");
        Assert.True(viewModel.HasAccountCollectionNotice);
        Assert.Equal(2, viewModel.FeedbackNotices.Count);
        Assert.Equal(TrayNoticeSeverity.Warning, viewModel.FeedbackNotices[0].Severity);
        Assert.Equal(TrayNoticeSeverity.Information, viewModel.FeedbackNotices[1].Severity);

        viewModel.DismissFeedbackNotice(WarningMessage);
        var remaining = Assert.Single(viewModel.FeedbackNotices);
        Assert.Equal(InformationMessage, remaining.Message);
        Assert.Equal(TrayNoticeSeverity.Information, remaining.Severity);
        Assert.True(viewModel.HasFeedbackNotices);

        viewModel.DismissFeedbackNotice(InformationMessage);
        Assert.Empty(viewModel.FeedbackNotices);
        Assert.False(viewModel.HasFeedbackNotices);
    }

    [Fact]
    public void TwoDistinctFailedFallbackNoticesSurviveRefreshTogether()
    {
        var viewModel = CreateViewModel();
        const string secondFailure =
            "The local account configuration or protected credential could not be updated.";
        viewModel.ShowFeedbackNotice(WarningMessage, TrayNoticeSeverity.Warning);
        viewModel.ShowFeedbackNotice(secondFailure, TrayNoticeSeverity.Warning);

        QuotaPresentationFixtures.TickWithoutCurrentState(viewModel);

        Assert.Equal(2, viewModel.FeedbackNotices.Count);
        Assert.All(
            viewModel.FeedbackNotices,
            notice => Assert.Equal(TrayNoticeSeverity.Warning, notice.Severity));
        Assert.Equal(WarningMessage, viewModel.FeedbackNotices[0].Message);
        Assert.Equal(secondFailure, viewModel.FeedbackNotices[1].Message);

        viewModel.DismissFeedbackNotice(WarningMessage);
        var remaining = Assert.Single(viewModel.FeedbackNotices);
        Assert.Equal(secondFailure, remaining.Message);
        Assert.Equal(TrayNoticeSeverity.Warning, remaining.Severity);
    }

    [Fact]
    public void DuplicateFallbackNoticeIsDeduplicatedAndWarningSeverityWins()
    {
        var viewModel = CreateViewModel();
        viewModel.ShowFeedbackNotice("Same notice.", TrayNoticeSeverity.Information);
        viewModel.ShowFeedbackNotice("Same notice.", TrayNoticeSeverity.Information);
        Assert.Single(viewModel.FeedbackNotices);

        viewModel.ShowFeedbackNotice("Same notice.", TrayNoticeSeverity.Warning);
        var warning = Assert.Single(viewModel.FeedbackNotices);
        Assert.Equal(TrayNoticeSeverity.Warning, warning.Severity);
        Assert.Equal("Warning", warning.SeverityLabel);

        viewModel.ShowFeedbackNotice("Same notice.", TrayNoticeSeverity.Information);
        warning = Assert.Single(viewModel.FeedbackNotices);
        Assert.Equal(TrayNoticeSeverity.Warning, warning.Severity);

        viewModel.ShowFeedbackNotice("Distinct notice.", TrayNoticeSeverity.Information);
        Assert.Equal(2, viewModel.FeedbackNotices.Count);
        Assert.Equal(
            "Same notice.",
            viewModel.FeedbackNotices[0].Message);
        Assert.Equal(
            "Distinct notice.",
            viewModel.FeedbackNotices[1].Message);
    }

    [Fact]
    public void FeedbackNoticeCollectionIsBoundedAndValidated()
    {
        var viewModel = CreateViewModel();
        for (var index = 0; index < 40; index++)
        {
            viewModel.ShowFeedbackNotice($"Notice {index}.", TrayNoticeSeverity.Warning);
        }

        Assert.Equal(32, viewModel.FeedbackNotices.Count);
        viewModel.ShowFeedbackNotice("Notice 0.", TrayNoticeSeverity.Warning);
        viewModel.ShowFeedbackNotice("New notice.", TrayNoticeSeverity.Warning);
        Assert.Equal(32, viewModel.FeedbackNotices.Count);
        Assert.Equal("Notice 0.", viewModel.FeedbackNotices[0].Message);

        Assert.Throws<ArgumentException>(() =>
            viewModel.ShowFeedbackNotice(" ", TrayNoticeSeverity.Information));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            viewModel.ShowFeedbackNotice("Valid.", (TrayNoticeSeverity)99));
        Assert.Throws<ArgumentException>(() =>
            viewModel.DismissFeedbackNotice(" "));
    }

    private static TrayPopupViewModel CreateViewModel() =>
        TestProviders.Popup(new ManualTimeProvider(Start), TimeSpan.FromSeconds(3));

    private static QuotaAccountState State(QuotaAccountId accountId) =>
        new()
        {
            Account = new QuotaAccount(
                accountId,
                new ProviderId("codex"),
                "alias",
                QuotaAuthorizationKind.DelegatedProviderLogin),
            Status = QuotaRefreshStatus.Ready,
            CanRequestManualRefresh = true,
        };
}
