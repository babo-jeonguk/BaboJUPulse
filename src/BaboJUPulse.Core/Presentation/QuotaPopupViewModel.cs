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

    private readonly TimeProvider _timeProvider;
    private string _alias = string.Empty;
    private string _providerName = string.Empty;
    private string _plan = string.Empty;
    private string _contextText = string.Empty;
    private string _statusText = "Quota monitoring is off.";
    private string _lastSyncText = string.Empty;
    private string _observationText = string.Empty;
    private string _bankedResetsText = string.Empty;
    private string _windowsSummaryText = string.Empty;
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
    private bool _hasContext;
    private PresentationTone _statusTone = PresentationTone.Stale;
    private bool _hasHistoricalWindows;
    private bool _hasBankedResets;
    private bool _requiresManualRefreshConfirmation;
    private bool _isLocalCapture;

    public QuotaPopupViewModel(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Alias
    {
        get => _alias;
        private set => SetField(ref _alias, value);
    }

    public string ProviderName
    {
        get => _providerName;
        private set => SetField(ref _providerName, value);
    }

    public string Plan
    {
        get => _plan;
        private set => SetField(ref _plan, value);
    }

    public string ContextText
    {
        get => _contextText;
        private set => SetField(ref _contextText, value);
    }

    public bool HasContext
    {
        get => _hasContext;
        private set => SetField(ref _hasContext, value);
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
        private set
        {
            var hadValue = HasObservation;
            SetField(ref _observationText, value);
            if (hadValue != HasObservation)
            {
                RaisePropertyChanged(nameof(HasObservation));
            }
        }
    }

    public string BankedResetsText
    {
        get => _bankedResetsText;
        private set => SetField(ref _bankedResetsText, value);
    }

    public string WindowsSummaryText
    {
        get => _windowsSummaryText;
        private set
        {
            var hadValue = HasWindowsSummary;
            SetField(ref _windowsSummaryText, value);
            if (hadValue != HasWindowsSummary)
            {
                RaisePropertyChanged(nameof(HasWindowsSummary));
            }
        }
    }

    public string SourceText
    {
        get => _sourceText;
        private set
        {
            var hadValue = HasSource;
            SetField(ref _sourceText, value);
            if (hadValue != HasSource)
            {
                RaisePropertyChanged(nameof(HasSource));
            }
        }
    }

    public bool HasObservation => !string.IsNullOrEmpty(ObservationText);

    public bool HasWindowsSummary => !string.IsNullOrEmpty(WindowsSummaryText);

    public bool HasSource => !string.IsNullOrEmpty(SourceText);

    public PresentationTone StatusTone
    {
        get => _statusTone;
        private set => SetField(ref _statusTone, value);
    }

    public bool HasHistoricalWindows
    {
        get => _hasHistoricalWindows;
        private set => SetField(ref _hasHistoricalWindows, value);
    }

    public bool HasBankedResets
    {
        get => _hasBankedResets;
        private set => SetField(ref _hasBankedResets, value);
    }

    public bool RequiresManualRefreshConfirmation
    {
        get => _requiresManualRefreshConfirmation;
        private set => SetFieldWithUnverifiedDependent(
            ref _requiresManualRefreshConfirmation,
            value,
            nameof(RequiresManualRefreshConfirmation));
    }

    public bool IsLocalCapture
    {
        get => _isLocalCapture;
        private set => SetFieldWithUnverifiedDependent(
            ref _isLocalCapture,
            value,
            nameof(IsLocalCapture));
    }

    public bool HasUnverifiedContext => IsLocalCapture || RequiresManualRefreshConfirmation;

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
            state.Status is QuotaRefreshStatus.Waiting or
                QuotaRefreshStatus.NotChecked or
                QuotaRefreshStatus.Refreshing or
                QuotaRefreshStatus.Ready)
        {
            ClearNotice();
        }

        var now = _timeProvider.GetUtcNow();
        var observation = state.Observation;
        var allowCurrentMeters = QuotaPresentationPolicy.CanShowCurrentMeters(state, isEnabled);
        var windows = observation is null
            ? NoWindows
            : observation.Windows
                .Select(window => QuotaWindowView.From(window, now, allowCurrentMeters))
                .ToArray();
        var isLocalCapture = state.Account.AuthorizationKind == QuotaAuthorizationKind.LocalCapture;
        var isManual = state.RequiresManualRefreshConfirmation;

        IsConfigured = true;
        IsEnabled = isEnabled;
        IsStale = state.IsStale;
        IsSuspended = state.IsSuspended;
        CanRefresh = isEnabled && state.CanRequestManualRefresh;
        CanRebind = state.Account.AuthorizationKind == QuotaAuthorizationKind.DelegatedProviderLogin && !isManual;
        CanReplaceKey = state.Account.AuthorizationKind == QuotaAuthorizationKind.UserSuppliedKey;
        Alias = state.Account.Alias;
        ProviderName = ProviderDisplayName.Format(state.Account.ProviderId);
        Plan = observation?.PlanLabel ?? "Plan unavailable";
        ContextText = isManual
            ? "Unverified current CLI sign-in. The alias is only a label; the subscription identity, workspace, organization, and backend source time are unavailable. Close existing Antigravity sessions before every refresh."
            : isLocalCapture
                ? "Unverified local capture context; not a verified subscription identity. Backend source time is unavailable."
                : string.Empty;
        HasContext = isLocalCapture || isManual;
        IsLocalCapture = isLocalCapture;
        RequiresManualRefreshConfirmation = isManual;
        HasHistoricalWindows = windows.Count > 0 && !allowCurrentMeters;
        HasBankedResets = observation?.BankedResets is not null;
        StatusTone = QuotaPresentationPolicy.GetAccountStatusTone(state, isEnabled);
        LastSyncText = observation is null
            ? "Never received"
            : FormatLastReceipt(observation);
        ObservationText = FormatObservation(observation);
        BankedResetsText = FormatBankedResets(observation?.BankedResets);
        WindowsSummaryText = FormatWindowsSummary(observation, windows);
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
        ProviderName = string.Empty;
        Plan = string.Empty;
        ContextText = string.Empty;
        HasContext = false;
        IsLocalCapture = false;
        RequiresManualRefreshConfirmation = false;
        HasHistoricalWindows = false;
        HasBankedResets = false;
        StatusTone = PresentationTone.Stale;
        StatusText = "Quota monitoring is off.";
        LastSyncText = string.Empty;
        ObservationText = string.Empty;
        BankedResetsText = string.Empty;
        WindowsSummaryText = string.Empty;
        SourceText = string.Empty;
        ClearNotice();
        Windows = NoWindows;
        AccessibleName = "Quota monitoring is off";
    }

    private static string FormatStatus(QuotaAccountState state, bool isEnabled) =>
        state.RequiresManualRefreshConfirmation
            ? FormatManualStatus(state, isEnabled)
            : FormatAutomaticStatus(state, isEnabled);

    private static string FormatManualStatus(QuotaAccountState state, bool isEnabled)
    {
        if (!isEnabled &&
            state.Failure is null &&
            state.Status is not (
                QuotaRefreshStatus.BindingUnavailable or
                QuotaRefreshStatus.ActivationDeferred or
                QuotaRefreshStatus.ContextUnavailable))
        {
            return state.Observation is null
                ? "Quota monitoring is paused."
                : "Quota monitoring is paused; the last manual Antigravity values are retained as historical.";
        }

        var status = state.Status switch
        {
            QuotaRefreshStatus.NotChecked or QuotaRefreshStatus.Waiting =>
                "Not checked. Refresh runs the selected CLI once after you confirm the current unverified CLI sign-in and close existing Antigravity sessions.",
            QuotaRefreshStatus.Refreshing => "Reading the current Antigravity CLI sign-in...",
            QuotaRefreshStatus.Ready =>
                "Quota read from the current unverified CLI sign-in; identity and source time are unavailable.",
            QuotaRefreshStatus.Stale =>
                "The last manual Antigravity read is stale; refresh to read the current CLI sign-in.",
            QuotaRefreshStatus.AuthRequired =>
                "The current Antigravity CLI sign-in requires attention. Sign in through the CLI, then remove and re-enroll this account; no automatic retry is made.",
            QuotaRefreshStatus.Unsupported =>
                "The selected Antigravity CLI was rejected or changed after approval. Remove and re-enroll to approve the current signed Windows x64 executable; no probe, install, or update is performed.",
            QuotaRefreshStatus.TransientFailure =>
                "The manual Antigravity read failed. No automatic retry is made; close existing sessions and use Refresh to try again.",
            QuotaRefreshStatus.Malformed =>
                "The Antigravity CLI response was malformed or unsupported. No quota value was adopted.",
            QuotaRefreshStatus.PermissionDenied =>
                "The current Antigravity CLI sign-in was denied quota access. Check the CLI sign-in and try again.",
            QuotaRefreshStatus.BindingUnavailable =>
                "The local account binding is unavailable. Remove and re-enroll the account.",
            QuotaRefreshStatus.ActivationDeferred =>
                "A previous quota read is still finishing. Quota monitoring is deferred; try again after it completes.",
            QuotaRefreshStatus.NoSubscriptionQuota =>
                "The CLI reports no subscription quota for the current sign-in. API-key billing is not a subscription quota.",
            QuotaRefreshStatus.ProviderError =>
                "The Antigravity CLI returned an explicit provider error. No quota value was adopted and no automatic retry is made.",
            QuotaRefreshStatus.PreflightRejected =>
                "An existing Antigravity process was detected or the process check was indeterminate. Close every Antigravity session and use Refresh to try again.",
            _ => "Quota status is unavailable.",
        };

        return AppendHistorical(state, status);
    }

    private static string FormatAutomaticStatus(QuotaAccountState state, bool isEnabled)
    {
        var keyBased = state.Account.AuthorizationKind == QuotaAuthorizationKind.UserSuppliedKey;
        var localCapture = state.Account.AuthorizationKind == QuotaAuthorizationKind.LocalCapture;
        if (!isEnabled &&
            state.Failure is null &&
            state.Status is not (
                QuotaRefreshStatus.BindingUnavailable or
                QuotaRefreshStatus.ActivationDeferred or
                QuotaRefreshStatus.ContextUnavailable))
        {
            return state.Observation is null
                ? "Quota monitoring is paused."
                : localCapture
                    ? "Quota monitoring is paused; the last reported values are retained."
                    : "Quota monitoring is paused; the last verified snapshot is retained.";
        }

        var status = state.Status switch
        {
            QuotaRefreshStatus.NotChecked => "Not checked.",
            QuotaRefreshStatus.Waiting => localCapture
                ? "Waiting for status line data. Add the forwarding command to the passive source; no provider request is made."
                : "Waiting for the first quota read.",
            QuotaRefreshStatus.WaitingForData => localCapture
                ? "Waiting for status line data. Run the passive source with the forwarding command; no provider request is made."
                : "Waiting for the provider to report quota data.",
            QuotaRefreshStatus.Refreshing => localCapture
                ? "Reading the local status line snapshot..."
                : "Reading quota...",
            QuotaRefreshStatus.Ready => localCapture
                ? "Status line data received; backend source time is unknown."
                : "Quota is current.",
            QuotaRefreshStatus.Stale => localCapture
                ? "Status line data is stale; showing the last reported values."
                : "Quota is stale; showing the last verified snapshot.",
            QuotaRefreshStatus.Conflict => "Conflicting passive values were received; waiting for a consistent update.",
            QuotaRefreshStatus.AuthRequired => keyBased
                ? "The provider rejected the saved key. Replace the key or remove the account."
                : "Provider sign-in is required. Sign in with the provider CLI, then rebind.",
            QuotaRefreshStatus.PermissionDenied => "The provider denied quota access. Check the account permissions or subscription.",
            QuotaRefreshStatus.Unsupported => localCapture
                ? "The status line snapshot version is not supported. Remove and re-enroll the account after updating the forwarding helper."
                : "This account does not expose subscription quota.",
            QuotaRefreshStatus.TransientFailure => "Quota refresh failed; retrying.",
            QuotaRefreshStatus.Malformed => "The provider response was not usable.",
            QuotaRefreshStatus.AccountMismatch => localCapture
                ? "The status line snapshot does not match this unverified capture context. Remove and re-enroll the account."
                : keyBased
                    ? "The saved key no longer matches this account. Replace the key or remove it."
                    : "The active account no longer matches this account. Rebind or remove it.",
            QuotaRefreshStatus.IdentityUnavailable => localCapture
                ? "The status line did not include the account email needed to confirm this local context. No quota is adopted; waiting for a receipt from the intended account."
                : "The provider did not report the account identity needed to confirm this local context. Waiting for a receipt from the intended account.",
            QuotaRefreshStatus.BindingUnavailable => keyBased
                ? "The protected provider key is unavailable. Replace the key or remove the account."
                : localCapture
                    ? "The local capture binding is unavailable. Remove and re-enroll the account."
                    : "The local account binding is unavailable. Rebind or remove the account.",
            QuotaRefreshStatus.ActivationDeferred => "A previous quota read is still finishing. Quota monitoring is deferred; try again after it completes.",
            QuotaRefreshStatus.Deferred => "The provider asked to wait longer than the supported retry window. Quota monitoring is paused; re-enable it later to retry.",
            QuotaRefreshStatus.ContextUnavailable => localCapture
                ? "The declared Claude Code configuration directory is unavailable or conflicts with another account. Restore it, or remove this account and enroll again with an existing context."
                : "The declared local context directory is unavailable or conflicts with another account. Restore it, or remove this account and enroll again with an existing context.",
            QuotaRefreshStatus.NoSubscriptionQuota => "The provider reports no subscription quota for this account.",
            QuotaRefreshStatus.ProviderError => "The provider returned an explicit error. No quota value was adopted.",
            QuotaRefreshStatus.PreflightRejected => "The provider preflight rejected this attempt.",
            _ => "Quota status is unavailable.",
        };

        return AppendHistorical(state, status);
    }

    private static string AppendHistorical(QuotaAccountState state, string status) =>
        state.Observation is not null &&
        state.Failure is not null &&
        state.IsStale
            ? $"{status} Showing the last received values."
            : status;

    private static string FormatLastReceipt(QuotaObservation observation) =>
        observation.Source.DeliveryMode == QuotaDeliveryMode.Passive
            ? string.Create(CultureInfo.CurrentCulture, $"Last receipt {observation.AcquiredAt.ToLocalTime():g}")
            : string.Create(CultureInfo.CurrentCulture, $"Last sync {observation.AcquiredAt.ToLocalTime():g}");

    private static string FormatObservation(QuotaObservation? observation)
    {
        if (observation is null)
        {
            return string.Empty;
        }

        return observation.TimeBasis switch
        {
            QuotaObservationTimeBasis.ProviderSource =>
                string.Create(CultureInfo.CurrentCulture, $"Source observed {observation.ObservedAt.ToLocalTime():g}"),
            QuotaObservationTimeBasis.LocalContentReceipt =>
                string.Create(CultureInfo.CurrentCulture, $"Values received {observation.ObservedAt.ToLocalTime():g}; backend source time unavailable"),
            QuotaObservationTimeBasis.AcquisitionFallback =>
                string.Create(CultureInfo.CurrentCulture, $"Read at {observation.ObservedAt.ToLocalTime():g}; source time unavailable"),
            _ => string.Empty,
        };
    }

    private static string FormatWindowsSummary(
        QuotaObservation? observation,
        IReadOnlyList<QuotaWindowView> windows)
    {
        if (observation is null)
        {
            return string.Empty;
        }

        if (windows.Count == 0)
        {
            return "No subscription quota windows were reported.";
        }

        var expired = windows.Count(window => window.IsExpired);
        if (expired == 0)
        {
            return string.Empty;
        }

        return expired == windows.Count
            ? "All reported quota windows have passed their reset time. Waiting for a new status line update."
            : expired == 1
                ? "1 reported quota window has passed its reset time."
                : string.Create(CultureInfo.CurrentCulture, $"{expired} reported quota windows have passed their reset time.");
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
        else if (state.Observation is not null)
        {
            parts.Add("no subscription quota windows reported");
        }

        if (state.Observation?.BankedResets is { } banked)
        {
            parts.Add(banked.AvailableCount == 1 ? "1 banked reset" : $"{banked.AvailableCount} banked resets");
        }

        return string.Join(". ", parts);
    }

    private void SetFieldWithUnverifiedDependent(ref bool field, bool value, string propertyName)
    {
        if (field == value)
        {
            return;
        }

        field = value;
        RaisePropertyChanged(propertyName);
        RaisePropertyChanged(nameof(HasUnverifiedContext));
    }

    private void SetField<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        RaisePropertyChanged(propertyName);
    }

    private void RaisePropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
