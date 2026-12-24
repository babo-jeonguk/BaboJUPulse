using System.Globalization;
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
        Assert.Contains("5h: 80% used", item.TooltipText, StringComparison.Ordinal);
        Assert.Contains("7d: 90% used", item.TooltipText, StringComparison.Ordinal);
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
    public void CurrentRowTooltipShowsOnlyTheLimits()
    {
        var item = new AccountListItemViewModel(QuotaAccountId.New(), new ManualTimeProvider(Start));
        QuotaWindow[] windows =
        [
            Window("5h", "5h", QuotaWindowDirection.Consumed, 68m, TimeSpan.FromHours(5), Start.AddHours(3)),
            Window("7d", "7d", QuotaWindowDirection.Consumed, 29m, TimeSpan.FromDays(7), Start.AddDays(5)),
        ];
        var limits = string.Create(
            CultureInfo.CurrentCulture,
            $"5h: 68% used · Resets {Start.AddHours(3).ToLocalTime():g}\n7d: 29% used · Resets {Start.AddDays(5).ToLocalTime():g}");

        item.Update(CreateState(alias: "Work", plan: "Plus", windows: windows), isEnabled: true);
        Assert.Equal(limits, item.TooltipText);

        item.Update(CreateState(windows: windows, isExplicitManual: true), isEnabled: true);
        Assert.Equal($"{limits}\nCurrent (unverified)", item.TooltipText);
    }

    [Theory]
    [InlineData(QuotaRefreshStatus.AuthRequired, false, true, "Sign-in required")]
    [InlineData(QuotaRefreshStatus.Ready, true, true, "Stale")]
    [InlineData(QuotaRefreshStatus.Ready, false, false, "Disabled")]
    public void RowTooltipWithoutCurrentValuesStartsWithTheReason(
        QuotaRefreshStatus status,
        bool isStale,
        bool isEnabled,
        string expected)
    {
        var item = new AccountListItemViewModel(QuotaAccountId.New(), new ManualTimeProvider(Start));
        var window = Window("5h", "5h", QuotaWindowDirection.Consumed, 68m, TimeSpan.FromHours(5), Start.AddHours(3));

        item.Update(CreateState(status: status, isStale: isStale, windows: [window]), isEnabled);

        var lines = item.TooltipText.Split('\n');
        Assert.Equal(expected, lines[0]);
        Assert.StartsWith("5h: 68% used", lines[1], StringComparison.Ordinal);
        Assert.Equal(LastSyncAtStart(), lines[2]);
        Assert.Equal(3, lines.Length);
    }

    [Fact]
    public void AntigravitySignInFailureSaysWhatToDo()
    {
        var item = new AccountListItemViewModel(QuotaAccountId.New(), new ManualTimeProvider(Start));

        item.Update(
            CreateState(
                providerId: "antigravity",
                status: QuotaRefreshStatus.AuthRequired,
                isExplicitManual: true,
                hasObservation: false),
            isEnabled: true);

        Assert.Equal("Sign-in required", item.StatusText);
        Assert.StartsWith(
            "Sign in with agy, then remove this account and add it again.\n",
            item.TooltipText,
            StringComparison.Ordinal);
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

    [Theory]
    [InlineData(QuotaRefreshStatus.AuthRequired, QuotaFailureKind.AuthRequired, "Sign-in required", "Sign in to Claude Code with this folder. Then disable and enable monitoring.")]
    [InlineData(QuotaRefreshStatus.Unsupported, QuotaFailureKind.Unsupported, "Claude Code not found", "Install claude.exe for Windows. Then disable and enable monitoring.")]
    [InlineData(QuotaRefreshStatus.NoSubscriptionQuota, QuotaFailureKind.NoSubscriptionQuota, "No subscription quota", "Claude Code reports no plan limits.")]
    [InlineData(QuotaRefreshStatus.TransientFailure, QuotaFailureKind.Transient, "Retrying", "Couldn't read limits from Claude Code.")]
    [InlineData(QuotaRefreshStatus.Malformed, QuotaFailureKind.Malformed, "Malformed", "Couldn't read limits from Claude Code.")]
    [InlineData(QuotaRefreshStatus.AccountMismatch, QuotaFailureKind.AccountMismatch, "Account mismatch", "Remove this account and add it again")]
    public void ClaudeCodeFailureSaysWhatToDo(
        QuotaRefreshStatus status,
        QuotaFailureKind failureKind,
        string expectedStatus,
        string expectedHelp)
    {
        var item = new AccountListItemViewModel(QuotaAccountId.New(), new ManualTimeProvider(Start));

        item.Update(
            CreateState(
                authorizationKind: QuotaAuthorizationKind.DelegatedProviderLogin,
                providerId: "claude-code",
                status: status,
                suspended: status is QuotaRefreshStatus.AuthRequired or QuotaRefreshStatus.Unsupported,
                hasObservation: false,
                failureKind: failureKind),
            isEnabled: true);

        Assert.Equal(expectedStatus, item.StatusText);
        Assert.Contains(expectedHelp, item.TooltipText, StringComparison.Ordinal);
        Assert.False(item.CanRebind);
    }

    [Theory]
    [InlineData(QuotaAuthorizationKind.LocalCapture, "Re-add account", "Remove this account and add it again")]
    [InlineData(QuotaAuthorizationKind.DelegatedProviderLogin, "Context unavailable", "This folder is not available. Then enable monitoring.")]
    public void OnlyAnAccountFromAnEarlierReleaseMustBeAddedAgain(
        QuotaAuthorizationKind authorizationKind,
        string expectedStatus,
        string expectedHelp)
    {
        var item = new AccountListItemViewModel(QuotaAccountId.New(), new ManualTimeProvider(Start));

        item.Update(
            CreateState(
                authorizationKind: authorizationKind,
                providerId: "claude-code",
                status: QuotaRefreshStatus.ContextUnavailable,
                suspended: true,
                hasObservation: false),
            isEnabled: false);

        Assert.Equal(expectedStatus, item.StatusText);
        Assert.Contains(expectedHelp, item.TooltipText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("codex", QuotaAuthorizationKind.LocalCapture)]
    [InlineData("opencode-go", QuotaAuthorizationKind.UserSuppliedKey)]
    [InlineData("antigravity", QuotaAuthorizationKind.LocalCapture)]
    public void ProvidersWithoutDataShowWaiting(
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

        time.Advance(TimeSpan.FromHours(1));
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

    private static string LastSyncAtStart() =>
        string.Create(CultureInfo.CurrentCulture, $"Last sync: {Start.ToLocalTime():g}");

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
                observedAt: Start.AddHours(-2),
                acquiredAt: Start,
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
