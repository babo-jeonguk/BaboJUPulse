using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaPopupViewModelTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ConsumedPercentAndBankedResetsRenderAsSharedQuotaFields()
    {
        var viewModel = CreateViewModel();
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
        Assert.Contains("Last receipt", viewModel.LastSyncText, StringComparison.Ordinal);
        Assert.Contains("Quota is current", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void PassiveObservationKeepsSourceTimeAndReportsStaleIndependently()
    {
        var viewModel = CreateViewModel();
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
        Assert.Contains("Last receipt", viewModel.LastSyncText, StringComparison.Ordinal);
    }

    [Fact]
    public void ZeroBankedResetsIsAvailableAndNotUnavailable()
    {
        var viewModel = CreateViewModel();
        var observation = Observation(Window("codex:primary"), new BankedResets(0, null));

        viewModel.Update(State(observation, QuotaRefreshStatus.Ready, isStale: false), isEnabled: true);

        Assert.Equal("No banked resets", viewModel.BankedResetsText);
    }

    [Fact]
    public void AuthFailureSuspendsRefreshAndRetainsVerifiedWindows()
    {
        var viewModel = CreateViewModel();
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
        var viewModel = CreateViewModel();

        viewModel.Update(State(Observation(Window("codex:primary"), null), QuotaRefreshStatus.Waiting, isStale: false), isEnabled: false);

        Assert.True(viewModel.IsConfigured);
        Assert.False(viewModel.IsEnabled);
        Assert.False(viewModel.CanRefresh);
        Assert.Contains("paused", viewModel.StatusText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DeferredActivationShowsExplicitStatusInsteadOfPaused()
    {
        var viewModel = CreateViewModel();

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
        var viewModel = CreateViewModel();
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
        var viewModel = CreateViewModel();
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
        var viewModel = CreateViewModel();
        viewModel.Update(state: null, isEnabled: false);
        Assert.False(viewModel.IsConfigured);
        Assert.Equal("Quota monitoring is off.", viewModel.StatusText);

        viewModel.ShowUnavailable("The saved account configuration is unreadable.");
        Assert.False(viewModel.IsConfigured);
        Assert.Contains("unreadable", viewModel.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public void AcquisitionFallbackDoesNotClaimAProviderSourceTime()
    {
        var viewModel = CreateViewModel();
        var observation = Observation(
            Window("codex:primary"),
            bankedResets: null,
            timeBasis: QuotaObservationTimeBasis.AcquisitionFallback);

        viewModel.Update(State(observation, QuotaRefreshStatus.Ready, isStale: false), isEnabled: true);

        Assert.Contains("Read at", viewModel.ObservationText, StringComparison.Ordinal);
        Assert.Contains("source time unavailable", viewModel.ObservationText, StringComparison.Ordinal);
        Assert.DoesNotContain("Source observed", viewModel.ObservationText, StringComparison.Ordinal);
        Assert.Contains("Last receipt", viewModel.LastSyncText, StringComparison.Ordinal);
    }

    [Fact]
    public void LocalContentReceiptIsSeparateFromLastReceiptAndBackendSourceAge()
    {
        var viewModel = CreateViewModel();
        var observation = LocalCaptureObservation(
            [Window("antigravity:five_hour")],
            contentReceivedAt: Start,
            lastReceivedAt: Start.AddMinutes(5));

        viewModel.Update(State(observation, QuotaRefreshStatus.Ready, isStale: false), isEnabled: true);

        Assert.Contains("Values received", viewModel.ObservationText, StringComparison.Ordinal);
        Assert.Contains("backend source time unavailable", viewModel.ObservationText, StringComparison.Ordinal);
        Assert.Contains("Last receipt", viewModel.LastSyncText, StringComparison.Ordinal);
        Assert.Contains("Status line data received", viewModel.StatusText, StringComparison.Ordinal);
        Assert.Contains("Unverified local capture context", viewModel.ContextText, StringComparison.Ordinal);
        Assert.False(viewModel.CanRebind);
        Assert.False(viewModel.CanReplaceKey);
    }

    [Fact]
    public void ZeroConsumedPercentageIsValidAndNotUnavailable()
    {
        var viewModel = CreateViewModel();
        var window = new QuotaWindow(
            "antigravity:five_hour",
            "5-hour",
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            0m,
            unit: null,
            Start.AddHours(1),
            TimeSpan.FromHours(5));
        var observation = LocalCaptureObservation([window], Start, Start);

        viewModel.Update(State(observation, QuotaRefreshStatus.Ready, isStale: false), isEnabled: true);

        Assert.Contains("0% used", viewModel.Windows[0].ValueText, StringComparison.Ordinal);
        Assert.Contains("100% remaining", viewModel.Windows[0].RemainingText, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidReceiptWithNoWindowsIsNotZeroAndNotAFailure()
    {
        var viewModel = CreateViewModel();
        var observation = LocalCaptureObservation([], Start, Start);

        viewModel.Update(State(observation, QuotaRefreshStatus.Ready, isStale: false), isEnabled: true);

        Assert.Empty(viewModel.Windows);
        Assert.Contains("No subscription quota windows were reported", viewModel.WindowsSummaryText, StringComparison.Ordinal);
        Assert.DoesNotContain("0%", viewModel.WindowsSummaryText, StringComparison.Ordinal);
    }

    [Fact]
    public void ExpiredWindowIsShownAsExpiredRatherThanCurrent()
    {
        var viewModel = CreateViewModel();
        var window = new QuotaWindow(
            "antigravity:five_hour",
            "5-hour",
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            25m,
            unit: null,
            Start.AddMinutes(-1),
            TimeSpan.FromHours(5));
        var observation = LocalCaptureObservation([window], Start, Start);

        viewModel.Update(State(observation, QuotaRefreshStatus.Ready, isStale: false), isEnabled: true);

        Assert.True(viewModel.Windows[0].IsExpired);
        Assert.Equal("Expired", viewModel.Windows[0].ValueText);
        Assert.Empty(viewModel.Windows[0].RemainingText);
        Assert.Contains("reset time", viewModel.Windows[0].ResetText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("passed their reset time", viewModel.WindowsSummaryText, StringComparison.Ordinal);
    }

    [Fact]
    public void WindowExpiresWithoutANewObservationOrReceipt()
    {
        var time = new ManualTimeProvider(Start);
        var viewModel = new QuotaPopupViewModel(time);
        var window = new QuotaWindow(
            "antigravity:five_hour",
            "5-hour",
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            25m,
            unit: null,
            Start.AddMinutes(1),
            TimeSpan.FromHours(5));
        var observation = LocalCaptureObservation([window], Start, Start);
        var state = State(observation, QuotaRefreshStatus.Ready, isStale: false);

        viewModel.Update(state, isEnabled: true);
        Assert.False(viewModel.Windows[0].IsExpired);

        time.Advance(TimeSpan.FromMinutes(2));
        viewModel.Update(state, isEnabled: true);

        Assert.True(viewModel.Windows[0].IsExpired);
        Assert.Equal("Expired", viewModel.Windows[0].ValueText);
    }

    [Fact]
    public void WaitingForPassiveDataIsExplicitAndNonSuspending()
    {
        var viewModel = CreateViewModel();
        var state = EmptyState(
            QuotaRefreshStatus.WaitingForData,
            failure: new QuotaReadFailure(QuotaFailureKind.NotAvailable),
            suspended: false,
            authorizationKind: QuotaAuthorizationKind.LocalCapture);

        viewModel.Update(state, isEnabled: true);

        Assert.Contains("Waiting for status line data", viewModel.StatusText, StringComparison.Ordinal);
        Assert.False(viewModel.IsSuspended);
        Assert.Empty(viewModel.Windows);
    }

    [Fact]
    public void MissingPassiveIdentityIsDistinctFromWaitingAndMismatch()
    {
        var viewModel = CreateViewModel();
        var state = EmptyState(
            QuotaRefreshStatus.IdentityUnavailable,
            failure: new QuotaReadFailure(QuotaFailureKind.IdentityUnavailable),
            suspended: false,
            authorizationKind: QuotaAuthorizationKind.LocalCapture);

        viewModel.Update(state, isEnabled: true);

        Assert.Contains("account email", viewModel.StatusText, StringComparison.Ordinal);
        Assert.Contains("No quota is adopted", viewModel.StatusText, StringComparison.Ordinal);
        Assert.DoesNotContain("does not match", viewModel.StatusText, StringComparison.Ordinal);
        Assert.False(viewModel.IsSuspended);
    }

    [Fact]
    public void ConflictingPassiveValuesAreExplicitInsteadOfFreshness()
    {
        var viewModel = CreateViewModel();
        var observation = LocalCaptureObservation([Window("antigravity:five_hour")], Start, Start);
        var state = State(
            observation,
            QuotaRefreshStatus.Conflict,
            isStale: false,
            failure: new QuotaReadFailure(QuotaFailureKind.Conflict));

        viewModel.Update(state, isEnabled: true);

        Assert.Contains("Conflicting passive values", viewModel.StatusText, StringComparison.Ordinal);
        Assert.False(viewModel.IsSuspended);
    }

    private static QuotaPopupViewModel CreateViewModel() =>
        new(new ManualTimeProvider(Start));

    private static QuotaObservation LocalCaptureObservation(
        IReadOnlyList<QuotaWindow> windows,
        DateTimeOffset contentReceivedAt,
        DateTimeOffset lastReceivedAt) =>
        new(
            new QuotaAccount(
                QuotaAccountId.New(),
                new ProviderId("antigravity"),
                "Antigravity account",
                QuotaAuthorizationKind.LocalCapture),
            new QuotaSource("Antigravity status line", "2.1.312", QuotaDeliveryMode.Passive),
            contentReceivedAt,
            lastReceivedAt,
            windows,
            bankedResets: null,
            planLabel: null,
            QuotaObservationTimeBasis.LocalContentReceipt);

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
        DateTimeOffset? acquiredAt = null,
        QuotaObservationTimeBasis timeBasis = QuotaObservationTimeBasis.ProviderSource) =>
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
            "Plus",
            timeBasis);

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
