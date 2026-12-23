using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class AccountQuotaRowTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TwinWindowsProjectConsumedAndRemainingValuesIntoUsedPercentSlots()
    {
        var time = new ManualTimeProvider(Start);
        var item = new AccountListItemViewModel(QuotaAccountId.New(), time);
        var consumed = State(
            Window("5h", "5h", QuotaWindowDirection.Consumed, 68m, TimeSpan.FromHours(5), Start.AddHours(3)),
            Window("7d", "7d", QuotaWindowDirection.Consumed, 29m, TimeSpan.FromDays(7), Start.AddDays(5)));
        var remaining = State(
            Window("5h", "5h", QuotaWindowDirection.Remaining, 20m, TimeSpan.FromHours(5), Start.AddHours(3)),
            Window("7d", "7d", QuotaWindowDirection.Remaining, 10m, TimeSpan.FromDays(7), Start.AddDays(5)));

        item.Update(consumed, isEnabled: true);

        Assert.True(item.ShowTwinMeters);
        Assert.Equal("5h", item.PrimaryWindowLabel);
        Assert.True(item.HasPrimaryMeter);
        Assert.Equal(68d, item.PrimaryUsedPercent);
        Assert.Equal("68%", item.PrimaryPercentText);
        Assert.Equal(PresentationTone.Caution, item.PrimaryTone);
        Assert.Equal("7d", item.SecondaryWindowLabel);
        Assert.True(item.HasSecondaryMeter);
        Assert.Equal(29d, item.SecondaryUsedPercent);
        Assert.Equal("29%", item.SecondaryPercentText);
        Assert.Equal(PresentationTone.Normal, item.SecondaryTone);

        item.Update(remaining, isEnabled: true);

        Assert.Equal(80d, item.PrimaryUsedPercent);
        Assert.Equal("80%", item.PrimaryPercentText);
        Assert.Equal(PresentationTone.Caution, item.PrimaryTone);
        Assert.Equal(90d, item.SecondaryUsedPercent);
        Assert.Equal("90%", item.SecondaryPercentText);
        Assert.Equal(PresentationTone.Critical, item.SecondaryTone);
    }

    [Fact]
    public void SingleWindowLeavesTheOtherSlotExplicitlyMissing()
    {
        var time = new ManualTimeProvider(Start);
        var item = new AccountListItemViewModel(QuotaAccountId.New(), time);
        var state = State(
            Window("5h", "5h", QuotaWindowDirection.Consumed, 40m, TimeSpan.FromHours(5), Start.AddHours(3)));

        item.Update(state, isEnabled: true);

        Assert.True(item.ShowTwinMeters);
        Assert.Equal("40%", item.PrimaryPercentText);
        Assert.Equal("7d", item.SecondaryWindowLabel);
        Assert.Null(item.SecondaryUsedPercent);
        Assert.False(item.HasSecondaryMeter);
        Assert.Equal("—", item.SecondaryPercentText);
        Assert.Equal(PresentationTone.Stale, item.SecondaryTone);
    }

    [Fact]
    public void ExpiredWindowIsExplicitAndAloneDoesNotShowTwinMeters()
    {
        var time = new ManualTimeProvider(Start);
        var item = new AccountListItemViewModel(QuotaAccountId.New(), time);
        var mixed = State(
            Window("5h", "5h", QuotaWindowDirection.Consumed, 68m, TimeSpan.FromHours(5), Start.AddMinutes(-1)),
            Window("7d", "7d", QuotaWindowDirection.Consumed, 29m, TimeSpan.FromDays(7), Start.AddDays(5)));

        item.Update(mixed, isEnabled: true);

        Assert.True(item.ShowTwinMeters);
        Assert.Null(item.PrimaryUsedPercent);
        Assert.False(item.HasPrimaryMeter);
        Assert.Equal("Expired", item.PrimaryPercentText);
        Assert.Equal(PresentationTone.Stale, item.PrimaryTone);
        Assert.Equal(29d, item.SecondaryUsedPercent);

        var expiredOnly = State(
            Window("5h", "5h", QuotaWindowDirection.Consumed, 68m, TimeSpan.FromHours(5), Start.AddMinutes(-1)));
        item.Update(expiredOnly, isEnabled: true);

        Assert.False(item.ShowTwinMeters);
        Assert.Equal("Expired", item.PrimaryPercentText);
        Assert.Equal("—", item.SecondaryPercentText);
    }

    [Fact]
    public void StaleDisabledAndAuthRequiredStatesHideTwinMeters()
    {
        var time = new ManualTimeProvider(Start);
        var item = new AccountListItemViewModel(QuotaAccountId.New(), time);
        var windows = new[]
        {
            Window("5h", "5h", QuotaWindowDirection.Consumed, 68m, TimeSpan.FromHours(5), Start.AddHours(3)),
            Window("7d", "7d", QuotaWindowDirection.Consumed, 29m, TimeSpan.FromDays(7), Start.AddDays(5)),
        };

        item.Update(CreateState(isStale: true, windows: windows), isEnabled: true);
        Assert.False(item.ShowTwinMeters);
        Assert.Null(item.PrimaryUsedPercent);
        Assert.Equal("—", item.PrimaryPercentText);
        Assert.Equal(PresentationTone.Stale, item.PrimaryTone);
        Assert.Equal("—", item.SecondaryPercentText);

        item.Update(CreateState(windows: windows), isEnabled: false);
        Assert.False(item.ShowTwinMeters);
        Assert.True(item.IsDisabled);
        Assert.False(item.IsEnabled);
        Assert.Equal("—", item.PrimaryPercentText);

        item.Update(CreateState(status: QuotaRefreshStatus.AuthRequired, windows: windows), isEnabled: true);
        Assert.False(item.ShowTwinMeters);
        Assert.Equal("—", item.PrimaryPercentText);
        Assert.Equal("—", item.SecondaryPercentText);
    }

    [Fact]
    public void TooltipIncludesIdentityPlanContextWindowsSyncAndStatus()
    {
        var time = new ManualTimeProvider(Start);
        var item = new AccountListItemViewModel(QuotaAccountId.New(), time);
        var state = CreateState(
            authorizationKind: QuotaAuthorizationKind.LocalCapture,
            providerId: "claude-code",
            alias: "Work",
            plan: "Max",
            windows:
            [
                Window("5h", "5h", QuotaWindowDirection.Consumed, 68m, TimeSpan.FromHours(5), Start.AddHours(3)),
                Window("7d", "7d", QuotaWindowDirection.Consumed, 29m, TimeSpan.FromDays(7), Start.AddDays(5)),
            ]);

        item.Update(state, isEnabled: true);

        Assert.Equal("Claude Code", item.CompactProviderName);
        Assert.Contains("unverified local context", item.ProviderName, StringComparison.Ordinal);
        var tooltip = item.TooltipText;
        Assert.Contains(item.ProviderName, tooltip, StringComparison.Ordinal);
        Assert.Contains("Work", tooltip, StringComparison.Ordinal);
        Assert.Contains("Plan: Max", tooltip, StringComparison.Ordinal);
        Assert.Contains("Unverified local capture context", tooltip, StringComparison.Ordinal);
        Assert.Contains("5h", tooltip, StringComparison.Ordinal);
        Assert.Contains("68% used", tooltip, StringComparison.Ordinal);
        Assert.Contains("7d", tooltip, StringComparison.Ordinal);
        Assert.Contains("29% used", tooltip, StringComparison.Ordinal);
        Assert.Contains("Resets ", tooltip, StringComparison.Ordinal);
        Assert.Contains("Last sync:", tooltip, StringComparison.Ordinal);
        Assert.Contains("Current", tooltip, StringComparison.Ordinal);
        Assert.Contains('\n', tooltip);
    }

    [Fact]
    public void PerRowCapabilitiesFollowAuthorizationKindAndEnablement()
    {
        var time = new ManualTimeProvider(Start);
        var item = new AccountListItemViewModel(QuotaAccountId.New(), time);

        item.Update(CreateState(canRequestManualRefresh: true), isEnabled: true);
        Assert.True(item.IsEnabled);
        Assert.False(item.IsDisabled);
        Assert.True(item.CanRefresh);
        Assert.True(item.CanRebind);
        Assert.False(item.CanReplaceKey);

        item.Update(
            CreateState(isExplicitManual: true, canRequestManualRefresh: false),
            isEnabled: true);
        Assert.False(item.CanRefresh);
        Assert.False(item.CanRebind);
        Assert.False(item.CanReplaceKey);

        item.Update(
            CreateState(
                authorizationKind: QuotaAuthorizationKind.UserSuppliedKey,
                canRequestManualRefresh: true),
            isEnabled: false);
        Assert.True(item.IsDisabled);
        Assert.False(item.IsEnabled);
        Assert.False(item.CanRefresh);
        Assert.False(item.CanRebind);
        Assert.True(item.CanReplaceKey);
    }

    [Fact]
    public void NeverReceivedClaudeCaptureIsNotConnectedAndOffersFinishSetup()
    {
        var time = new ManualTimeProvider(Start);
        var item = new AccountListItemViewModel(QuotaAccountId.New(), time);

        item.Update(
            CreateState(
                authorizationKind: QuotaAuthorizationKind.LocalCapture,
                providerId: "claude-code",
                status: QuotaRefreshStatus.WaitingForData,
                hasObservation: false,
                failureKind: QuotaFailureKind.NotAvailable),
            isEnabled: true);

        Assert.Equal("Not connected", item.StatusText);
        Assert.True(item.CanFinishSetup);

        item.Update(
            CreateState(
                authorizationKind: QuotaAuthorizationKind.LocalCapture,
                providerId: "claude-code",
                status: QuotaRefreshStatus.Refreshing,
                hasObservation: false,
                failureKind: QuotaFailureKind.NotAvailable),
            isEnabled: true);

        Assert.Equal("Not connected", item.StatusText);
        Assert.True(item.CanFinishSetup);
    }

    [Theory]
    [InlineData(QuotaRefreshStatus.WaitingForData)]
    [InlineData(QuotaRefreshStatus.Refreshing)]
    public void NeverReceivedClaudeCaptureLooksLikeAnyOtherAccountWhenDisabled(QuotaRefreshStatus status)
    {
        var item = new AccountListItemViewModel(QuotaAccountId.New(), new ManualTimeProvider(Start));

        item.Update(
            CreateState(
                authorizationKind: QuotaAuthorizationKind.LocalCapture,
                providerId: "claude-code",
                status: status,
                hasObservation: false,
                failureKind: QuotaFailureKind.NotAvailable),
            isEnabled: false);

        Assert.Equal("Disabled", item.StatusText);
        Assert.Equal(PresentationTone.Stale, item.StatusTone);
        Assert.False(item.CanFinishSetup);
    }

    [Fact]
    public void BeforeTheFirstReadAndReceiptWithoutWindowsDoNotShowNotConnected()
    {
        var time = new ManualTimeProvider(Start);
        var item = new AccountListItemViewModel(QuotaAccountId.New(), time);

        item.Update(
            CreateState(
                authorizationKind: QuotaAuthorizationKind.LocalCapture,
                providerId: "claude-code",
                status: QuotaRefreshStatus.Waiting,
                hasObservation: false),
            isEnabled: true);
        Assert.Equal("Waiting", item.StatusText);
        Assert.False(item.CanFinishSetup);

        item.Update(
            CreateState(
                authorizationKind: QuotaAuthorizationKind.LocalCapture,
                providerId: "claude-code",
                status: QuotaRefreshStatus.Ready,
                windows: []),
            isEnabled: true);
        Assert.Equal("Current", item.StatusText);
        Assert.False(item.CanFinishSetup);
    }

    [Theory]
    [InlineData(false, QuotaFailureKind.NotAvailable, QuotaRefreshStatus.WaitingForData, "Disabled")]
    [InlineData(true, null, QuotaRefreshStatus.Ready, "Stale")]
    [InlineData(false, QuotaFailureKind.Conflict, QuotaRefreshStatus.Conflict, "Conflict")]
    [InlineData(false, QuotaFailureKind.ContextUnavailable, QuotaRefreshStatus.ContextUnavailable, "Context unavailable")]
    [InlineData(false, QuotaFailureKind.BindingUnavailable, QuotaRefreshStatus.BindingUnavailable, "Binding unavailable")]
    [InlineData(false, QuotaFailureKind.AuthRequired, QuotaRefreshStatus.AuthRequired, "Sign-in required")]
    [InlineData(false, QuotaFailureKind.Transient, QuotaRefreshStatus.TransientFailure, "Retrying")]
    [InlineData(false, QuotaFailureKind.Malformed, QuotaRefreshStatus.Malformed, "Malformed")]
    public void DisabledStaleAndOtherFailuresKeepPriorityOverNotConnected(
        bool withObservation,
        QuotaFailureKind? failureKind,
        QuotaRefreshStatus status,
        string expected)
    {
        var time = new ManualTimeProvider(Start);
        var item = new AccountListItemViewModel(QuotaAccountId.New(), time);
        var windows = withObservation
            ? new[]
            {
                Window("5h", "5h", QuotaWindowDirection.Consumed, 40m, TimeSpan.FromHours(5), Start.AddHours(3)),
            }
            : null;

        item.Update(
            CreateState(
                authorizationKind: QuotaAuthorizationKind.LocalCapture,
                providerId: "claude-code",
                status: status,
                isStale: expected == "Stale",
                hasObservation: withObservation,
                failureKind: failureKind,
                windows: windows),
            isEnabled: expected != "Disabled");

        Assert.Equal(expected, item.StatusText);
        Assert.False(item.CanFinishSetup);
    }

    [Theory]
    [InlineData("codex", QuotaAuthorizationKind.LocalCapture)]
    [InlineData("opencode-go", QuotaAuthorizationKind.UserSuppliedKey)]
    [InlineData("antigravity", QuotaAuthorizationKind.LocalCapture)]
    public void OtherProvidersKeepTheirExistingWaitingTextAndNoFinishSetupAction(
        string providerId,
        QuotaAuthorizationKind authorizationKind)
    {
        var time = new ManualTimeProvider(Start);
        var item = new AccountListItemViewModel(QuotaAccountId.New(), time);

        item.Update(
            CreateState(
                authorizationKind: authorizationKind,
                providerId: providerId,
                status: QuotaRefreshStatus.WaitingForData,
                hasObservation: false,
                failureKind: QuotaFailureKind.NotAvailable),
            isEnabled: true);

        Assert.Equal("Waiting", item.StatusText);
        Assert.False(item.CanFinishSetup);
    }

    [Fact]
    public void RefreshTooltipUsesTryAgainLaterOnlyWhenWaitingHelps()
    {
        var item = new AccountListItemViewModel(QuotaAccountId.New(), new ManualTimeProvider(Start));

        item.Update(CreateState(canRequestManualRefresh: true), isEnabled: true);
        Assert.Equal("Refresh quota", item.RefreshTooltip);
        Assert.True(item.CanRefresh);

        item.Update(
            CreateState(status: QuotaRefreshStatus.Refreshing, canRequestManualRefresh: false),
            isEnabled: true);
        Assert.Equal("Try again later", item.RefreshTooltip);
        Assert.False(item.CanRefresh);

        item.Update(CreateState(canRequestManualRefresh: false), isEnabled: true);
        Assert.Equal("Try again later", item.RefreshTooltip);

        item.Update(CreateState(canRequestManualRefresh: false), isEnabled: false);
        Assert.Equal("Refresh quota", item.RefreshTooltip);

        item.Update(
            CreateState(
                status: QuotaRefreshStatus.AuthRequired,
                isExplicitManual: true,
                canRequestManualRefresh: false,
                suspended: true),
            isEnabled: true);
        Assert.Equal("Refresh quota", item.RefreshTooltip);
    }

    [Fact]
    public void OutcomePinSurvivesReprojectionAndPinsOnlyTheChosenRow()
    {
        var list = new AccountListViewModel(new ManualTimeProvider(Start));
        var firstId = QuotaAccountId.New();
        var secondId = QuotaAccountId.New();
        list.Update(firstId, CreateState(accountId: firstId, alias: "First"), isEnabled: true);
        list.Update(secondId, CreateState(accountId: secondId, alias: "Second"), isEnabled: true);
        var first = list.Items.Single(item => item.AccountId == firstId);
        var second = list.Items.Single(item => item.AccountId == secondId);

        list.PinOutcome(firstId);
        Assert.True(first.IsOutcomePinned);
        Assert.False(second.IsOutcomePinned);

        list.Update(
            firstId,
            CreateState(
                accountId: firstId,
                alias: "First",
                status: QuotaRefreshStatus.Refreshing,
                canRequestManualRefresh: false),
            isEnabled: true);
        Assert.True(first.IsOutcomePinned);

        list.ClearOutcomePin(firstId);
        Assert.False(first.IsOutcomePinned);

        list.PinOutcome(firstId);
        list.PinOutcome(secondId);
        list.ClearOutcomePins();
        Assert.False(first.IsOutcomePinned);
        Assert.False(second.IsOutcomePinned);
    }

    [Fact]
    public void AccountListRefreshUsesInjectedTimeForWindowExpiry()
    {
        var time = new ManualTimeProvider(Start);
        var list = new AccountListViewModel(time);
        var accountId = QuotaAccountId.New();
        list.Update(
            accountId,
            State(Window("5h", "5h", QuotaWindowDirection.Consumed, 68m, TimeSpan.FromHours(5), Start.AddHours(1))),
            isEnabled: true);

        var item = list.Items.Single();
        Assert.True(item.ShowTwinMeters);
        Assert.Equal("68%", item.PrimaryPercentText);

        time.Advance(TimeSpan.FromHours(2));
        list.Refresh();

        Assert.False(item.ShowTwinMeters);
        Assert.Equal("Expired", item.PrimaryPercentText);
    }

    [Theory]
    [InlineData("codex", "Codex")]
    [InlineData("claude-code", "Claude Code")]
    [InlineData("opencode-go", "OpenCode Go")]
    [InlineData("antigravity", "Antigravity")]
    public void CompactProviderNamesStayCrisp(string providerId, string expected)
    {
        Assert.Equal(expected, ProviderDisplayName.FormatCompact(new ProviderId(providerId)));
    }

    private static QuotaAccountState State(
        params QuotaWindow[] windows) =>
        CreateState(windows: windows);

    private static QuotaAccountState CreateState(
        QuotaAuthorizationKind authorizationKind = QuotaAuthorizationKind.DelegatedProviderLogin,
        QuotaRefreshStatus status = QuotaRefreshStatus.Ready,
        bool isStale = false,
        bool isExplicitManual = false,
        bool canRequestManualRefresh = true,
        bool suspended = false,
        string providerId = "codex",
        string alias = "Work account",
        string? plan = "Plus",
        QuotaWindow[]? windows = null,
        bool hasObservation = true,
        QuotaFailureKind? failureKind = null,
        QuotaAccountId? accountId = null)
    {
        var account = new QuotaAccount(
            accountId ?? QuotaAccountId.New(),
            new ProviderId(providerId),
            alias,
            authorizationKind);
        var observation = hasObservation
            ? new QuotaObservation(
                account,
                new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
                Start,
                Start,
                windows ?? [],
                null,
                plan,
                QuotaObservationTimeBasis.ProviderSource)
            : null;
        return new QuotaAccountState
        {
            Account = account,
            Observation = observation,
            Failure = failureKind is null ? null : new QuotaReadFailure(failureKind.Value),
            Status = status,
            IsStale = isStale,
            IsSuspended = suspended,
            IsExplicitManual = isExplicitManual,
            CanRequestManualRefresh = canRequestManualRefresh,
        };
    }

    private static QuotaWindow Window(
        string key,
        string label,
        QuotaWindowDirection direction,
        decimal value,
        TimeSpan duration,
        DateTimeOffset resetsAt) =>
        new(
            key,
            label,
            direction,
            QuotaWindowValueKind.Percent,
            value,
            unit: null,
            resetsAt,
            duration);
}
