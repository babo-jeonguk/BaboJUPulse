using System.Collections.ObjectModel;
using System.ComponentModel;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Presentation;

/// <summary>
/// Ordered compact list of the local **Account Collection**. Selection is by
/// **QuotaAccountId**; an alias is never used to look up or route an operation.
/// </summary>
public sealed class AccountListViewModel : INotifyPropertyChanged
{
    private readonly Dictionary<Guid, QuotaAccountState> _states = [];
    private readonly Dictionary<Guid, bool> _enabled = [];
    private readonly Dictionary<Guid, long?> _pendingExplicitManualAttempts = [];
    private readonly List<Guid> _accountOrder = [];
    private readonly TimeProvider _timeProvider;
    private List<Guid>? _previewOrder;
    private List<Guid>? _previewBaselineOrder;
    private AccountListItemViewModel? _selectedAccount;

    public AccountListViewModel(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<AccountListItemViewModel> Items { get; } = [];

    public AccountListItemViewModel? SelectedAccount
    {
        get => _selectedAccount;
        set
        {
            if (ReferenceEquals(_selectedAccount, value))
            {
                return;
            }

            _selectedAccount = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedAccount)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedAccountId)));
        }
    }

    public Guid? SelectedAccountId => SelectedAccount?.AccountId.Value;

    public QuotaAccountState? SelectedState =>
        SelectedAccount is { } selected &&
        _states.TryGetValue(selected.AccountId.Value, out var state)
            ? PresentState(state, _pendingExplicitManualAttempts.ContainsKey(selected.AccountId.Value))
            : null;

    public bool SelectedEnabled =>
        SelectedAccount is { } selected &&
        _enabled.TryGetValue(selected.AccountId.Value, out var enabled) &&
        enabled;

    public bool HasSelection => SelectedAccount is not null;

    public IReadOnlyList<Guid> AccountOrder => _accountOrder;

    public bool HasAccountOrderPreview => _previewOrder is not null;

    public bool IsExplicitManualReadRunning =>
        _pendingExplicitManualAttempts.Count > 0 ||
        Items.Any(item => item.IsExplicitManual && item.IsRefreshing);

    public void MarkRefreshAdmitted(QuotaAccountId accountId)
    {
        var key = accountId.Value;
        var item = Items.FirstOrDefault(candidate => candidate.AccountId == accountId);
        if (item is not { IsExplicitManual: true } || item.IsRefreshing ||
            _pendingExplicitManualAttempts.ContainsKey(key))
        {
            return;
        }

        var wasRunning = IsExplicitManualReadRunning;
        _pendingExplicitManualAttempts[key] = item.LastAttemptAt?.UtcTicks;
        if (_states.TryGetValue(key, out var state) && _enabled.TryGetValue(key, out var isEnabled))
        {
            item.Update(PresentState(state, refreshPending: true), isEnabled);
        }

        if (!wasRunning)
        {
            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(nameof(IsExplicitManualReadRunning)));
        }
    }

    /// <summary>
    /// Applies a committed local-ID order. Existing item instances move without changing
    /// the selected <see cref="QuotaAccountId"/>; identifiers absent from the order
    /// append deterministically. Any active draft preview is cleared, including an empty
    /// committed order restoring the concrete baseline presentation.
    /// </summary>
    public void ApplyAccountOrder(IReadOnlyList<Guid> accountOrder)
    {
        ArgumentNullException.ThrowIfNull(accountOrder);

        var baseline = _previewBaselineOrder;
        _previewOrder = null;
        _previewBaselineOrder = null;
        _accountOrder.Clear();
        _accountOrder.AddRange(accountOrder.Distinct());
        if (_accountOrder.Count > 0)
        {
            OrderItems(_accountOrder);
        }
        else if (baseline is not null)
        {
            RestoreConcreteBaseline(baseline);
        }
    }

    /// <summary>
    /// Shows an uncommitted effective order in the popup without changing the saved
    /// baseline. The first preview captures the concrete current order so Cancel or a
    /// failed save can restore an empty-baseline presentation exactly.
    /// </summary>
    public void PreviewAccountOrder(IReadOnlyList<Guid> accountOrder)
    {
        ArgumentNullException.ThrowIfNull(accountOrder);

        _previewBaselineOrder ??= Items.Select(item => item.AccountId.Value).ToList();
        _previewOrder = accountOrder.Distinct().ToList();
        if (_previewOrder.Count > 0)
        {
            OrderItems(_previewOrder);
        }
        else
        {
            RestoreConcreteBaseline(_previewBaselineOrder);
        }
    }

    public void ClearAccountOrderPreview()
    {
        if (_previewOrder is null)
        {
            return;
        }

        var baseline = _previewBaselineOrder ?? [];
        _previewOrder = null;
        _previewBaselineOrder = null;
        if (_accountOrder.Count > 0)
        {
            OrderItems(_accountOrder);
        }
        else
        {
            RestoreConcreteBaseline(baseline);
        }
    }

    public void Update(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        var wasRunning = IsExplicitManualReadRunning;
        var key = accountId.Value;
        var item = Items.FirstOrDefault(candidate => candidate.AccountId.Value == key);
        if (state is null)
        {
            if (item is not null)
            {
                _ = Items.Remove(item);
            }

            _ = _states.Remove(key);
            _ = _enabled.Remove(key);
            _ = _pendingExplicitManualAttempts.Remove(key);
            if (item is not null && ReferenceEquals(SelectedAccount, item))
            {
                SelectedAccount = Items.FirstOrDefault();
            }

            RefreshDisambiguators();
            RaiseExplicitManualRunningIfChanged(wasRunning);
            return;
        }

        _states[key] = state;
        _enabled[key] = isEnabled;
        if (item is null)
        {
            item = new AccountListItemViewModel(accountId, _timeProvider);
            Items.Insert(FindInsertIndex(key), item);
        }

        var refreshPending = _pendingExplicitManualAttempts.TryGetValue(key, out var baselineAttempt);
        if (refreshPending && !ShouldKeepPending(state, isEnabled, baselineAttempt))
        {
            _ = _pendingExplicitManualAttempts.Remove(key);
            refreshPending = false;
        }

        item.Update(PresentState(state, refreshPending), isEnabled);
        RefreshDisambiguators();
        if (SelectedAccount is null)
        {
            SelectedAccount = item;
        }

        RaiseExplicitManualRunningIfChanged(wasRunning);
    }

    public void Refresh()
    {
        var wasRunning = IsExplicitManualReadRunning;
        foreach (var item in Items)
        {
            var key = item.AccountId.Value;
            if (!_states.TryGetValue(key, out var state))
            {
                continue;
            }

            var isEnabled = _enabled[key];
            var refreshPending = _pendingExplicitManualAttempts.TryGetValue(key, out var baselineAttempt);
            if (refreshPending && !ShouldKeepPending(state, isEnabled, baselineAttempt))
            {
                _ = _pendingExplicitManualAttempts.Remove(key);
                refreshPending = false;
            }

            item.Update(PresentState(state, refreshPending), isEnabled);
        }

        RefreshDisambiguators();
        RaiseExplicitManualRunningIfChanged(wasRunning);
    }

    private static bool ShouldKeepPending(
        QuotaAccountState state,
        bool isEnabled,
        long? baselineAttempt) =>
        state.IsExplicitManual &&
        isEnabled &&
        !state.IsSuspended &&
        state.Status != QuotaRefreshStatus.Refreshing &&
        state.LastAttemptAt?.UtcTicks == baselineAttempt;

    private static QuotaAccountState PresentState(QuotaAccountState state, bool refreshPending) =>
        refreshPending
            ? state with
            {
                Status = QuotaRefreshStatus.Refreshing,
                CanRequestManualRefresh = false,
            }
            : state;

    private void RaiseExplicitManualRunningIfChanged(bool wasRunning)
    {
        if (wasRunning != IsExplicitManualReadRunning)
        {
            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(nameof(IsExplicitManualReadRunning)));
        }
    }

    private int FindInsertIndex(Guid accountId)
    {
        var effectiveOrder = EffectiveOrder;
        if (effectiveOrder.Count == 0)
        {
            return Items.Count;
        }

        var rank = OrderRank(accountId, effectiveOrder);
        if (rank >= 0)
        {
            for (var index = 0; index < Items.Count; index++)
            {
                var otherRank = OrderRank(Items[index].AccountId.Value, effectiveOrder);
                if (otherRank < 0 || otherRank > rank)
                {
                    return index;
                }
            }

            return Items.Count;
        }

        var firstUnlisted = 0;
        while (firstUnlisted < Items.Count &&
               OrderRank(Items[firstUnlisted].AccountId.Value, effectiveOrder) >= 0)
        {
            firstUnlisted++;
        }

        var key = accountId.ToString("N", System.Globalization.CultureInfo.InvariantCulture);
        for (var index = firstUnlisted; index < Items.Count; index++)
        {
            if (OrderRank(Items[index].AccountId.Value, effectiveOrder) < 0 &&
                string.CompareOrdinal(
                    Items[index].AccountId.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture),
                    key) > 0)
            {
                return index;
            }
        }

        return Items.Count;
    }

    private IReadOnlyList<Guid> EffectiveOrder => _previewOrder ?? _accountOrder;

    private void OrderItems(IReadOnlyList<Guid> order)
    {
        var ordered = Items
            .OrderBy(item => OrderSortKey(item.AccountId.Value, order))
            .ThenBy(
                item => item.AccountId.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture),
                StringComparer.Ordinal)
            .ToArray();
        for (var target = 0; target < ordered.Length; target++)
        {
            var current = Items.IndexOf(ordered[target]);
            if (current != target)
            {
                Items.Move(current, target);
            }
        }
    }

    private void RestoreConcreteBaseline(IReadOnlyList<Guid> baselineOrder)
    {
        var baselineSet = baselineOrder.ToHashSet();
        var surviving = new List<AccountListItemViewModel>(Items.Count);
        foreach (var accountId in baselineOrder)
        {
            foreach (var item in Items)
            {
                if (item.AccountId.Value == accountId)
                {
                    surviving.Add(item);
                    break;
                }
            }
        }

        surviving.AddRange(
            Items
                .Where(item => !baselineSet.Contains(item.AccountId.Value))
                .OrderBy(
                    item => item.AccountId.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture),
                    StringComparer.Ordinal));
        for (var target = 0; target < surviving.Count; target++)
        {
            var current = Items.IndexOf(surviving[target]);
            if (current != target)
            {
                Items.Move(current, target);
            }
        }
    }

    private static int OrderRank(Guid accountId, IReadOnlyList<Guid> order)
    {
        for (var index = 0; index < order.Count; index++)
        {
            if (order[index] == accountId)
            {
                return index;
            }
        }

        return -1;
    }

    private static int OrderSortKey(Guid accountId, IReadOnlyList<Guid> order)
    {
        var rank = OrderRank(accountId, order);
        return rank < 0 ? int.MaxValue : rank;
    }

    private void RefreshDisambiguators()
    {
        var duplicateAliases = Items
            .GroupBy(item => item.Alias, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var item in Items)
        {
            item.SetDisambiguator(duplicateAliases.Contains(item.Alias));
        }
    }

    public void PinOutcome(QuotaAccountId accountId) => SetOutcomePinned(accountId, pinned: true);

    public void ClearOutcomePin(QuotaAccountId accountId) => SetOutcomePinned(accountId, pinned: false);

    public void ClearOutcomePins()
    {
        foreach (var item in Items)
        {
            item.IsOutcomePinned = false;
        }
    }

    public void ClearSelection() => SelectedAccount = null;

    private void SetOutcomePinned(QuotaAccountId accountId, bool pinned)
    {
        foreach (var item in Items)
        {
            if (item.AccountId == accountId)
            {
                item.IsOutcomePinned = pinned;
                return;
            }
        }
    }
}
