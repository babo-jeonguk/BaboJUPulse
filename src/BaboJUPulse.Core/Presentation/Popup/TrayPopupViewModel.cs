using System.Collections.ObjectModel;
using System.ComponentModel;
using BaboJUPulse.Core.Presentation.Enrollment;
using BaboJUPulse.Core.Presentation.Popup.Metrics;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Ram;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Presentation.Popup;

public sealed class TrayPopupViewModel : INotifyPropertyChanged
{
    private const int MaximumFeedbackNotices = 32;

    private readonly ObservableCollection<TrayFeedbackNotice> _feedbackNotices = [];
    private string _trayText = "BaboJUPulse";
    private string _preferencesNotice = string.Empty;
    private string _quotaNoticeText = string.Empty;
    private string _accountCollectionNoticeText = string.Empty;
    private bool _hasPreferencesNotice;
    private bool _hasQuotaNotice;
    private bool _hasAccountCollectionNotice;

    public TrayPopupViewModel(
        TimeProvider timeProvider,
        ProviderCatalog providers,
        TimeSpan freshnessExpiry,
        TimeSpan? gpuFreshnessExpiry = null)
    {
        Metrics = new MetricPresentationViewModel(timeProvider, freshnessExpiry, gpuFreshnessExpiry);
        AccountList = new AccountListViewModel(providers, timeProvider);
        FeedbackNotices = new ReadOnlyObservableCollection<TrayFeedbackNotice>(_feedbackNotices);
        _feedbackNotices.CollectionChanged += (_, _) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasFeedbackNotices)));
        AccountList.PropertyChanged += OnAccountListPropertyChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public AccountListViewModel AccountList { get; }

    public ReadOnlyObservableCollection<TrayFeedbackNotice> FeedbackNotices { get; }

    public bool HasFeedbackNotices => _feedbackNotices.Count > 0;

    public bool IsExplicitManualReadRunning => AccountList.IsExplicitManualReadRunning;

    public MetricPresentationViewModel Metrics { get; }

    public string TrayText
    {
        get => _trayText;
        private set => SetField(ref _trayText, value);
    }

    public string PreferencesNotice
    {
        get => _preferencesNotice;
        private set => SetField(ref _preferencesNotice, value);
    }

    public bool HasPreferencesNotice
    {
        get => _hasPreferencesNotice;
        private set => SetField(ref _hasPreferencesNotice, value);
    }

    /// <summary>
    /// The last account action result. It stays only while the selected account has nothing
    /// newer to show, so a tick, a publication, or a selection change can clear it.
    /// </summary>
    public string QuotaNoticeText
    {
        get => _quotaNoticeText;
        private set => SetField(ref _quotaNoticeText, value);
    }

    public bool HasQuotaNotice
    {
        get => _hasQuotaNotice;
        private set => SetField(ref _hasQuotaNotice, value);
    }

    /// <summary>
    /// Persistent state of the local **Account Collection**. It is independent of the
    /// selected account and of transient action notices.
    /// </summary>
    public string AccountCollectionNoticeText
    {
        get => _accountCollectionNoticeText;
        private set => SetField(ref _accountCollectionNoticeText, value);
    }

    public bool HasAccountCollectionNotice
    {
        get => _hasAccountCollectionNotice;
        private set => SetField(ref _hasAccountCollectionNotice, value);
    }

    public void ShowPreferencesNotice(string? message)
    {
        PreferencesNotice = string.IsNullOrWhiteSpace(message) ? string.Empty : message;
        HasPreferencesNotice = !string.IsNullOrEmpty(PreferencesNotice);
    }

    public void UpdateCpu(CpuUtilizationReading reading)
    {
        Metrics.UpdateCpu(reading);
        TrayText = Metrics.BuildTrayText();
    }

    public void UpdateRam(RamUsageReading reading)
    {
        Metrics.UpdateRam(reading);
        TrayText = Metrics.BuildTrayText();
    }

    public void UpdateGpu(GpuMetricsReading reading)
    {
        Metrics.UpdateGpu(reading);
        TrayText = Metrics.BuildTrayText();
    }

    public void UpdateQuota(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        var hadAccounts = AccountList.Items.Count > 0;
        var wasSelected = AccountList.SelectedAccountId == accountId.Value;
        AccountList.Update(accountId, state, isEnabled);
        if (AccountList.Items.Count == 0)
        {
            ClearQuotaNotice();
            return;
        }

        if (!hadAccounts)
        {
            ClearAccountCollectionNotice();
        }

        if (wasSelected || AccountList.SelectedAccount is not null)
        {
            ReconcileQuotaNoticeWithSelection();
        }
    }

    /// <summary>Explains a loaded **Account Collection** that needs recovery or is empty.</summary>
    public void ShowLoadedCollection(LocalAccountLoadResult load)
    {
        ArgumentNullException.ThrowIfNull(load);
        if (load.IsReadOnly)
        {
            ShowQuotaUnavailable(AddAccountAvailabilityProjector.ReadOnlyCollectionRecoveryMessage);
        }
        else if (load.Accounts.Count == 0)
        {
            ShowQuotaUnavailable("No accounts configured. Add an account to monitor provider quota.");
        }
        else
        {
            ClearAccountCollectionNotice();
        }
    }

    public void ShowQuotaUnavailable(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        AccountList.ClearSelection();
        ShowAccountCollectionNotice(message);
    }

    public void ShowQuotaNotice(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        QuotaNoticeText = message;
        HasQuotaNotice = true;
    }

    /// <summary>
    /// Retains one distinct account-operation fallback notice with its severity until it
    /// is read and dismissed. It is independent of regular quota notices, collection
    /// recovery, and quota refresh. Identical messages are deduplicated and warning
    /// severity wins over information for the same message.
    /// </summary>
    public void ShowFeedbackNotice(string message, TrayNoticeSeverity severity)
    {
        var notice = new TrayFeedbackNotice(message, severity);
        for (var index = 0; index < _feedbackNotices.Count; index++)
        {
            var existing = _feedbackNotices[index];
            if (!string.Equals(existing.Message, message, StringComparison.Ordinal))
            {
                continue;
            }

            if (existing.Severity != severity && severity == TrayNoticeSeverity.Warning)
            {
                _feedbackNotices[index] = notice;
            }

            return;
        }

        if (_feedbackNotices.Count >= MaximumFeedbackNotices)
        {
            return;
        }

        _feedbackNotices.Add(notice);
    }

    public void DismissFeedbackNotice(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        for (var index = 0; index < _feedbackNotices.Count; index++)
        {
            if (string.Equals(_feedbackNotices[index].Message, message, StringComparison.Ordinal))
            {
                _feedbackNotices.RemoveAt(index);
                return;
            }
        }
    }

    /// <summary>
    /// Publishes a persistent collection-level notice. It replaces a transient action
    /// notice so the same recovery reason is not shown twice.
    /// </summary>
    public void ShowAccountCollectionNotice(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ClearQuotaNotice();
        AccountCollectionNoticeText = message;
        HasAccountCollectionNotice = true;
    }

    public void ClearAccountCollectionNotice()
    {
        AccountCollectionNoticeText = string.Empty;
        HasAccountCollectionNotice = false;
    }

    /// <summary>
    /// Ages the system metrics and the tray text built from them. The account rows age in
    /// <see cref="QuotaDisplayDelivery.ReconcileVisible"/>.
    /// </summary>
    public void RefreshMetricFreshness()
    {
        Metrics.RefreshFreshness();
        TrayText = Metrics.BuildTrayText();
    }

    private void OnAccountListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(AccountListViewModel.SelectedAccount), StringComparison.Ordinal))
        {
            ReconcileQuotaNoticeWithSelection();
        }
        else if (string.Equals(
                     e.PropertyName,
                     nameof(AccountListViewModel.IsExplicitManualReadRunning),
                     StringComparison.Ordinal))
        {
            RaisePropertyChanged(nameof(IsExplicitManualReadRunning));
        }
    }

    private void RaisePropertyChanged(string? propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private void ClearQuotaNotice()
    {
        QuotaNoticeText = string.Empty;
        HasQuotaNotice = false;
    }

    internal void ReconcileQuotaNoticeWithSelection()
    {
        if (AccountList.SelectedState is not { Observation: null } state ||
            state.Status is QuotaRefreshStatus.Waiting or
                QuotaRefreshStatus.NotChecked or
                QuotaRefreshStatus.Refreshing or
                QuotaRefreshStatus.Ready)
        {
            ClearQuotaNotice();
        }
    }

    private void SetField(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (string.Equals(field, value, StringComparison.Ordinal))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private void SetField(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (field == value)
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
