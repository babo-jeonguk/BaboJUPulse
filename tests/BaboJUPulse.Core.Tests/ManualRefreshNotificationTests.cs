using BaboJUPulse.Core.Notifications;
using BaboJUPulse.Core.Quotas;
using static BaboJUPulse.Core.Tests.QuotaPresentationFixtures;

namespace BaboJUPulse.Core.Tests;

public sealed class ManualRefreshNotificationTests
{
    [Fact]
    public async Task NotificationFeedReceivesFullStampedPayloadsAndExcludesExplicitSources()
    {
        var result = await NotificationPayloadScenario.RunAsync();

        Assert.True(result.HasTombstone);
        Assert.True(result.AllExplicitIneligible);
        Assert.True(result.HasStampedFailure);
        Assert.True(result.OnlyAutomaticEligible);
    }
}

internal sealed record NotificationPayloadResult(
    bool HasTombstone,
    bool AllExplicitIneligible,
    bool HasStampedFailure,
    bool OnlyAutomaticEligible);

internal static class NotificationPayloadScenario
{
    internal static async Task<NotificationPayloadResult> RunAsync()
    {
        var publications = await DisplayRefreshScenarios.RunPublicationPayloadsAsync();
        return new NotificationPayloadResult(
            HasTombstone(publications),
            AllExplicitIneligible(publications),
            HasStampedFailure(publications),
            OnlyAutomaticEligible(publications));
    }

    private static bool HasTombstone(IReadOnlyList<QuotaPublicationRecord> publications) =>
        publications.Any(publication => publication.State is null && !publication.IsEnabled);

    private static bool AllExplicitIneligible(IReadOnlyList<QuotaPublicationRecord> publications) =>
        publications
            .Where(publication => publication.State is not null)
            .All(publication =>
                publication.State is { IsExplicitManual: true, IsNotificationEligible: false });

    private static bool HasStampedFailure(IReadOnlyList<QuotaPublicationRecord> publications) =>
        publications.Any(publication => publication.State is
        {
            Failure.Kind: QuotaFailureKind.PreflightRejected,
            RuntimeGeneration: not null,
            LifecycleVersion: > 0,
        });

    private static bool OnlyAutomaticEligible(IReadOnlyList<QuotaPublicationRecord> publications)
    {
        var feed = new NotificationFeed(NotificationPreferences.Default);
        foreach (var publication in publications)
        {
            feed.PublishQuota(publication.AccountId, publication.State, publication.IsEnabled);
        }

        var automaticId = QuotaAccountId.New();
        feed.PublishQuota(automaticId, AutomaticState(automaticId), isEnabled: true);
        var snapshot = feed.CreateEvaluationSnapshot(Start, 0);
        var source = snapshot.Quotas.SingleOrDefault();
        return snapshot.Quotas.Count == 1 &&
            source?.State is { } state &&
            QuotaNotificationLookup.IsEligible(state);
    }

    private static QuotaAccountState AutomaticState(QuotaAccountId accountId)
    {
        var account = new QuotaAccount(
            accountId,
            new ProviderId("fake"),
            "Automatic",
            QuotaAuthorizationKind.DelegatedProviderLogin);
        return State(
            QuotaRefreshStatus.Ready,
            isExplicitManual: false,
            accountId: accountId,
            observation: QuotaRefreshObservationFactory.Create(
                account,
                Start,
                QuotaTestShape.Default)) with
        {
            IsNotificationEligible = true,
            RuntimeGeneration = 1,
        };
    }
}
