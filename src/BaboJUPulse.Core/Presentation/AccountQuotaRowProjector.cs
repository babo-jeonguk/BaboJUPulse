using System.Globalization;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

internal sealed record AccountQuotaMeterSlot(
    string Label,
    double? UsedPercent,
    string PercentText,
    PresentationTone Tone);

internal sealed record AccountQuotaRowProjection(
    string ProviderName,
    string CompactProviderName,
    string StatusText,
    PresentationTone StatusTone,
    bool HasUnverifiedContext,
    bool IsEnabled,
    bool IsDisabled,
    bool CanRefresh,
    bool CanRebind,
    bool CanReplaceKey,
    bool ShowTwinMeters,
    AccountQuotaMeterSlot Primary,
    AccountQuotaMeterSlot Secondary,
    string Plan,
    string ContextNote,
    string WindowsText,
    string LastSyncText);

/// <summary>
/// Projects one account state into the compact twin-window row model and per-row
/// capability flags without assuming provider-specific window keys.
/// </summary>
internal static class AccountQuotaRowProjector
{
    private const string EmptySlotText = "—";
    private const string PrimaryDefaultLabel = "5h";
    private const string SecondaryDefaultLabel = "7d";

    internal static AccountQuotaRowProjection Project(
        QuotaAccountState state,
        bool isEnabled,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);

        var authorizationKind = state.Account.AuthorizationKind;
        var isManual = state.RequiresManualRefreshConfirmation;
        var meters = ProjectMeters(state, isEnabled, now);
        var observation = state.Observation;
        return new AccountQuotaRowProjection(
            ProviderDisplayName.Format(state.Account.ProviderId),
            ProviderDisplayName.FormatCompact(state.Account.ProviderId),
            QuotaPresentationPolicy.FormatCompactAccountStatus(state, isEnabled),
            QuotaPresentationPolicy.GetAccountStatusTone(state, isEnabled),
            QuotaPresentationPolicy.HasUnverifiedContext(state),
            IsEnabled: isEnabled,
            IsDisabled: !isEnabled,
            CanRefresh: isEnabled && state.CanRequestManualRefresh,
            CanRebind: authorizationKind == QuotaAuthorizationKind.DelegatedProviderLogin && !isManual,
            CanReplaceKey: authorizationKind == QuotaAuthorizationKind.UserSuppliedKey,
            meters.ShowTwinMeters,
            meters.Primary,
            meters.Secondary,
            observation?.PlanLabel ?? string.Empty,
            ProjectContextNote(authorizationKind, isManual),
            ProjectWindowsText(observation, now),
            ProjectLastSyncText(observation));
    }

    private static AccountQuotaMeterProjection ProjectMeters(
        QuotaAccountState state,
        bool isEnabled,
        DateTimeOffset now)
    {
        var observation = state.Observation;
        if (observation is null)
        {
            return EmptyMeters(showTwinMeters: false);
        }

        var percentWindows = SelectPercentWindows(observation.Windows);
        if (percentWindows.Count == 0)
        {
            return EmptyMeters(showTwinMeters: false);
        }

        var allowMeters = QuotaPresentationPolicy.CanShowCurrentMeters(state, isEnabled);
        var selection = SelectWindows(percentWindows);
        var primary = FormatSlot(selection.Primary, PrimaryDefaultLabel, allowMeters, now);
        var secondary = FormatSlot(selection.Secondary, SecondaryDefaultLabel, allowMeters, now);
        var hasCurrentWindow = allowMeters &&
            percentWindows.Any(window => !IsExpired(window, now));
        return new AccountQuotaMeterProjection(hasCurrentWindow, primary, secondary);
    }

    private static AccountQuotaMeterProjection EmptyMeters(bool showTwinMeters) =>
        new(
            showTwinMeters,
            new AccountQuotaMeterSlot(PrimaryDefaultLabel, null, EmptySlotText, PresentationTone.Stale),
            new AccountQuotaMeterSlot(SecondaryDefaultLabel, null, EmptySlotText, PresentationTone.Stale));

    private static List<QuotaWindow> SelectPercentWindows(IReadOnlyList<QuotaWindow> windows)
    {
        var result = new List<QuotaWindow>(windows.Count);
        foreach (var window in windows)
        {
            if (window.ValueKind == QuotaWindowValueKind.Percent)
            {
                result.Add(window);
            }
        }

        return result;
    }

    private static WindowSelection SelectWindows(List<QuotaWindow> windows)
    {
        var assigned = new bool[windows.Count];
        var primaryIndex = FindFirst(windows, assigned, IsPrimaryLike);
        if (primaryIndex >= 0)
        {
            assigned[primaryIndex] = true;
        }

        var secondaryIndex = FindFirst(windows, assigned, IsSecondaryLike);
        if (secondaryIndex >= 0)
        {
            assigned[secondaryIndex] = true;
        }

        var primary = primaryIndex >= 0 ? windows[primaryIndex] : null;
        var secondary = secondaryIndex >= 0 ? windows[secondaryIndex] : null;
        for (var index = 0; index < windows.Count; index++)
        {
            if (assigned[index])
            {
                continue;
            }

            if (primary is null)
            {
                primary = windows[index];
                assigned[index] = true;
            }
            else if (secondary is null)
            {
                secondary = windows[index];
                assigned[index] = true;
            }
            else
            {
                break;
            }
        }

        return new WindowSelection(primary, secondary);
    }

    private static int FindFirst(
        List<QuotaWindow> windows,
        bool[] assigned,
        Func<QuotaWindow, bool> predicate)
    {
        for (var index = 0; index < windows.Count; index++)
        {
            if (!assigned[index] && predicate(windows[index]))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool IsPrimaryLike(QuotaWindow window) =>
        window.Duration is { } duration
            ? duration <= TimeSpan.FromHours(24)
            : ContainsAny(window, "5h", "primary", "session");

    private static bool IsSecondaryLike(QuotaWindow window) =>
        window.Duration is { } duration
            ? duration > TimeSpan.FromHours(24)
            : ContainsAny(window, "7d", "week", "secondary");

    private static bool ContainsAny(QuotaWindow window, params string[] tokens)
    {
        foreach (var token in tokens)
        {
            if (Contains(window.Key, token) ||
                (window.Label is not null && Contains(window.Label, token)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Contains(string text, string token) =>
        text.Contains(token, StringComparison.OrdinalIgnoreCase);

    private static bool IsExpired(QuotaWindow window, DateTimeOffset now) =>
        window.ResetsAt is { } reset && reset <= now;

    private static AccountQuotaMeterSlot FormatSlot(
        QuotaWindow? window,
        string defaultLabel,
        bool allowMeters,
        DateTimeOffset now)
    {
        if (window is null)
        {
            return new AccountQuotaMeterSlot(defaultLabel, null, EmptySlotText, PresentationTone.Stale);
        }

        var label = FormatWindowLabel(window, defaultLabel);
        if (IsExpired(window, now))
        {
            return new AccountQuotaMeterSlot(label, null, "Expired", PresentationTone.Stale);
        }

        if (!allowMeters || window.ValueKind != QuotaWindowValueKind.Percent)
        {
            return new AccountQuotaMeterSlot(label, null, EmptySlotText, PresentationTone.Stale);
        }

        var used = window.Direction == QuotaWindowDirection.Consumed
            ? (double)window.Value
            : 100d - (double)window.Value;
        var normalized = MetricPercentage.Normalize(used) ?? 0d;
        var percentText = string.Create(CultureInfo.CurrentCulture, $"{Math.Round(normalized):0}%");
        return new AccountQuotaMeterSlot(
            label,
            normalized,
            percentText,
            UsageColorScale.GetTone(normalized));
    }

    private static string FormatWindowLabel(QuotaWindow window, string fallback)
    {
        if (window.Duration is { } duration)
        {
            if (duration <= TimeSpan.FromHours(24) &&
                duration.TotalHours >= 1d &&
                duration.TotalMinutes % 60d == 0d)
            {
                return string.Create(CultureInfo.CurrentCulture, $"{duration.TotalHours:0}h");
            }

            if (duration.TotalDays >= 1d && duration.TotalHours % 24d == 0d)
            {
                return string.Create(CultureInfo.CurrentCulture, $"{duration.TotalDays:0}d");
            }

            if (duration.TotalHours >= 1d)
            {
                return string.Create(CultureInfo.CurrentCulture, $"{duration.TotalHours:0}h");
            }

            return string.Create(CultureInfo.CurrentCulture, $"{duration.TotalMinutes:0}m");
        }

        if (!string.IsNullOrWhiteSpace(window.Label))
        {
            return window.Label;
        }

        return string.IsNullOrWhiteSpace(window.Key) ? fallback : window.Key;
    }

    private static string ProjectContextNote(QuotaAuthorizationKind authorizationKind, bool isManual)
    {
        if (isManual)
        {
            return "Unverified current CLI sign-in context; subscription identity is not verified.";
        }

        return authorizationKind == QuotaAuthorizationKind.LocalCapture
            ? "Unverified local capture context; subscription identity is not verified."
            : string.Empty;
    }

    private static string ProjectWindowsText(QuotaObservation? observation, DateTimeOffset now)
    {
        if (observation is null || observation.Windows.Count == 0)
        {
            return string.Empty;
        }

        var lines = new List<string>(observation.Windows.Count);
        foreach (var window in observation.Windows)
        {
            var view = QuotaWindowView.From(window, now);
            lines.Add($"{view.Label}: {view.ValueText} · {view.ResetText}");
        }

        return string.Join("\n", lines);
    }

    private static string ProjectLastSyncText(QuotaObservation? observation) =>
        observation is null
            ? "Last sync: Never received"
            : string.Create(CultureInfo.CurrentCulture, $"Last sync: {observation.AcquiredAt.ToLocalTime():g}");

    private sealed record AccountQuotaMeterProjection(
        bool ShowTwinMeters,
        AccountQuotaMeterSlot Primary,
        AccountQuotaMeterSlot Secondary);

    private sealed record WindowSelection(QuotaWindow? Primary, QuotaWindow? Secondary);
}
