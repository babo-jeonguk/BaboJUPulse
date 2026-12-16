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
    private readonly List<Guid> _accountOrder = [];
    private readonly TimeProvider _timeProvider;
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
            ? state
            : null;

    public bool SelectedEnabled =>
        SelectedAccount is { } selected &&
        _enabled.TryGetValue(selected.AccountId.Value, out var enabled) &&
        enabled;

    public bool HasSelection => SelectedAccount is not null;

    public IReadOnlyList<Guid> AccountOrder => _accountOrder;

    /// <summary>
    /// Applies a committed local-ID order. Existing item instances move without changing
    /// the selected <see cref="QuotaAccountId"/>; identifiers absent from the order
    /// append deterministically.
    /// </summary>
    public void ApplyAccountOrder(IReadOnlyList<Guid> accountOrder)
    {
        ArgumentNullException.ThrowIfNull(accountOrder);

        _accountOrder.Clear();
        _accountOrder.AddRange(accountOrder.Distinct());
        if (_accountOrder.Count == 0)
        {
            return;
        }

        var ordered = Items
            .OrderBy(item => OrderSortKey(item.AccountId.Value))
            .ThenBy(item => item.AccountId.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture), StringComparer.Ordinal)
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

    public void Update(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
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
            if (item is not null && ReferenceEquals(SelectedAccount, item))
            {
                SelectedAccount = Items.FirstOrDefault();
            }

            RefreshDisambiguators();
            return;
        }

        _states[key] = state;
        _enabled[key] = isEnabled;
        if (item is null)
        {
            item = new AccountListItemViewModel(accountId, _timeProvider);
            Items.Insert(FindInsertIndex(key), item);
        }

        item.Update(state, isEnabled);
        RefreshDisambiguators();
        if (SelectedAccount is null)
        {
            SelectedAccount = item;
        }
    }

    public void Refresh()
    {
        foreach (var item in Items)
        {
            if (_states.TryGetValue(item.AccountId.Value, out var state))
            {
                item.Update(state, _enabled[item.AccountId.Value]);
            }
        }

        RefreshDisambiguators();
    }

    private int FindInsertIndex(Guid accountId)
    {
        if (_accountOrder.Count == 0)
        {
            return Items.Count;
        }

        var rank = OrderRank(accountId);
        if (rank >= 0)
        {
            for (var index = 0; index < Items.Count; index++)
            {
                var otherRank = OrderRank(Items[index].AccountId.Value);
                if (otherRank < 0 || otherRank > rank)
                {
                    return index;
                }
            }

            return Items.Count;
        }

        var firstUnlisted = 0;
        while (firstUnlisted < Items.Count && OrderRank(Items[firstUnlisted].AccountId.Value) >= 0)
        {
            firstUnlisted++;
        }

        var key = accountId.ToString("N", System.Globalization.CultureInfo.InvariantCulture);
        for (var index = firstUnlisted; index < Items.Count; index++)
        {
            if (OrderRank(Items[index].AccountId.Value) < 0 &&
                string.CompareOrdinal(
                    Items[index].AccountId.Value.ToString("N", System.Globalization.CultureInfo.InvariantCulture),
                    key) > 0)
            {
                return index;
            }
        }

        return Items.Count;
    }

    private int OrderRank(Guid accountId)
    {
        for (var index = 0; index < _accountOrder.Count; index++)
        {
            if (_accountOrder[index] == accountId)
            {
                return index;
            }
        }

        return -1;
    }

    private int OrderSortKey(Guid accountId)
    {
        var rank = OrderRank(accountId);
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

    public void ClearSelection() => SelectedAccount = null;
}
