using System.ComponentModel;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// One compact row in the Tray Popup account list. The local **QuotaAccountId** is the
/// routing identity; the alias is only a label and duplicate aliases are allowed.
/// </summary>
public sealed class AccountListItemViewModel : INotifyPropertyChanged
{
    private readonly TimeProvider _timeProvider;
    private string _alias = string.Empty;
    private string _displayAlias = string.Empty;
    private string _providerName = string.Empty;
    private string _compactProviderName = string.Empty;
    private string _statusText = "Waiting";
    private string _accessibleName = "Account";
    private PresentationTone _statusTone = PresentationTone.Normal;
    private bool _hasUnverifiedContext;
    private bool _isExplicitManual;
    private bool _isRefreshing;
    private DateTimeOffset? _lastAttemptAt;
    private bool _showDisambiguator;
    private bool _isEnabled;
    private bool _isDisabled = true;
    private bool _canRefresh;
    private string _refreshTooltip = "Refresh quota";
    private bool _isOutcomePinned;
    private bool _canRebind;
    private bool _canReplaceKey;
    private bool _showTwinMeters;
    private string _primaryWindowLabel = "5h";
    private double? _primaryUsedPercent;
    private string _primaryPercentText = "—";
    private PresentationTone _primaryTone = PresentationTone.Stale;
    private string _secondaryWindowLabel = "7d";
    private double? _secondaryUsedPercent;
    private string _secondaryPercentText = "—";
    private PresentationTone _secondaryTone = PresentationTone.Stale;
    private MonthlyQuotaMeter? _monthlyQuota;
    private string _plan = string.Empty;
    private string _contextNote = string.Empty;
    private string _windowsText = string.Empty;
    private string _lastSyncText = string.Empty;

    public AccountListItemViewModel(QuotaAccountId accountId, TimeProvider? timeProvider = null)
    {
        AccountId = accountId;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public QuotaAccountId AccountId { get; }

    public string Alias
    {
        get => _alias;
        private set => SetField(ref _alias, value);
    }

    public string DisplayAlias
    {
        get => _displayAlias;
        private set => SetField(ref _displayAlias, value);
    }

    public string ProviderName
    {
        get => _providerName;
        private set => SetField(ref _providerName, value);
    }

    public string CompactProviderName
    {
        get => _compactProviderName;
        private set => SetField(ref _compactProviderName, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetField(ref _statusText, value);
    }

    public string AccessibleName
    {
        get => _accessibleName;
        private set => SetField(ref _accessibleName, value);
    }

    public PresentationTone StatusTone
    {
        get => _statusTone;
        private set => SetField(ref _statusTone, value);
    }

    public bool HasUnverifiedContext
    {
        get => _hasUnverifiedContext;
        private set => SetField(ref _hasUnverifiedContext, value);
    }

    public bool IsExplicitManual
    {
        get => _isExplicitManual;
        private set => SetField(ref _isExplicitManual, value);
    }

    public bool IsRefreshing
    {
        get => _isRefreshing;
        private set => SetField(ref _isRefreshing, value);
    }

    public DateTimeOffset? LastAttemptAt
    {
        get => _lastAttemptAt;
        private set => SetField(ref _lastAttemptAt, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        private set => SetField(ref _isEnabled, value);
    }

    public bool IsDisabled
    {
        get => _isDisabled;
        private set => SetField(ref _isDisabled, value);
    }

    public bool CanRefresh
    {
        get => _canRefresh;
        private set => SetField(ref _canRefresh, value);
    }

    public string RefreshTooltip
    {
        get => _refreshTooltip;
        private set => SetField(ref _refreshTooltip, value);
    }

    public bool IsOutcomePinned
    {
        get => _isOutcomePinned;
        internal set => SetField(ref _isOutcomePinned, value);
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

    public bool ShowTwinMeters
    {
        get => _showTwinMeters;
        private set => SetField(ref _showTwinMeters, value);
    }

    public string PrimaryWindowLabel
    {
        get => _primaryWindowLabel;
        private set => SetField(ref _primaryWindowLabel, value);
    }

    public double? PrimaryUsedPercent
    {
        get => _primaryUsedPercent;
        private set
        {
            if (SetField(ref _primaryUsedPercent, value))
            {
                RaisePropertyChanged(nameof(HasPrimaryMeter));
            }
        }
    }

    public bool HasPrimaryMeter => PrimaryUsedPercent.HasValue;

    public string PrimaryPercentText
    {
        get => _primaryPercentText;
        private set => SetField(ref _primaryPercentText, value);
    }

    public PresentationTone PrimaryTone
    {
        get => _primaryTone;
        private set => SetField(ref _primaryTone, value);
    }

    public string SecondaryWindowLabel
    {
        get => _secondaryWindowLabel;
        private set => SetField(ref _secondaryWindowLabel, value);
    }

    public double? SecondaryUsedPercent
    {
        get => _secondaryUsedPercent;
        private set
        {
            if (SetField(ref _secondaryUsedPercent, value))
            {
                RaisePropertyChanged(nameof(HasSecondaryMeter));
            }
        }
    }

    public bool HasSecondaryMeter => SecondaryUsedPercent.HasValue;

    public string SecondaryPercentText
    {
        get => _secondaryPercentText;
        private set => SetField(ref _secondaryPercentText, value);
    }

    public PresentationTone SecondaryTone
    {
        get => _secondaryTone;
        private set => SetField(ref _secondaryTone, value);
    }

    public MonthlyQuotaMeter? MonthlyQuota
    {
        get => _monthlyQuota;
        private set
        {
            if (SetField(ref _monthlyQuota, value))
            {
                RaisePropertyChanged(nameof(ShowMonthlyQuota));
                RaisePropertyChanged(nameof(AccessibleHelpText));
            }
        }
    }

    public bool ShowMonthlyQuota => MonthlyQuota is not null;

    public string AccessibleHelpText => MonthlyQuota?.DetailText ?? string.Empty;

    public string TooltipText
    {
        get
        {
            var lines = new List<string>(8);
            AddTooltipLine(lines, ProviderName);
            AddTooltipLine(lines, DisplayAlias);
            if (!string.IsNullOrEmpty(_plan))
            {
                lines.Add($"Plan: {_plan}");
            }

            AddTooltipLine(lines, _contextNote);
            AddTooltipLine(lines, _windowsText);
            AddTooltipLine(lines, _lastSyncText);
            AddTooltipLine(lines, StatusText);
            return string.Join("\n", lines);
        }
    }

    public void Update(QuotaAccountState state, bool isEnabled, bool isRefreshPending = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        var presentedState = isRefreshPending
            ? state with
            {
                Status = QuotaRefreshStatus.Refreshing,
                CanRequestManualRefresh = false,
            }
            : state;
        var projection = AccountQuotaRowProjector.Project(
            presentedState,
            isEnabled,
            _timeProvider.GetUtcNow());
        Alias = state.Account.Alias;
        ProviderName = projection.ProviderName;
        CompactProviderName = projection.CompactProviderName;
        StatusText = projection.StatusText;
        StatusTone = projection.StatusTone;
        HasUnverifiedContext = projection.HasUnverifiedContext;
        IsExplicitManual = projection.IsExplicitManual;
        IsRefreshing = projection.IsRefreshing;
        LastAttemptAt = projection.LastAttemptAt;
        IsEnabled = projection.IsEnabled;
        IsDisabled = projection.IsDisabled;
        CanRefresh = projection.CanRefresh;
        RefreshTooltip = projection.RefreshTooltip;
        CanRebind = projection.CanRebind;
        CanReplaceKey = projection.CanReplaceKey;
        ShowTwinMeters = projection.ShowTwinMeters;
        PrimaryWindowLabel = projection.Primary.Label;
        PrimaryUsedPercent = projection.Primary.UsedPercent;
        PrimaryPercentText = projection.Primary.PercentText;
        PrimaryTone = projection.Primary.Tone;
        SecondaryWindowLabel = projection.Secondary.Label;
        SecondaryUsedPercent = projection.Secondary.UsedPercent;
        SecondaryPercentText = projection.Secondary.PercentText;
        SecondaryTone = projection.Secondary.Tone;
        _plan = projection.Plan;
        _contextNote = projection.ContextNote;
        _windowsText = projection.WindowsText;
        _lastSyncText = projection.LastSyncText;
        MonthlyQuota = projection.MonthlyQuota;
        RefreshDisplayAlias();
    }

    /// <summary>
    /// A duplicate alias never selects an Account. When two rows share a label, a short
    /// suffix of the local **QuotaAccountId** keeps the rows distinguishable without
    /// exposing a provider identity.
    /// </summary>
    public void SetDisambiguator(bool show)
    {
        _showDisambiguator = show;
        RefreshDisplayAlias();
    }

    private static void AddTooltipLine(List<string> lines, string text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            lines.Add(text);
        }
    }

    private void RefreshDisplayAlias()
    {
        DisplayAlias = _showDisambiguator
            ? $"{Alias} ({AccountId.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture)[..6]})"
            : Alias;
        AccessibleName = $"{ProviderName}. {DisplayAlias}. {StatusText}";
        RaisePropertyChanged(nameof(TooltipText));
    }

    private bool SetField<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        RaisePropertyChanged(propertyName);
        return true;
    }

    private void RaisePropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
