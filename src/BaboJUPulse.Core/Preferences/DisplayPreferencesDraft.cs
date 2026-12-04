using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;

namespace BaboJUPulse.Core.Preferences;

/// <summary>
/// One configured **Account** available to the settings draft. The local
/// <see cref="QuotaAccountId"/> is the ordering key; the label is never used to route.
/// </summary>
public sealed record AccountOrderEntry(Guid AccountId, string ProviderName, string Alias, bool Enabled)
{
    public string DisplayName =>
        string.Create(
            CultureInfo.CurrentCulture,
            $"{ProviderName} · {Alias}{(Enabled ? string.Empty : " (disabled)")} ({AccountId.ToString("N", CultureInfo.InvariantCulture)[..6]})");

    public string AccessibleName =>
        string.Create(
            CultureInfo.CurrentCulture,
            $"{ProviderName}, {Alias}, {(Enabled ? "enabled" : "disabled")}, account {AccountId.ToString("N", CultureInfo.InvariantCulture)[..6]}");
}

/// <summary>
/// A read-only snapshot of configured accounts for the ordering surface. A read-only or
/// unreadable collection is not authoritative, so absent identifiers are preserved rather
/// than treated as confirmed removals.
/// </summary>
public sealed record AccountOrderSnapshot(
    IReadOnlyList<AccountOrderEntry> Accounts,
    bool IsAuthoritative);

/// <summary>
/// One metric row in the settings draft.
/// </summary>
public sealed class DisplayMetricPreferenceDraft : INotifyPropertyChanged
{
    private bool _visible;

    public DisplayMetricPreferenceDraft(DisplayMetricId id, bool visible)
    {
        Id = id;
        _visible = visible;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public DisplayMetricId Id { get; }

    public string Label => DisplayMetricIds.FormatLabel(Id);

    public bool Visible
    {
        get => _visible;
        set
        {
            if (_visible == value)
            {
                return;
            }

            _visible = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Visible)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AccessibleName)));
        }
    }

    public string AccessibleName => $"{Label}, {(Visible ? "shown" : "hidden")}";
}

/// <summary>
/// The uncommitted settings draft. It never changes durable preferences or the applied
/// view state until the caller saves it successfully. Ordering is by local account ID.
/// </summary>
public sealed class DisplayPreferencesDraft
{
    public DisplayPreferencesDraft(
        DisplayPreferences preferences,
        IReadOnlyList<AccountOrderEntry> accounts)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(accounts);

        foreach (var metric in preferences.Metrics)
        {
            AddMetric(metric.Id, metric.Visible);
        }

        var currentIds = accounts.Select(account => account.AccountId).ToArray();
        var order = AccountOrderReconciler.Reconcile(
            preferences.AccountOrder,
            [],
            currentIds,
            configuredAccountsAuthoritative: true);
        var byId = accounts.ToDictionary(account => account.AccountId);
        foreach (var accountId in order)
        {
            if (byId.TryGetValue(accountId, out var entry))
            {
                AccountOrder.Add(entry);
            }
        }
    }

    public ObservableCollection<DisplayMetricPreferenceDraft> Metrics { get; } = [];

    public ObservableCollection<AccountOrderEntry> AccountOrder { get; } = [];

    public bool ResetRequested { get; private set; }

    public bool MoveMetricUp(int index) => MoveAndClearReset(Metrics, index, -1);

    public bool MoveMetricDown(int index) => MoveAndClearReset(Metrics, index, 1);

    public bool MoveAccountUp(int index) => MoveAndClearReset(AccountOrder, index, -1);

    public bool MoveAccountDown(int index) => MoveAndClearReset(AccountOrder, index, 1);

    public void ResetToDefaults(IReadOnlyList<AccountOrderEntry> accounts)
    {
        ArgumentNullException.ThrowIfNull(accounts);

        foreach (var metric in Metrics)
        {
            metric.PropertyChanged -= OnMetricPropertyChanged;
        }

        Metrics.Clear();
        foreach (var metric in DisplayMetricIds.DefaultOrder)
        {
            AddMetric(metric, visible: true);
        }

        AccountOrder.Clear();
        foreach (var account in accounts.OrderBy(
                     account => account.AccountId.ToString("N", CultureInfo.InvariantCulture),
                     StringComparer.Ordinal))
        {
            AccountOrder.Add(account);
        }

        ResetRequested = true;
    }

    public DisplayPreferences Build(
        IReadOnlyList<Guid> preservedOrder,
        IReadOnlyList<AccountOrderEntry> currentAccounts,
        bool currentAccountsAuthoritative)
    {
        ArgumentNullException.ThrowIfNull(preservedOrder);
        ArgumentNullException.ThrowIfNull(currentAccounts);

        return new DisplayPreferences
        {
            Metrics = Metrics
                .Select(metric => new DisplayMetricPreference(metric.Id, metric.Visible))
                .ToArray(),
            AccountOrder = AccountOrderReconciler.Reconcile(
                AccountOrder.Select(account => account.AccountId).ToArray(),
                preservedOrder,
                currentAccounts.Select(account => account.AccountId).ToArray(),
                currentAccountsAuthoritative),
        };
    }

    private bool MoveAndClearReset<T>(ObservableCollection<T> items, int index, int offset)
    {
        var target = index + offset;
        if (index < 0 || index >= items.Count || target < 0 || target >= items.Count)
        {
            return false;
        }

        items.Move(index, target);
        ResetRequested = false;
        return true;
    }

    private void AddMetric(DisplayMetricId id, bool visible)
    {
        var metric = new DisplayMetricPreferenceDraft(id, visible);
        metric.PropertyChanged += OnMetricPropertyChanged;
        Metrics.Add(metric);
    }

    private void OnMetricPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(
                e.PropertyName,
                nameof(DisplayMetricPreferenceDraft.Visible),
                StringComparison.Ordinal))
        {
            ResetRequested = false;
        }
    }
}
