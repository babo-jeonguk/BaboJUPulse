using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaPopupViewModelTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ConsumedPercentAndBankedResetsRenderAsSharedQuotaFields()
    {
        var viewModel = new QuotaPopupViewModel();
        var observation = Observation(
            new QuotaWindow(
                "codex:primary",
                "Codex primary",
                QuotaWindowDirection.Consumed,
                QuotaWindowValueKind.Percent,
                25m,
                unit: null,
                Start.AddHours(1),
                TimeSpan.FromHours(5)),
            new BankedResets(2, Start.AddDays(1)));
        var state = State(observation, QuotaRefreshStatus.Ready, isStale: false);

        viewModel.Update(state, isEnabled: true);

        Assert.True(viewModel.IsConfigured);
        Assert.True(viewModel.IsEnabled);
        Assert.True(viewModel.CanRefresh);
        Assert.Equal("Work account", viewModel.Alias);
        Assert.Equal("Plus", viewModel.Plan);
        Assert.Contains("25% used", viewModel.Windows[0].ValueText, StringComparison.Ordinal);
        Assert.Contains("75% remaining", viewModel.Windows[0].RemainingText, StringComparison.Ordinal);
        Assert.Contains("2 banked resets", viewModel.BankedResetsText, StringComparison.Ordinal);
        Assert.Contains("Last sync", viewModel.LastSyncText, StringComparison.Ordinal);
        Assert.Contains("Quota is current", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void PassiveObservationKeepsSourceTimeAndReportsStaleIndependently()
    {
        var viewModel = new QuotaPopupViewModel();
        var observation = Observation(
            new QuotaWindow(
                "alpha",
                "Alpha",
                QuotaWindowDirection.Remaining,
                QuotaWindowValueKind.Amount,
                42m,
                "requests",
                resetsAt: null,
                duration: null),
            bankedResets: null,
            observedAt: Start.AddHours(-2),
            acquiredAt: Start);
        var state = State(observation, QuotaRefreshStatus.Stale, isStale: true);

        viewModel.Update(state, isEnabled: true);

        Assert.True(viewModel.IsStale);
        Assert.Contains("42 requests remaining", viewModel.Windows[0].ValueText, StringComparison.Ordinal);
        Assert.Empty(viewModel.Windows[0].RemainingText);
        Assert.Contains("Banked resets unavailable", viewModel.BankedResetsText, StringComparison.Ordinal);
        Assert.Contains("Source observed", viewModel.ObservationText, StringComparison.Ordinal);
        Assert.Contains("Last sync", viewModel.LastSyncText, StringComparison.Ordinal);
    }

    [Fact]
    public void ZeroBankedResetsIsAvailableAndNotUnavailable()
    {
        var viewModel = new QuotaPopupViewModel();
        var observation = Observation(Window("codex:primary"), new BankedResets(0, null));

        viewModel.Update(State(observation, QuotaRefreshStatus.Ready, isStale: false), isEnabled: true);

        Assert.Equal("No banked resets", viewModel.BankedResetsText);
    }

    [Fact]
    public void AuthFailureSuspendsRefreshAndRetainsVerifiedWindows()
    {
        var viewModel = new QuotaPopupViewModel();
        var observation = Observation(Window("codex:primary"), new BankedResets(1, null));
        var state = State(
            observation,
            QuotaRefreshStatus.AuthRequired,
            isStale: true,
            failure: new QuotaReadFailure(QuotaFailureKind.AuthRequired),
            suspended: true);

        viewModel.Update(state, isEnabled: true);

        Assert.False(viewModel.CanRefresh);
        Assert.True(viewModel.IsSuspended);
        Assert.Contains("Sign in with the provider CLI", viewModel.StatusText, StringComparison.Ordinal);
        Assert.Single(viewModel.Windows);
        Assert.Contains("1 banked reset", viewModel.BankedResetsText, StringComparison.Ordinal);
    }

    [Fact]
    public void DisabledAccountIsPausedWithoutClaimingFailure()
    {
        var viewModel = new QuotaPopupViewModel();

        viewModel.Update(State(Observation(Window("codex:primary"), null), QuotaRefreshStatus.Waiting, isStale: false), isEnabled: false);

        Assert.True(viewModel.IsConfigured);
        Assert.False(viewModel.IsEnabled);
        Assert.False(viewModel.CanRefresh);
        Assert.Contains("paused", viewModel.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DeferredActivationShowsExplicitStatusInsteadOfPaused()
    {
        var viewModel = new QuotaPopupViewModel();

        viewModel.Update(
            EmptyState(QuotaRefreshStatus.ActivationDeferred, failure: null, suspended: true),
            isEnabled: false);

        Assert.True(viewModel.IsConfigured);
        Assert.False(viewModel.IsEnabled);
        Assert.Contains("deferred", viewModel.StatusText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("paused", viewModel.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NoticeDoesNotHideConfiguredAccountOrItsRebindAffordances()
    {
        var viewModel = new QuotaPopupViewModel();
        var state = EmptyState(
            QuotaRefreshStatus.BindingUnavailable,
            failure: null,
            suspended: true);
        viewModel.Update(state, isEnabled: false);

        viewModel.ShowNotice("The protected account binding key is missing. Rebind or remove the account.");
        viewModel.Update(state, isEnabled: false);

        Assert.True(viewModel.IsConfigured);
        Assert.True(viewModel.HasNotice);
        Assert.Contains("Rebind or remove", viewModel.NoticeText, StringComparison.Ordinal);
        Assert.Contains("local account binding is unavailable", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void KeyBasedAccountOffersReplacementInsteadOfRebind()
    {
        var viewModel = new QuotaPopupViewModel();
        var state = EmptyState(
            QuotaRefreshStatus.AuthRequired,
            failure: new QuotaReadFailure(QuotaFailureKind.AuthRequired),
            suspended: true,
            authorizationKind: QuotaAuthorizationKind.UserSuppliedKey);

        viewModel.Update(state, isEnabled: true);

        Assert.True(viewModel.CanReplaceKey);
        Assert.False(viewModel.CanRebind);
        Assert.Contains("Replace the key", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void OffStateAndExplicitMessageAreDistinct()
    {
        var viewModel = new QuotaPopupViewModel();
        viewModel.Update(state: null, isEnabled: false);
        Assert.False(viewModel.IsConfigured);
        Assert.Equal("Quota monitoring is off.", viewModel.StatusText);

        viewModel.ShowUnavailable("The saved account configuration is unreadable.");
        Assert.False(viewModel.IsConfigured);
        Assert.Contains("unreadable", viewModel.StatusText, StringComparison.Ordinal);
    }

    private static QuotaWindow Window(string key) =>
        new(
            key,
            "Codex primary",
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            10m,
            unit: null,
            Start.AddHours(1),
            TimeSpan.FromHours(5));

    private static QuotaObservation Observation(
        QuotaWindow window,
        BankedResets? bankedResets,
        DateTimeOffset? observedAt = null,
        DateTimeOffset? acquiredAt = null) =>
        new(
            new QuotaAccount(
                QuotaAccountId.New(),
                new ProviderId("fake"),
                "Work account",
                QuotaAuthorizationKind.DelegatedProviderLogin),
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.Passive),
            observedAt ?? Start,
            acquiredAt ?? Start,
            new[] { window },
            bankedResets,
            "Plus");

    private static QuotaAccountState State(
        QuotaObservation observation,
        QuotaRefreshStatus status,
        bool isStale,
        QuotaReadFailure? failure = null,
        bool suspended = false) =>
        new()
        {
            Account = observation.Account,
            Observation = observation,
            Failure = failure,
            Status = status,
            IsStale = isStale,
            IsSuspended = suspended,
            CanRequestManualRefresh = !suspended,
        };

    private static QuotaAccountState EmptyState(
        QuotaRefreshStatus status,
        QuotaReadFailure? failure = null,
        bool suspended = false,
        QuotaAuthorizationKind authorizationKind = QuotaAuthorizationKind.DelegatedProviderLogin) =>
        new()
        {
            Account = new QuotaAccount(
                QuotaAccountId.New(),
                new ProviderId("fake"),
                "Work account",
                authorizationKind),
            Failure = failure,
            Status = status,
            IsSuspended = suspended,
        };
}
