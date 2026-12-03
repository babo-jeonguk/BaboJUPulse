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
    private AccountListItemViewModel? _selectedAccount;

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
            item = new AccountListItemViewModel(accountId);
            Items.Add(item);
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
