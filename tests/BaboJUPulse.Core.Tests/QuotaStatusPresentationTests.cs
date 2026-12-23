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
    [InlineData(QuotaRefreshStatus.PreflightRejected, PresentationTone.Caution, "Close sessions")]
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
    public void StatusToneAndCompactLabelAreSharedAcrossListAndPopup(
        QuotaRefreshStatus status,
        PresentationTone expectedTone,
        string expectedLabel)
    {
        var state = State(status);
        var item = new AccountListItemViewModel(state.Account.AccountId);
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));

        item.Update(state, isEnabled: true);
        popup.Update(state, isEnabled: true);

        Assert.Equal(expectedTone, item.StatusTone);
        Assert.Equal(expectedLabel, item.StatusText);
        Assert.Equal(expectedTone, popup.StatusTone);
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
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));

        item.Update(state, isEnabled: true);
        popup.Update(state, isEnabled: true);

        Assert.Equal(PresentationTone.Critical, item.StatusTone);
        Assert.Equal(expectedLabel, item.StatusText);
        Assert.Equal(PresentationTone.Critical, popup.StatusTone);
        Assert.Contains(
            status == QuotaRefreshStatus.AccountMismatch ? "no longer matches" : "Conflicting",
            popup.StatusText,
            StringComparison.Ordinal);
    }

    [Fact]
    public void DisabledReadyAndStaleHaveStaleTone()
    {
        var readyDisabled = State(QuotaRefreshStatus.Ready);
        var stale = State(QuotaRefreshStatus.Ready, isStale: true);
        var item = new AccountListItemViewModel(readyDisabled.Account.AccountId);
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));

        item.Update(readyDisabled, isEnabled: false);
        popup.Update(readyDisabled, isEnabled: false);
        Assert.Equal("Disabled", item.StatusText);
        Assert.Equal(PresentationTone.Stale, item.StatusTone);
        Assert.Equal(PresentationTone.Stale, popup.StatusTone);

        item.Update(stale, isEnabled: true);
        popup.Update(stale, isEnabled: true);
        Assert.Equal("Stale", item.StatusText);
        Assert.Equal(PresentationTone.Stale, item.StatusTone);
        Assert.Equal(PresentationTone.Stale, popup.StatusTone);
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
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));

        item.Update(manual, isEnabled: true);
        popup.Update(manual, isEnabled: true);
        Assert.Equal("Refresh failed", item.StatusText);
        Assert.DoesNotContain("Retrying", item.StatusText, StringComparison.Ordinal);
        Assert.Equal(PresentationTone.Caution, item.StatusTone);
        Assert.Equal(PresentationTone.Caution, popup.StatusTone);
        Assert.Contains("No automatic retry is made", popup.StatusText, StringComparison.Ordinal);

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

        AssertRowAndPopupState(state, "Refreshing", PresentationTone.Normal);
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

        AssertRowAndPopupState(state, expectedLabel, PresentationTone.Caution);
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

        AssertRowAndPopupState(state, "Stale", PresentationTone.Stale);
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

    private static void AssertRowAndPopupState(
        QuotaAccountState state,
        string expectedLabel,
        PresentationTone expectedTone)
    {
        var item = new AccountListItemViewModel(state.Account.AccountId);
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));
        item.Update(state, isEnabled: true);
        popup.Update(state, isEnabled: true);
        Assert.Equal(expectedLabel, item.StatusText);
        Assert.Equal(expectedTone, item.StatusTone);
        Assert.Equal(expectedTone, popup.StatusTone);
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

        AssertRowAndPopupState(state, "Stale", PresentationTone.Stale);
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
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));

        item.Update(state, isEnabled: true);
        popup.Update(state, isEnabled: true);

        Assert.Equal("Paused", item.StatusText);
        Assert.Equal(PresentationTone.Stale, item.StatusTone);
        Assert.Equal(PresentationTone.Stale, popup.StatusTone);
    }

    [Theory]
    [InlineData(QuotaRefreshStatus.NotChecked)]
    [InlineData(QuotaRefreshStatus.Waiting)]
    public void ManualPopupNotCheckedTextDescribesOneActionWithoutConfirmation(
        QuotaRefreshStatus status)
    {
        var state = State(status, isExplicitManual: true);
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));

        popup.Update(state, isEnabled: true);

        Assert.Equal(
            "Not checked. Close existing Antigravity sessions, then Refresh to read the current unverified CLI sign-in once.",
            popup.StatusText);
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
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));

        item.Update(manual, isEnabled: true);
        popup.Update(manual, isEnabled: true);
        Assert.Equal("Re-add account", item.StatusText);
        Assert.Equal(PresentationTone.Caution, item.StatusTone);
        Assert.Equal(PresentationTone.Caution, popup.StatusTone);
        Assert.Contains("Remove and re-enroll", popup.StatusText, StringComparison.Ordinal);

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
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));
        var item = new AccountListItemViewModel(localState.Account.AccountId);

        popup.Update(localState, isEnabled: true);
        item.Update(localState, isEnabled: true);
        Assert.True(popup.IsLocalCapture);
        Assert.False(popup.IsExplicitManual);
        Assert.True(popup.HasUnverifiedContext);
        Assert.True(popup.HasContext);
        Assert.True(item.HasUnverifiedContext);

        popup.Update(manualState, isEnabled: true);
        item.Update(manualState, isEnabled: true);
        Assert.False(popup.IsLocalCapture);
        Assert.True(popup.IsExplicitManual);
        Assert.True(popup.HasUnverifiedContext);
        Assert.True(popup.HasContext);
        Assert.True(item.HasUnverifiedContext);

        popup.Update(verifiedState, isEnabled: true);
        item.Update(verifiedState, isEnabled: true);
        Assert.False(popup.IsLocalCapture);
        Assert.False(popup.IsExplicitManual);
        Assert.False(popup.HasUnverifiedContext);
        Assert.False(popup.HasContext);
        Assert.False(item.HasUnverifiedContext);
    }

    [Fact]
    public void BankedResetsAvailabilityDistinguishesZeroFromUnavailable()
    {
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));
        var zero = Observation(
            QuotaAuthorizationKind.DelegatedProviderLogin,
            new BankedResets(0, null));
        var unavailable = Observation(
            QuotaAuthorizationKind.DelegatedProviderLogin,
            bankedResets: null);

        popup.Update(State(QuotaRefreshStatus.Ready, observation: zero), isEnabled: true);
        Assert.True(popup.HasBankedResets);
        Assert.Equal("No banked resets", popup.BankedResetsText);

        popup.Update(State(QuotaRefreshStatus.Ready, observation: unavailable), isEnabled: true);
        Assert.False(popup.HasBankedResets);
        Assert.Equal("Banked resets unavailable", popup.BankedResetsText);
    }

    [Fact]
    public void ClearResetsTypedQuotaPresentationState()
    {
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));
        var observation = Observation(
            QuotaAuthorizationKind.LocalCapture,
            new BankedResets(1, null));
        var state = State(
            QuotaRefreshStatus.Ready,
            isExplicitManual: true,
            observation: observation);
        popup.Update(state, isEnabled: true);

        Assert.Equal(PresentationTone.Healthy, popup.StatusTone);
        Assert.True(popup.HasBankedResets);
        Assert.True(popup.IsLocalCapture);
        Assert.True(popup.IsExplicitManual);
        Assert.True(popup.HasUnverifiedContext);
        Assert.True(popup.HasContext);
        Assert.True(popup.HasSource);
        Assert.True(popup.HasObservation);

        popup.Clear();

        Assert.Equal(PresentationTone.Stale, popup.StatusTone);
        Assert.False(popup.HasHistoricalWindows);
        Assert.False(popup.HasBankedResets);
        Assert.False(popup.IsLocalCapture);
        Assert.False(popup.IsExplicitManual);
        Assert.False(popup.HasUnverifiedContext);
        Assert.False(popup.HasContext);
        Assert.False(popup.HasWindowsSummary);
        Assert.False(popup.HasSource);
        Assert.False(popup.HasObservation);
        Assert.Empty(popup.Windows);

        var staleState = State(QuotaRefreshStatus.Stale, isStale: true, observation: observation);
        popup.Update(staleState, isEnabled: true);
        Assert.True(popup.HasHistoricalWindows);
        popup.Clear();
        Assert.False(popup.HasHistoricalWindows);
    }

    [Fact]
    public void UnchangedObservationKeepsWindowsReferenceAndEligibilityChangesReplaceIt()
    {
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));
        var observation = Observation(
            QuotaAuthorizationKind.DelegatedProviderLogin,
            bankedResets: null);
        var ready = State(QuotaRefreshStatus.Ready, observation: observation);

        popup.Update(ready, isEnabled: true);
        var initialWindows = popup.Windows;
        popup.Update(ready, isEnabled: true);
        Assert.Same(initialWindows, popup.Windows);

        var refreshing = State(QuotaRefreshStatus.Refreshing, observation: observation);
        popup.Update(refreshing, isEnabled: true);
        Assert.NotSame(initialWindows, popup.Windows);
        Assert.True(popup.HasHistoricalWindows);
    }

    [Fact]
    public void DerivedNotificationsFireWhenTextAndContextChange()
    {
        var popup = new QuotaPopupViewModel(new ManualTimeProvider(Start));
        var changes = new List<string?>();
        popup.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        var emptyObservation = Observation(
            QuotaAuthorizationKind.LocalCapture,
            new BankedResets(0, null),
            includeWindow: false);
        popup.Update(State(QuotaRefreshStatus.Ready, observation: emptyObservation), isEnabled: true);

        Assert.Contains(nameof(QuotaPopupViewModel.StatusTone), changes);
        Assert.Contains(nameof(QuotaPopupViewModel.HasBankedResets), changes);
        Assert.Contains(nameof(QuotaPopupViewModel.IsLocalCapture), changes);
        Assert.Contains(nameof(QuotaPopupViewModel.HasUnverifiedContext), changes);
        Assert.Contains(nameof(QuotaPopupViewModel.HasWindowsSummary), changes);
        Assert.Contains(nameof(QuotaPopupViewModel.HasSource), changes);
        Assert.Contains(nameof(QuotaPopupViewModel.HasObservation), changes);

        changes.Clear();
        var historicalState = State(
            QuotaRefreshStatus.Stale,
            isStale: true,
            isExplicitManual: true,
            observation: Observation(
                QuotaAuthorizationKind.LocalCapture,
                new BankedResets(0, null)));
        popup.Update(historicalState, isEnabled: true);

        Assert.Contains(nameof(QuotaPopupViewModel.StatusTone), changes);
        Assert.Contains(nameof(QuotaPopupViewModel.HasHistoricalWindows), changes);
        Assert.Contains(nameof(QuotaPopupViewModel.IsExplicitManual), changes);
        Assert.Contains(nameof(QuotaPopupViewModel.HasUnverifiedContext), changes);
        Assert.Contains(nameof(QuotaPopupViewModel.HasWindowsSummary), changes);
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

    internal static QuotaObservation Observation(
        QuotaAuthorizationKind authorizationKind,
        BankedResets? bankedResets,
        bool includeWindow = true) =>
        new(
            new QuotaAccount(
                QuotaAccountId.New(),
                new ProviderId("fake"),
                "Work account",
                authorizationKind),
            new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
            Start,
            Start,
            includeWindow
                ? new[]
                {
                    new QuotaWindow(
                        "weekly",
                        "Weekly",
                        QuotaWindowDirection.Consumed,
                        QuotaWindowValueKind.Percent,
                        23m,
                        unit: null,
                        Start.AddHours(1),
                        TimeSpan.FromDays(7)),
                }
                : Array.Empty<QuotaWindow>(),
            bankedResets,
            "Plus",
            QuotaObservationTimeBasis.ProviderSource);
}
