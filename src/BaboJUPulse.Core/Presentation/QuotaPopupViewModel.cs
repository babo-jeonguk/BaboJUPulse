using System.ComponentModel;
using System.Globalization;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Shared quota presentation state. It renders provider-independent account and quota
/// fields and never inspects a provider type, protocol payload, or credential.
/// </summary>
public sealed class QuotaPopupViewModel : INotifyPropertyChanged
{
    private static readonly IReadOnlyList<QuotaWindowView> NoWindows = Array.Empty<QuotaWindowView>();

    private string _alias = string.Empty;
    private string _plan = string.Empty;
    private string _statusText = "Quota monitoring is off.";
    private string _lastSyncText = string.Empty;
    private string _observationText = string.Empty;
    private string _bankedResetsText = string.Empty;
    private string _sourceText = string.Empty;
    private string _noticeText = string.Empty;
    private string _accessibleName = "Quota monitoring is off";
    private IReadOnlyList<QuotaWindowView> _windows = NoWindows;
    private bool _isConfigured;
    private bool _isEnabled;
    private bool _canRefresh;
    private bool _isStale;
    private bool _isSuspended;
    private bool _canRebind;
    private bool _canReplaceKey;
    private bool _hasNotice;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Alias
    {
        get => _alias;
        private set => SetField(ref _alias, value);
    }

    public string Plan
    {
        get => _plan;
        private set => SetField(ref _plan, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetField(ref _statusText, value);
    }

    public string LastSyncText
    {
        get => _lastSyncText;
        private set => SetField(ref _lastSyncText, value);
    }

    public string ObservationText
    {
        get => _observationText;
        private set => SetField(ref _observationText, value);
    }

    public string BankedResetsText
    {
        get => _bankedResetsText;
        private set => SetField(ref _bankedResetsText, value);
    }

    public string SourceText
    {
        get => _sourceText;
        private set => SetField(ref _sourceText, value);
    }

    public string AccessibleName
    {
        get => _accessibleName;
        private set => SetField(ref _accessibleName, value);
    }

    public string NoticeText
    {
        get => _noticeText;
        private set => SetField(ref _noticeText, value);
    }

    public bool HasNotice
    {
        get => _hasNotice;
        private set => SetField(ref _hasNotice, value);
    }

    public IReadOnlyList<QuotaWindowView> Windows
    {
        get => _windows;
        private set => SetField(ref _windows, value);
    }

    public bool IsConfigured
    {
        get => _isConfigured;
        private set => SetField(ref _isConfigured, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        private set => SetField(ref _isEnabled, value);
    }

    public bool CanRefresh
    {
        get => _canRefresh;
        private set => SetField(ref _canRefresh, value);
    }

    public bool IsStale
    {
        get => _isStale;
        private set => SetField(ref _isStale, value);
    }

    public bool IsSuspended
    {
        get => _isSuspended;
        private set => SetField(ref _isSuspended, value);
    }

    public bool CanRebind
    {
        get => _canRebind;
        private set => SetField(ref _canRebind, value);
    }

    public bool CanReplaceKey
    {
        get => _canReplaceKey;
        private set => SetField(ref _canReplaceKey, value);
    }

    public void Update(QuotaAccountState? state, bool isEnabled)
    {
        if (state is null)
        {
            Clear();
            return;
        }

        if (state.Observation is not null ||
            state.Status is QuotaRefreshStatus.Waiting or QuotaRefreshStatus.Refreshing or QuotaRefreshStatus.Ready)
        {
            ClearNotice();
        }

        var observation = state.Observation;
        var windows = observation is null
            ? NoWindows
            : observation.Windows.Select(QuotaWindowView.From).ToArray();

        IsConfigured = true;
        IsEnabled = isEnabled;
        IsStale = state.IsStale;
        IsSuspended = state.IsSuspended;
        CanRefresh = isEnabled && state.CanRequestManualRefresh;
        CanRebind = state.Account.AuthorizationKind == QuotaAuthorizationKind.DelegatedProviderLogin;
        CanReplaceKey = state.Account.AuthorizationKind == QuotaAuthorizationKind.UserSuppliedKey;
        Alias = state.Account.Alias;
        Plan = observation?.PlanLabel ?? "Plan unavailable";
        LastSyncText = observation is null
            ? "Never synced"
            : string.Create(CultureInfo.CurrentCulture, $"Last sync {observation.AcquiredAt.ToLocalTime():g}");
        ObservationText = FormatObservation(observation);
        BankedResetsText = FormatBankedResets(observation?.BankedResets);
        SourceText = FormatSource(observation?.Source);
        StatusText = FormatStatus(state, isEnabled);
        if (!windows.SequenceEqual(_windows))
        {
            Windows = windows;
        }

        AccessibleName = BuildAccessibleName(state, isEnabled, windows.Count);
    }

    public void ShowUnavailable(string statusText)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(statusText);
        Clear();
        StatusText = statusText;
        AccessibleName = statusText;
    }

    public void ShowNotice(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        NoticeText = message;
        HasNotice = true;
    }

    public void ClearNotice()
    {
        NoticeText = string.Empty;
        HasNotice = false;
    }

    public void Clear()
    {
        IsConfigured = false;
        IsEnabled = false;
        IsStale = false;
        IsSuspended = false;
        CanRefresh = false;
        CanRebind = false;
        CanReplaceKey = false;
        Alias = string.Empty;
        Plan = string.Empty;
        StatusText = "Quota monitoring is off.";
        LastSyncText = string.Empty;
        ObservationText = string.Empty;
        BankedResetsText = string.Empty;
        SourceText = string.Empty;
        ClearNotice();
        Windows = NoWindows;
        AccessibleName = "Quota monitoring is off";
    }

    private static string FormatStatus(QuotaAccountState state, bool isEnabled)
    {
        if (!isEnabled &&
            state.Failure is null &&
            state.Status is not (QuotaRefreshStatus.BindingUnavailable or QuotaRefreshStatus.ActivationDeferred))
        {
            return state.Observation is null
                ? "Quota monitoring is paused."
                : "Quota monitoring is paused; the last verified snapshot is retained.";
        }

        var keyBased = state.Account.AuthorizationKind == QuotaAuthorizationKind.UserSuppliedKey;
        var status = state.Status switch
        {
            QuotaRefreshStatus.Waiting => "Waiting for the first quota read.",
            QuotaRefreshStatus.Refreshing => "Reading quota...",
            QuotaRefreshStatus.Ready => "Quota is current.",
            QuotaRefreshStatus.Stale => "Quota is stale; showing the last verified snapshot.",
            QuotaRefreshStatus.AuthRequired => keyBased
                ? "The provider rejected the saved key. Replace the key or remove the account."
                : "Provider sign-in is required. Sign in with the provider CLI, then rebind.",
            QuotaRefreshStatus.PermissionDenied => "The provider denied quota access. Check the account permissions or subscription.",
            QuotaRefreshStatus.Unsupported => "This account does not expose subscription quota.",
            QuotaRefreshStatus.TransientFailure => "Quota refresh failed; retrying.",
            QuotaRefreshStatus.Malformed => "The provider response was not usable.",
            QuotaRefreshStatus.AccountMismatch => keyBased
                ? "The saved key no longer matches this account. Replace the key or remove it."
                : "The active account no longer matches this account. Rebind or remove it.",
            QuotaRefreshStatus.BindingUnavailable => keyBased
                ? "The protected provider key is unavailable. Replace the key or remove the account."
                : "The local account binding is unavailable. Rebind or remove the account.",
            QuotaRefreshStatus.ActivationDeferred => "A previous quota read is still finishing. Quota monitoring is deferred; try again after it completes.",
            QuotaRefreshStatus.Deferred => "The provider asked to wait longer than the supported retry window. Quota monitoring is paused; re-enable it later to retry.",
            _ => "Quota status is unavailable.",
        };

        if (state.Observation is not null &&
            state.Failure is not null &&
            state.IsStale)
        {
            return $"{status} Showing the last verified snapshot.";
        }

        return status;
    }

    private static string FormatObservation(QuotaObservation? observation)
    {
        if (observation is null)
        {
            return string.Empty;
        }

        return observation.ObservedAt == observation.AcquiredAt
            ? string.Empty
            : string.Create(CultureInfo.CurrentCulture, $"Source observed {observation.ObservedAt.ToLocalTime():g}");
    }

    private static string FormatBankedResets(BankedResets? bankedResets)
    {
        if (bankedResets is null)
        {
            return "Banked resets unavailable";
        }

        var count = bankedResets.AvailableCount switch
        {
            0 => "No banked resets",
            1 => "1 banked reset",
            _ => string.Create(CultureInfo.CurrentCulture, $"{bankedResets.AvailableCount} banked resets"),
        };

        return bankedResets.EarliestExpiry is { } expiry
            ? string.Create(CultureInfo.CurrentCulture, $"{count}; earliest expires {expiry.ToLocalTime():g}")
            : count;
    }

    private static string FormatSource(QuotaSource? source)
    {
        if (source is null)
        {
            return string.Empty;
        }

        return source.InterfaceVersion is { } version
            ? string.Create(CultureInfo.CurrentCulture, $"Source: {source.InterfaceName} {version}")
            : string.Create(CultureInfo.CurrentCulture, $"Source: {source.InterfaceName}");
    }

    private static string BuildAccessibleName(QuotaAccountState state, bool isEnabled, int windowCount)
    {
        var status = FormatStatus(state, isEnabled);
        var parts = new List<string>(4)
        {
            state.Account.Alias,
            status,
        };

        if (windowCount > 0)
        {
            parts.Add(windowCount == 1 ? "1 quota window" : $"{windowCount} quota windows");
        }

        if (state.Observation?.BankedResets is { } banked)
        {
            parts.Add(banked.AvailableCount == 1 ? "1 banked reset" : $"{banked.AvailableCount} banked resets");
        }

        return string.Join(". ", parts);
    }

    private void SetField<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
