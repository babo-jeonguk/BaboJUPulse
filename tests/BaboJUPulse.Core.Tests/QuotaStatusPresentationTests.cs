using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using static BaboJUPulse.Core.Tests.QuotaPresentationFixtures;

namespace BaboJUPulse.Core.Tests;

public sealed class QuotaStatusPresentationTests
{
    [Theory]
    [InlineData(QuotaRefreshStatus.Ready, PresentationTone.Healthy, "Current")]
    [InlineData(QuotaRefreshStatus.NotChecked, PresentationTone.Normal, "Not checked")]
    [InlineData(QuotaRefreshStatus.Waiting, PresentationTone.Normal, "Waiting")]
    [InlineData(QuotaRefreshStatus.WaitingForData, PresentationTone.Normal, "Waiting")]
    [InlineData(QuotaRefreshStatus.Refreshing, PresentationTone.Normal, "Refreshing")]
    [InlineData(QuotaRefreshStatus.Stale, PresentationTone.Stale, "Stale")]
    [InlineData(QuotaRefreshStatus.Deferred, PresentationTone.Stale, "Paused")]
    [InlineData(QuotaRefreshStatus.ActivationDeferred, PresentationTone.Stale, "Deferred")]
    [InlineData(QuotaRefreshStatus.PermissionDenied, PresentationTone.Caution, "Permission denied")]
    [InlineData(QuotaRefreshStatus.TransientFailure, PresentationTone.Caution, "Retrying")]
    [InlineData(QuotaRefreshStatus.Unsupported, PresentationTone.Caution, "Unsupported")]
    [InlineData(QuotaRefreshStatus.IdentityUnavailable, PresentationTone.Caution, "Identity unavailable")]
    [InlineData(QuotaRefreshStatus.NoSubscriptionQuota, PresentationTone.Caution, "No subscription quota")]
    [InlineData(QuotaRefreshStatus.AccountMismatch, PresentationTone.Critical, "Account mismatch")]
    [InlineData(QuotaRefreshStatus.Conflict, PresentationTone.Critical, "Conflict")]
    [InlineData(QuotaRefreshStatus.Malformed, PresentationTone.Critical, "Malformed")]
    [InlineData(QuotaRefreshStatus.AuthRequired, PresentationTone.Critical, "Sign-in required")]
    [InlineData(QuotaRefreshStatus.BindingUnavailable, PresentationTone.Critical, "Binding unavailable")]
    [InlineData(QuotaRefreshStatus.ProviderError, PresentationTone.Critical, "Provider error")]
    [InlineData(QuotaRefreshStatus.ContextUnavailable, PresentationTone.Critical, "Context unavailable")]
    public void TheRowShowsTheCompactStatusAndItsTone(
        QuotaRefreshStatus status,
        PresentationTone expectedTone,
        string expectedLabel)
    {
        var state = State(status);
        var item = new AccountListItemViewModel(state.Account.AccountId);

        item.Update(state, isEnabled: true);

        Assert.Equal(expectedTone, item.StatusTone);
        Assert.Equal(expectedLabel, item.StatusText);
    }

    [Theory]
    [InlineData(QuotaRefreshStatus.AccountMismatch, "Account mismatch")]
    [InlineData(QuotaRefreshStatus.Conflict, "Conflict")]
    public void MismatchAndConflictWinOverGenericStale(
        QuotaRefreshStatus status,
        string expectedLabel)
    {
        var state = State(status, isStale: true);
        var item = new AccountListItemViewModel(state.Account.AccountId);

        item.Update(state, isEnabled: true);

        Assert.Equal(PresentationTone.Critical, item.StatusTone);
        Assert.Equal(expectedLabel, item.StatusText);
    }

    [Fact]
    public void DisabledDeferredAndStaleHaveStaleTone()
    {
        var readyDisabled = State(QuotaRefreshStatus.Ready);
        var stale = State(QuotaRefreshStatus.Ready, isStale: true);
        var item = new AccountListItemViewModel(readyDisabled.Account.AccountId);

        item.Update(readyDisabled, isEnabled: false);
        Assert.Equal("Disabled", item.StatusText);
        Assert.Equal(PresentationTone.Stale, item.StatusTone);

        item.Update(State(QuotaRefreshStatus.ActivationDeferred, suspended: true), isEnabled: false);
        Assert.Equal("Deferred", item.StatusText);
        Assert.Equal(PresentationTone.Stale, item.StatusTone);

        item.Update(stale, isEnabled: true);
        Assert.Equal("Stale", item.StatusText);
        Assert.Equal(PresentationTone.Stale, item.StatusTone);
    }

    [Fact]
    public void ManualTransientFailureIsReportedAsRefreshFailedWithoutRetryClaim()
    {
        var manual = State(
            QuotaRefreshStatus.TransientFailure,
            isExplicitManual: true,
            failure: new QuotaReadFailure(QuotaFailureKind.Transient));
        var automatic = State(
            QuotaRefreshStatus.TransientFailure,
            failure: new QuotaReadFailure(QuotaFailureKind.Transient));
        var item = new AccountListItemViewModel(manual.Account.AccountId);

        item.Update(manual, isEnabled: true);
        Assert.Equal("Refresh failed", item.StatusText);
        Assert.DoesNotContain("Retrying", item.StatusText, StringComparison.Ordinal);
        Assert.Equal(PresentationTone.Caution, item.StatusTone);

        item.Update(automatic, isEnabled: true);
        Assert.Equal("Retrying", item.StatusText);
        Assert.Equal(PresentationTone.Caution, item.StatusTone);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RefreshingWinsOverStaleForBothSourceKinds(bool isExplicitManual)
    {
        var state = State(
            QuotaRefreshStatus.Refreshing,
            isStale: true,
            isExplicitManual: isExplicitManual,
            observation: StaleObservation());

        AssertRowState(state, "Refreshing", PresentationTone.Normal);
    }

    [Theory]
    [InlineData(true, "Refresh failed")]
    [InlineData(false, "Retrying")]
    public void NewerFailureWinsOverStaleForBothSourceKinds(
        bool isExplicitManual,
        string expectedLabel)
    {
        var state = State(
            QuotaRefreshStatus.TransientFailure,
            isStale: true,
            failure: new QuotaReadFailure(QuotaFailureKind.Transient),
            isExplicitManual: isExplicitManual,
            observation: StaleObservation(),
            lastAttemptAt: Start.AddMinutes(5));

        AssertRowState(state, expectedLabel, PresentationTone.Caution);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StaleWithoutNewerFailureRemainsStaleForBothSourceKinds(bool isExplicitManual)
    {
        var state = State(
            QuotaRefreshStatus.Ready,
            isStale: true,
            isExplicitManual: isExplicitManual,
            observation: StaleObservation());

        AssertRowState(state, "Stale", PresentationTone.Stale);
    }

    [Fact]
    public void OlderFailureDoesNotWinOverStaleData()
    {
        var state = State(
            QuotaRefreshStatus.TransientFailure,
            isStale: true,
            failure: new QuotaReadFailure(QuotaFailureKind.Transient),
            isExplicitManual: true,
            observation: StaleObservation(),
            lastAttemptAt: Start.AddMinutes(-1));
        var item = new AccountListItemViewModel(state.Account.AccountId);

        item.Update(state, isEnabled: true);

        Assert.Equal("Stale", item.StatusText);
        Assert.Equal(PresentationTone.Stale, item.StatusTone);
    }

    private static QuotaObservation StaleObservation() =>
        Observation(
            QuotaAuthorizationKind.DelegatedProviderLogin,
            bankedResets: null);

    private static void AssertRowState(
        QuotaAccountState state,
        string expectedLabel,
        PresentationTone expectedTone)
    {
        var item = new AccountListItemViewModel(state.Account.AccountId);
        item.Update(state, isEnabled: true);
        Assert.Equal(expectedLabel, item.StatusText);
        Assert.Equal(expectedTone, item.StatusTone);
    }

    [Fact]
    public void NotAvailableFailureDoesNotHideStaleData()
    {
        var state = State(
            QuotaRefreshStatus.WaitingForData,
            isStale: true,
            failure: new QuotaReadFailure(QuotaFailureKind.NotAvailable),
            observation: StaleObservation(),
            lastAttemptAt: Start.AddMinutes(5));

        AssertRowState(state, "Stale", PresentationTone.Stale);
    }

    [Fact]
    public void DeferredFailureWithStaleDataShowsPausedWithStaleTone()
    {
        var state = State(
            QuotaRefreshStatus.Deferred,
            isStale: true,
            failure: new QuotaReadFailure(QuotaFailureKind.Deferred),
            suspended: true,
            observation: StaleObservation(),
            lastAttemptAt: Start.AddMinutes(5));
        var item = new AccountListItemViewModel(state.Account.AccountId);

        item.Update(state, isEnabled: true);

        Assert.Equal("Paused", item.StatusText);
        Assert.Equal(PresentationTone.Stale, item.StatusTone);
    }

    [Theory]
    [InlineData(QuotaRefreshStatus.NotChecked)]
    [InlineData(QuotaRefreshStatus.Waiting)]
    public void AManualAccountThatWasNeverReadIsNotChecked(QuotaRefreshStatus status)
    {
        AssertRowState(State(status, isExplicitManual: true), "Not checked", PresentationTone.Normal);
    }

    [Fact]
    public void ExecutableRejectionShowsReAddAccountOnlyForExplicitManual()
    {
        var failure = new QuotaReadFailure(QuotaFailureKind.ExecutableRejected);
        var manual = State(
            QuotaRefreshStatus.Unsupported,
            failure: failure,
            isExplicitManual: true);
        var automatic = State(
            QuotaRefreshStatus.Unsupported,
            failure: failure);
        var item = new AccountListItemViewModel(manual.Account.AccountId);

        item.Update(manual, isEnabled: true);
        Assert.Equal("Re-add account", item.StatusText);
        Assert.Equal(PresentationTone.Caution, item.StatusTone);

        item.Update(automatic, isEnabled: true);
        Assert.Equal("Unsupported", item.StatusText);
        Assert.Equal(PresentationTone.Caution, item.StatusTone);
    }

    [Fact]
    public void UnverifiedContextFlagsDistinguishLocalCaptureAndManualAccounts()
    {
        var localObservation = Observation(QuotaAuthorizationKind.LocalCapture, bankedResets: null);
        var localState = State(
            QuotaRefreshStatus.Ready,
            observation: localObservation);
        var manualState = State(
            QuotaRefreshStatus.Ready,
            isExplicitManual: true,
            observation: Observation(
                QuotaAuthorizationKind.DelegatedProviderLogin,
                bankedResets: null));
        var verifiedState = State(
            QuotaRefreshStatus.Ready,
            observation: Observation(
                QuotaAuthorizationKind.DelegatedProviderLogin,
                bankedResets: null));
        var item = new AccountListItemViewModel(localState.Account.AccountId);

        item.Update(localState, isEnabled: true);
        Assert.False(item.IsExplicitManual);
        Assert.True(item.HasUnverifiedContext);

        item.Update(manualState, isEnabled: true);
        Assert.True(item.IsExplicitManual);
        Assert.True(item.HasUnverifiedContext);

        item.Update(verifiedState, isEnabled: true);
        Assert.False(item.IsExplicitManual);
        Assert.False(item.HasUnverifiedContext);
    }

    [Fact]
    public void DuplicateAliasesKeepDisambiguatorAndIdRouting()
    {
        var list = new AccountListViewModel();
        var firstId = QuotaAccountId.New();
        var secondId = QuotaAccountId.New();
        var firstState = State(QuotaRefreshStatus.Ready, alias: "same-alias", accountId: firstId);
        var secondState = State(QuotaRefreshStatus.AuthRequired, alias: "same-alias", accountId: secondId);

        list.Update(firstId, firstState, isEnabled: true);
        list.Update(secondId, secondState, isEnabled: true);

        Assert.Equal(2, list.Items.Count);
        var first = list.Items[0];
        var second = list.Items[1];
        Assert.StartsWith("same-alias (", first.DisplayAlias, StringComparison.Ordinal);
        Assert.StartsWith("same-alias (", second.DisplayAlias, StringComparison.Ordinal);
        Assert.NotEqual(first.DisplayAlias, second.DisplayAlias);
        Assert.Equal(PresentationTone.Healthy, first.StatusTone);
        Assert.Equal(PresentationTone.Critical, second.StatusTone);

        list.SelectedAccount = second;
        Assert.Equal(secondId.Value, list.SelectedAccountId);
        Assert.Equal(firstId.Value, list.Items[0].AccountId.Value);
        Assert.Equal(secondId.Value, list.Items[1].AccountId.Value);
    }
}

internal static class QuotaPresentationFixtures
{
    internal static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    internal static QuotaAccountState State(
        QuotaRefreshStatus status,
        bool isStale = false,
        QuotaReadFailure? failure = null,
        bool suspended = false,
        bool isExplicitManual = false,
        QuotaObservation? observation = null,
        DateTimeOffset? lastAttemptAt = null,
        string alias = "Work account",
        QuotaAccountId? accountId = null) =>
        new()
        {
            Account = observation?.Account ?? new QuotaAccount(
                accountId ?? QuotaAccountId.New(),
                new ProviderId("fake"),
                alias,
                QuotaAuthorizationKind.DelegatedProviderLogin),
            Observation = observation,
            Failure = failure,
            Status = status,
            IsStale = isStale,
            IsSuspended = suspended,
            IsExplicitManual = isExplicitManual,
            CanRequestManualRefresh = !suspended,
            LastAttemptAt = lastAttemptAt,
        };

    /// <summary>Runs one tick over the account rows while no current state can be read.</summary>
    internal static void TickWithoutCurrentState(TrayPopupViewModel viewModel) =>
        new QuotaDisplayDelivery(viewModel, QuotaDisplayDelivery.NotReady).ReconcileVisible(publishVisible: null);

    internal static QuotaObservation Observation(
        QuotaAuthorizationKind authorizationKind,
        BankedResets? bankedResets) =>
        new(
            new QuotaAccount(
                QuotaAccountId.New(),
                new ProviderId("fake"),
                "Work account",
                authorizationKind),
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
            Start,
            Start,
            [
                new QuotaWindow(
                    "weekly",
                    "Weekly",
                    QuotaWindowDirection.Consumed,
                    QuotaWindowValueKind.Percent,
                    23m,
                    unit: null,
                    Start.AddHours(1),
                    TimeSpan.FromDays(7)),
            ],
            bankedResets,
            "Plus",
            QuotaObservationTimeBasis.ProviderSource);
}
