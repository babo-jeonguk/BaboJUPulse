using System.Collections.ObjectModel;
using System.Globalization;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

/// <summary>
/// One configured **Account** available to the settings draft. The local
/// <see cref="QuotaAccountId"/> is the ordering key; the label is never used to route.
/// </summary>
public sealed record AccountOrderEntry(
    Guid AccountId,
    string ProviderName,
    string Alias,
    bool Enabled,
    bool IsRecoverable = false)
{
    public string DisplayName =>
        string.Create(
            CultureInfo.CurrentCulture,
            $"{ProviderName} · {Alias}{StatusSuffix} ({ShortId})");

    public string AccessibleName =>
        string.Create(
            CultureInfo.CurrentCulture,
            $"{ProviderName}, {Alias}, {(Enabled ? "enabled" : "disabled")}, {(IsRecoverable ? "recoverable, " : string.Empty)}account {ShortId}");

    public string StatusTag => IsRecoverable ? "Recoverable" : Enabled ? string.Empty : "Off";

    public bool HasStatusTag => !string.IsNullOrEmpty(StatusTag);

    public string StatusTooltip => IsRecoverable
        ? "Recoverable record that can be identified safely; still listed for ordering."
        : Enabled
            ? string.Empty
            : "Monitoring is disabled; this account is still listed for ordering.";

    public string TooltipText
    {
        get
        {
            var details = new List<string>(3)
            {
                $"{ProviderName} · {Alias}",
                Enabled ? "Enabled" : "Disabled",
            };
            if (IsRecoverable)
            {
                details.Add("Recoverable record; still listed for ordering.");
            }

            details.Add($"Local account {ShortId}");
            return string.Join("\n", details);
        }
    }

    private string StatusSuffix => string.IsNullOrEmpty(StatusTag) ? string.Empty : $" ({StatusTag})";

    private string ShortId => AccountId.ToString("N", CultureInfo.InvariantCulture)[..6];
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
/// The uncommitted account-order draft. It never changes durable preferences or the
/// applied view state until the caller saves it successfully. Ordering is by local
/// account ID and saving always writes the fixed metric layout.
/// </summary>
public sealed class DisplayPreferencesDraft
{
    private IReadOnlyList<Guid> _baselineVisibleOrder;

    public DisplayPreferencesDraft(
        DisplayPreferences preferences,
        IReadOnlyList<AccountOrderEntry> accounts)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(accounts);

        RebuildFrom(preferences, accounts);
        _baselineVisibleOrder = AccountOrderIds;
    }

    public ObservableCollection<AccountOrderEntry> AccountOrder { get; } = [];

    public bool ResetRequested { get; private set; }

    public IReadOnlyList<Guid> AccountOrderIds =>
        AccountOrder.Select(account => account.AccountId).ToArray();

    public bool IsDirty =>
        ResetRequested ||
        !AccountOrderIds.SequenceEqual(_baselineVisibleOrder);

    public bool MoveAccount(Guid accountId, int slot)
    {
        var from = IndexOf(accountId);
        if (from < 0 || slot < 0 || slot > AccountOrder.Count)
        {
            return false;
        }

        var target = slot > from ? slot - 1 : slot;
        if (target == from)
        {
            return false;
        }

        AccountOrder.Move(from, target);
        ResetRequested = false;
        return true;
    }

    public bool MoveAccountUp(Guid accountId)
    {
        var index = IndexOf(accountId);
        return index > 0 && MoveAccount(accountId, index - 1);
    }

    public bool MoveAccountDown(Guid accountId)
    {
        var index = IndexOf(accountId);
        return index >= 0 && MoveAccount(accountId, index + 2);
    }

    public void ResetToDefaults(IReadOnlyList<AccountOrderEntry> accounts)
    {
        ArgumentNullException.ThrowIfNull(accounts);

        AccountOrder.Clear();
        foreach (var account in accounts
                     .OrderBy(
                         account => account.AccountId.ToString("N", CultureInfo.InvariantCulture),
                         StringComparer.Ordinal)
                     .GroupBy(account => account.AccountId)
                     .Select(group => group.First()))
        {
            AccountOrder.Add(account);
        }

        ResetRequested = true;
    }

    internal static IReadOnlyDictionary<Guid, AccountOrderEntry> IndexUniqueAccounts(
        IReadOnlyList<AccountOrderEntry> accounts) =>
        accounts
            .GroupBy(account => account.AccountId)
            .ToDictionary(group => group.Key, group => group.First());

    public void ResetToApplied(
        DisplayPreferences preferences,
        IReadOnlyList<AccountOrderEntry> accounts)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(accounts);

        RebuildFrom(preferences, accounts);
        ResetRequested = false;
        _baselineVisibleOrder = AccountOrderIds;
    }

    public void AcceptApplied(
        DisplayPreferences preferences,
        IReadOnlyList<Guid> accountOrder,
        IReadOnlyList<AccountOrderEntry> accounts)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(accountOrder);
        ArgumentNullException.ThrowIfNull(accounts);

        var byId = IndexUniqueAccounts(accounts);
        var orderedIds = AccountOrderReconciler.Reconcile(
            accountOrder,
            preferences.AccountOrder,
            accounts.Select(account => account.AccountId).ToArray(),
            configuredAccountsAuthoritative: true);
        AccountOrder.Clear();
        foreach (var accountId in orderedIds)
        {
            if (byId.TryGetValue(accountId, out var entry))
            {
                AccountOrder.Add(entry);
            }
        }

        ResetRequested = false;
        _baselineVisibleOrder = AccountOrderIds;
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
            Metrics = DisplayPreferences.Default.Metrics,
            AccountOrder = AccountOrderReconciler.Reconcile(
                AccountOrderIds,
                preservedOrder,
                currentAccounts.Select(account => account.AccountId).ToArray(),
                currentAccountsAuthoritative),
        };
    }

    private void RebuildFrom(
        DisplayPreferences preferences,
        IReadOnlyList<AccountOrderEntry> accounts)
    {
        var currentIds = accounts.Select(account => account.AccountId).ToArray();
        var order = AccountOrderReconciler.Reconcile(
            preferences.AccountOrder,
            [],
            currentIds,
            configuredAccountsAuthoritative: true);
        var byId = IndexUniqueAccounts(accounts);
        AccountOrder.Clear();
        foreach (var accountId in order)
        {
            if (byId.TryGetValue(accountId, out var entry))
            {
                AccountOrder.Add(entry);
            }
        }
    }

    private int IndexOf(Guid accountId)
    {
        for (var index = 0; index < AccountOrder.Count; index++)
        {
            if (AccountOrder[index].AccountId == accountId)
            {
                return index;
            }
        }

        return -1;
    }
}
