using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AntigravityProviderTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task MapsFractionalZeroPlanLabelAndUnknownBucketIds()
    {
        using var context = await AntigravityProviderTestFactory.CreateAsync(Start);
        await context.WriteAsync("""
            {
              "email": "developer@example.com",
              "plan_tier": "Pro",
              "version": "1.4.5",
              "conversation_id": "conversation-a",
              "quota": {
                "gemini-weekly": { "remaining_fraction": 0.9378, "reset_time": "2026-07-06T07:50:32Z" },
                "custom-zero": { "remaining_fraction": 0 }
              }
            }
            """);

        var result = await context.CreateProvider().ReadQuotaAsync(
            context.Account,
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Observation);
        AssertMappedObservation(result.Observation);
    }

    private static void AssertMappedObservation(QuotaObservation observation)
    {
        Assert.Equal("Antigravity status line", observation.Source.InterfaceName);
        Assert.Equal("1.4.5", observation.Source.InterfaceVersion);
        Assert.Equal(QuotaDeliveryMode.Passive, observation.Source.DeliveryMode);
        Assert.Equal(QuotaObservationTimeBasis.LocalContentReceipt, observation.TimeBasis);
        Assert.Equal(Start, observation.ObservedAt);
        Assert.Equal(Start, observation.AcquiredAt);
        Assert.Equal("Pro", observation.PlanLabel);
        Assert.Equal(2, observation.Windows.Count);

        Assert.Equal("antigravity:custom-zero", observation.Windows[0].Key);
        Assert.Equal("custom-zero", observation.Windows[0].Label);
        Assert.Equal(QuotaWindowDirection.Remaining, observation.Windows[0].Direction);
        Assert.Equal(QuotaWindowValueKind.Percent, observation.Windows[0].ValueKind);
        Assert.Equal(0m, observation.Windows[0].Value);
        Assert.Null(observation.Windows[0].Duration);
        Assert.Null(observation.BankedResets);
        Assert.Equal(93.78m, observation.Windows[1].Value);
    }

    [Fact]
    public async Task EmptyReceiptSucceedsWithNoWindows()
    {
        using var context = await AntigravityProviderTestFactory.CreateAsync(Start);
        await context.WriteAsync("""{"email":"developer@example.com","quota":{}}""");

        var result = await context.CreateProvider().ReadQuotaAsync(
            context.Account,
            CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Observation?.Windows ?? []);
    }

    [Fact]
    public async Task IdentityMismatchMissingIdentityAndConflictFailClosed()
    {
        using var context = await AntigravityProviderTestFactory.CreateAsync(Start);

        await context.WriteAsync("""
            {"email":"developer@example.com","conversation_id":"conversation-a",
             "quota":{"gemini-weekly":{"remaining_fraction":0.25}}}
            """);
        context.Time.Advance(TimeSpan.FromMinutes(1));
        await context.WriteAsync("""
            {"email":"other@example.com","conversation_id":"conversation-a",
             "quota":{"gemini-weekly":{"remaining_fraction":0.9}}}
            """);
        Assert.Equal(
            QuotaFailureKind.AccountMismatch,
            (await context.CreateProvider().ReadQuotaAsync(
                context.Account,
                CancellationToken.None)).Failure?.Kind);

        context.Time.Advance(TimeSpan.FromMinutes(1));
        await context.WriteAsync("""{"email":null,"quota":{}}""");
        Assert.Equal(
            QuotaFailureKind.IdentityUnavailable,
            (await context.CreateProvider().ReadQuotaAsync(
                context.Account,
                CancellationToken.None)).Failure?.Kind);

        context.Time.Advance(TimeSpan.FromMinutes(1));
        await context.WriteAsync("""
            {"email":"developer@example.com","conversation_id":"conversation-b",
             "quota":{"gemini-weekly":{"remaining_fraction":0.75}}}
            """);
        Assert.Equal(
            QuotaFailureKind.Conflict,
            (await context.CreateProvider().ReadQuotaAsync(
                context.Account,
                CancellationToken.None)).Failure?.Kind);
    }

    [Fact]
    public async Task WrongBindingFailsClosed()
    {
        using var context = await AntigravityProviderTestFactory.CreateAsync(Start);
        await context.WriteAsync("""
            {"email":"developer@example.com","quota":{"gemini-weekly":{"remaining_fraction":0.25}}}
            """);

        var result = await context.CreateProviderWithWrongBinding().ReadQuotaAsync(
            context.Account,
            CancellationToken.None);

        Assert.Equal(QuotaFailureKind.AccountMismatch, result.Failure?.Kind);
    }

    [Fact]
    public async Task PassedResetIsPresentedAsExpired()
    {
        using var context = await AntigravityProviderTestFactory.CreateAsync(Start);
        await context.WriteAsync("""
            {"email":"developer@example.com",
             "quota":{"gemini-weekly":{"remaining_fraction":0.5,"reset_time":"2025-12-31T23:00:00Z"}}}
            """);

        var result = await context.CreateProvider().ReadQuotaAsync(
            context.Account,
            CancellationToken.None);
        var row = RowFor(result.Observation);

        Assert.Single(result.Observation?.Windows ?? []);
        Assert.False(row.ShowTwinMeters);
        Assert.Contains("Expired · Reset time passed", row.TooltipText, StringComparison.Ordinal);
    }

    private static AccountListItemViewModel RowFor(QuotaObservation? observation)
    {
        var state = QuotaPresentationFixtures.State(QuotaRefreshStatus.Ready, observation: observation);
        var row = TestProviders.Row(state.Account.AccountId, Start);
        row.Update(state, isEnabled: true);
        return row;
    }
}
