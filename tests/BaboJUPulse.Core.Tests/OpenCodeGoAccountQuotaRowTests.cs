using System.Globalization;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Tests;

public sealed class OpenCodeGoAccountQuotaRowTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(true, true, true, 40d, 60d, 95d)]
    [InlineData(false, true, true, null, 60d, 95d)]
    [InlineData(true, false, true, 40d, null, 95d)]
    [InlineData(true, true, false, 40d, 60d, null)]
    [InlineData(false, false, true, null, null, 95d)]
    [InlineData(false, false, false, null, null, null)]
    public void OpenCodeGoUsesExactKeysForEachQuotaSlot(
        bool hasRolling,
        bool hasWeekly,
        bool hasMonthly,
        double? expectedPrimary,
        double? expectedSecondary,
        double? expectedMonthly)
    {
        var windows = new List<QuotaWindow>
        {
            Window("MONTHLY", "Primary", QuotaWindowDirection.Consumed, 10m, TimeSpan.FromHours(5), Start.AddHours(1)),
        };
        if (hasMonthly)
        {
            windows.Add(MonthlyWindow(95m));
        }

        if (hasWeekly)
        {
            windows.Add(Window("weekly", "weekly", QuotaWindowDirection.Consumed, 60m, TimeSpan.FromDays(7), Start.AddDays(1)));
        }

        if (hasRolling)
        {
            windows.Add(Window("rolling", "rolling", QuotaWindowDirection.Consumed, 40m, TimeSpan.FromHours(5), Start.AddHours(1)));
        }

        var state = OpenCodeGoState([.. windows]);
        var item = new AccountListItemViewModel(state.Account.AccountId, new ManualTimeProvider(Start));
        item.Update(state, isEnabled: true);

        Assert.Equal(expectedPrimary.HasValue || expectedSecondary.HasValue || expectedMonthly.HasValue, item.ShowTwinMeters);
        Assert.Equal("5h", item.PrimaryWindowLabel);
        Assert.Equal(expectedPrimary, item.PrimaryUsedPercent);
        Assert.Equal(hasRolling ? "40%" : "—", item.PrimaryPercentText);
        Assert.Equal("7d", item.SecondaryWindowLabel);
        Assert.Equal(expectedSecondary, item.SecondaryUsedPercent);
        Assert.Equal(hasWeekly ? "60%" : "—", item.SecondaryPercentText);
        Assert.True(item.ShowMonthlyQuota);
        var monthly = Assert.IsType<MonthlyQuotaMeter>(item.MonthlyQuota);
        Assert.Equal("1mo", monthly.Label);
        Assert.Equal(expectedMonthly, monthly.UsedPercent);
        Assert.Equal(hasMonthly ? "95%" : "—", monthly.PercentText);
        Assert.Contains(hasMonthly ? "95% used" : "Monthly quota unavailable", item.AccessibleHelpText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "0%", "Monthly quota: 0% used", PresentationTone.Normal)]
    [InlineData(95, "95%", "Monthly quota: 95% used", PresentationTone.Critical)]
    [InlineData(100, "100%", "Monthly quota: 100% used", PresentationTone.Critical)]
    public void OpenCodeGoMonthlyShowsUsageInTheRowAndDetails(
        int used,
        string expectedText,
        string expectedDetail,
        PresentationTone expectedTone)
    {
        var state = OpenCodeGoState(MonthlyWindow(used));
        var item = new AccountListItemViewModel(state.Account.AccountId, new ManualTimeProvider(Start));
        item.Update(state, isEnabled: true);

        var monthly = Assert.IsType<MonthlyQuotaMeter>(item.MonthlyQuota);
        Assert.True(monthly.HasMeter);
        Assert.Equal((double)used, monthly.UsedPercent);
        Assert.Equal(expectedText, monthly.PercentText);
        Assert.Equal(expectedTone, monthly.Tone);
        AssertMonthlyDetails(item, expectedDetail, "Reset time unavailable");
    }

    [Theory]
    [InlineData(QuotaWindowDirection.Remaining, 12.5d)]
    [InlineData(QuotaWindowDirection.Consumed, 87.5d)]
    public void OpenCodeGoMonthlyShowsTheSameUsageForEitherReportedDirection(
        QuotaWindowDirection direction,
        double value)
    {
        var window = MonthlyWindow((decimal)value, Start.AddDays(2), direction);
        var state = OpenCodeGoState(window);
        var item = new AccountListItemViewModel(state.Account.AccountId, new ManualTimeProvider(Start));
        item.Update(state, isEnabled: true);

        var monthly = Assert.IsType<MonthlyQuotaMeter>(item.MonthlyQuota);
        Assert.Equal(87.5d, monthly.UsedPercent);
        Assert.Equal("88%", monthly.PercentText);
        Assert.Equal(PresentationTone.Critical, monthly.Tone);
        var expectedDetail = string.Create(CultureInfo.CurrentCulture, $"Monthly quota: {87.5m:0.#}% used");
        AssertMonthlyDetails(item, expectedDetail, ResetDetail(window, Start));
    }

    [Fact]
    public void MonthlyAmountIsUnavailableForOpenCodeGoAndOtherProvidersKeepTheirLayouts()
    {
        var amount = new QuotaWindow(
            "monthly", "Monthly", QuotaWindowDirection.Consumed, QuotaWindowValueKind.Amount, 15m, "units",
            Start.AddDays(2), duration: null);
        var go = OpenCodeGoState(amount);
        var goRow = new AccountListItemViewModel(go.Account.AccountId, new ManualTimeProvider(Start));
        goRow.Update(go, isEnabled: true);

        Assert.False(goRow.ShowTwinMeters);
        var monthly = Assert.IsType<MonthlyQuotaMeter>(goRow.MonthlyQuota);
        Assert.False(monthly.HasMeter);
        Assert.Equal("—", monthly.PercentText);
        Assert.Contains("Monthly quota unavailable", goRow.AccessibleHelpText, StringComparison.Ordinal);
        Assert.DoesNotContain("15 units", goRow.TooltipText, StringComparison.Ordinal);

        var other = TestState("codex", "OpenCode Go", [MonthlyWindow(65m)]);
        var otherRow = new AccountListItemViewModel(other.Account.AccountId, new ManualTimeProvider(Start));
        otherRow.Update(other, isEnabled: true);

        Assert.True(otherRow.ShowTwinMeters);
        Assert.Equal(65d, otherRow.PrimaryUsedPercent);
        Assert.Null(otherRow.SecondaryUsedPercent);
        Assert.False(otherRow.ShowMonthlyQuota);
        Assert.Null(otherRow.MonthlyQuota);
        Assert.Empty(otherRow.AccessibleHelpText);
    }

    [Fact]
    public void AnUpdateExpiresOpenCodeGoMonthlyAtTheReportedResetTime()
    {
        var time = new ManualTimeProvider(Start);
        var list = new AccountListViewModel(time);
        var window = MonthlyWindow(95m, Start.AddHours(1));
        var state = OpenCodeGoState(window);
        list.Update(state.Account.AccountId, state, isEnabled: true);
        var item = Assert.Single(list.Items);

        time.Advance(TimeSpan.FromHours(1));
        list.Update(state.Account.AccountId, state, isEnabled: true);

        Assert.False(item.ShowTwinMeters);
        Assert.True(item.ShowMonthlyQuota);
        var monthly = Assert.IsType<MonthlyQuotaMeter>(item.MonthlyQuota);
        Assert.False(monthly.HasMeter);
        Assert.Equal("Expired", monthly.PercentText);
        Assert.Equal(PresentationTone.Stale, monthly.Tone);
        AssertMonthlyDetails(item, "Monthly quota expired", ResetDetail(window, time.GetUtcNow()));
        Assert.DoesNotContain("95% used", item.TooltipText, StringComparison.Ordinal);
        Assert.Contains(item.StatusText, item.TooltipText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANewObservationClearsMissingMonthlyDataAndNotifiesBindings(bool removeObservation)
    {
        var window = MonthlyWindow(95m, Start.AddDays(2));
        var state = OpenCodeGoState(window);
        var item = new AccountListItemViewModel(state.Account.AccountId, new ManualTimeProvider(Start));
        item.Update(state, isEnabled: true);
        var notifications = TrackNotifications(item);
        var withoutMonthly = removeObservation ? null : CreateObservation(state.Account, []);

        item.Update(state with { Observation = withoutMonthly }, isEnabled: true);

        Assert.True(item.ShowMonthlyQuota);
        Assert.False(Assert.IsType<MonthlyQuotaMeter>(item.MonthlyQuota).HasMeter);
        Assert.Contains("Monthly quota unavailable", item.AccessibleHelpText, StringComparison.Ordinal);
        Assert.DoesNotContain("95% used", item.TooltipText, StringComparison.Ordinal);
        Assert.DoesNotContain(ResetDetail(window, Start), item.TooltipText, StringComparison.Ordinal);
        Assert.Contains(nameof(AccountListItemViewModel.MonthlyQuota), notifications);
        Assert.Contains(nameof(AccountListItemViewModel.AccessibleHelpText), notifications);
        Assert.Contains(nameof(AccountListItemViewModel.TooltipText), notifications);

        item.Update(state, isEnabled: true);

        Assert.Equal(95d, item.MonthlyQuota?.UsedPercent);
        Assert.Contains(ResetDetail(window, Start), item.AccessibleHelpText, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(QuotaRefreshStatus.Ready, true, true, "Stale")]
    [InlineData(QuotaRefreshStatus.Ready, false, false, "Disabled")]
    [InlineData(QuotaRefreshStatus.AuthRequired, false, true, "Sign-in required")]
    [InlineData(QuotaRefreshStatus.TransientFailure, false, true, "Retrying")]
    public void IneligibleOpenCodeGoRowsClearMonthlyCurrentValueAndReset(
        QuotaRefreshStatus status,
        bool isStale,
        bool isEnabled,
        string expectedStatus)
    {
        var window = MonthlyWindow(95m, Start.AddDays(2));
        var state = OpenCodeGoState(window);
        var item = new AccountListItemViewModel(state.Account.AccountId, new ManualTimeProvider(Start));
        item.Update(state, isEnabled: true);

        item.Update(state with { Status = status, IsStale = isStale }, isEnabled);

        Assert.False(item.ShowTwinMeters);
        Assert.True(item.ShowMonthlyQuota);
        var monthly = Assert.IsType<MonthlyQuotaMeter>(item.MonthlyQuota);
        Assert.False(monthly.HasMeter);
        Assert.Equal("—", monthly.PercentText);
        Assert.Equal(expectedStatus, item.StatusText);
        Assert.Contains(expectedStatus, item.AccessibleName, StringComparison.Ordinal);
        Assert.Contains("Monthly quota unavailable", item.AccessibleHelpText, StringComparison.Ordinal);
        Assert.DoesNotContain("95% used", item.AccessibleHelpText, StringComparison.Ordinal);
        Assert.DoesNotContain("95% used", item.TooltipText, StringComparison.Ordinal);
        AssertMonthlyResetIsHidden(item, window);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void DisabledOrSuspendedOpenCodeGoRowsReportAnExpiredMonthlyWindowAsUnavailable(bool isEnabled, bool isSuspended)
    {
        var window = MonthlyWindow(95m, Start);
        var state = OpenCodeGoState(window) with { IsSuspended = isSuspended };
        var item = new AccountListItemViewModel(state.Account.AccountId, new ManualTimeProvider(Start));

        item.Update(state, isEnabled);

        var monthly = Assert.IsType<MonthlyQuotaMeter>(item.MonthlyQuota);
        Assert.False(monthly.HasMeter);
        Assert.Equal("—", monthly.PercentText);
        Assert.Contains("Monthly quota unavailable", item.AccessibleHelpText, StringComparison.Ordinal);
        AssertMonthlyResetIsHidden(item, window);
    }

    private static void AssertMonthlyDetails(AccountListItemViewModel item, string detail, string reset)
    {
        Assert.Contains(detail, item.AccessibleHelpText, StringComparison.Ordinal);
        Assert.Contains(reset, item.AccessibleHelpText, StringComparison.Ordinal);
        Assert.Contains(item.AccessibleHelpText, item.TooltipText, StringComparison.Ordinal);
        Assert.Single(item.TooltipText.Split('\n'), line => line.Contains("Monthly", StringComparison.Ordinal));
    }

    private static void AssertMonthlyResetIsHidden(AccountListItemViewModel item, QuotaWindow window)
    {
        var reset = ResetDetail(window, Start);
        Assert.DoesNotContain(reset, item.AccessibleHelpText, StringComparison.Ordinal);
        Assert.DoesNotContain(reset, item.TooltipText, StringComparison.Ordinal);
        var lastSync = string.Create(CultureInfo.CurrentCulture, $"Last sync: {Start.ToLocalTime():g}");
        Assert.Contains(lastSync, item.TooltipText, StringComparison.Ordinal);
    }

    private static List<string?> TrackNotifications(AccountListItemViewModel item)
    {
        var notifications = new List<string?>();
        item.PropertyChanged += (_, change) => notifications.Add(change.PropertyName);
        return notifications;
    }

    private static string ResetDetail(QuotaWindow window, DateTimeOffset now)
    {
        var reset = Assert.NotNull(window.ResetsAt);
        return reset <= now
            ? string.Create(CultureInfo.CurrentCulture, $"Reset time passed ({reset.ToLocalTime():g})")
            : string.Create(CultureInfo.CurrentCulture, $"Resets {reset.ToLocalTime():g}");
    }

    private static QuotaAccountState OpenCodeGoState(params QuotaWindow[] windows) =>
        TestState("opencode-go", "Work account", windows);

    private static QuotaAccountState TestState(string provider, string alias, QuotaWindow[] windows)
    {
        var account = new QuotaAccount(QuotaAccountId.New(), new ProviderId(provider), alias, QuotaAuthorizationKind.UserSuppliedKey);
        return new QuotaAccountState
        {
            Account = account,
            Status = QuotaRefreshStatus.Ready,
            Observation = CreateObservation(account, windows),
        };
    }

    private static QuotaObservation CreateObservation(QuotaAccount account, QuotaWindow[] windows) =>
        QuotaObservation.WithAcquisitionFallback(
            account, new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand), Start, windows, null, null);

    private static QuotaWindow MonthlyWindow(
        decimal value,
        DateTimeOffset? reset = null,
        QuotaWindowDirection direction = QuotaWindowDirection.Consumed) =>
        new("monthly", "Monthly", direction, QuotaWindowValueKind.Percent, value, null, reset, duration: null);

    private static QuotaWindow Window(
        string key,
        string label,
        QuotaWindowDirection direction,
        decimal value,
        TimeSpan duration,
        DateTimeOffset resetsAt) =>
        new(key, label, direction, QuotaWindowValueKind.Percent, value, null, resetsAt, duration);
}
