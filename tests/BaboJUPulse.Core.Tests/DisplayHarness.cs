using BaboJUPulse.Core.Presentation.Popup;
using BaboJUPulse.Core.Presentation.SharedUi.Accounts;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;
using static BaboJUPulse.Core.Tests.QuotaPresentationFixtures;

namespace BaboJUPulse.Core.Tests;

internal sealed class DisplayHarness
{
    internal DisplayHarness()
    {
        ViewModel = TestProviders.Popup(Time, TimeSpan.FromSeconds(3));
        Delivery = new QuotaDisplayDelivery(ViewModel, TryRead);
    }

    internal ManualTimeProvider Time { get; } = new(Start);

    internal TrayPopupViewModel ViewModel { get; }

    internal QuotaDisplayDelivery Delivery { get; }

    /// <summary>A missing id is unresolved; a null state is a confirmed absence.</summary>
    internal Dictionary<QuotaAccountId, QuotaAccountState?> Source { get; } = [];

    /// <summary>Ids whose read fails although it still hands out the state in the source.</summary>
    internal HashSet<QuotaAccountId> Unresolved { get; } = [];

    internal List<QuotaAccountId> Reads { get; } = [];

    internal Action<QuotaAccountId>? OnRead { get; set; }

    internal static QuotaAccountState Manual(QuotaAccountId accountId, QuotaRefreshStatus status) =>
        State(status, isExplicitManual: true, accountId: accountId) with { IsEnabled = true };

    internal AccountListItemViewModel AddRow(QuotaRefreshStatus status, bool isExplicitManual = true)
    {
        var accountId = QuotaAccountId.New();
        return Add(Manual(accountId, status) with { IsExplicitManual = isExplicitManual });
    }

    /// <summary>Adds a row whose only window resets one hour after the start.</summary>
    internal AccountListItemViewModel AddWindowRow(decimal used) =>
        Add(Windowed(QuotaAccountId.New(), used, Start.AddHours(1)));

    /// <summary>Gives the current state a window that resets five hours after the start.</summary>
    internal void ReplaceWindow(AccountListItemViewModel row, decimal used) =>
        Source[row.AccountId] = Windowed(row.AccountId, used, Start.AddHours(5));

    internal AccountListItemViewModel Row(QuotaAccountId accountId) =>
        ViewModel.AccountList.Items.Single(item => item.AccountId == accountId);

    internal void Hide(QuotaAccountId accountId) =>
        ViewModel.UpdateQuota(accountId, state: null, isEnabled: false);

    private static QuotaAccountState Windowed(QuotaAccountId accountId, decimal used, DateTimeOffset resetsAt)
    {
        var state = State(QuotaRefreshStatus.Ready, accountId: accountId);
        var window = new QuotaWindow(
            "5h",
            "5h",
            QuotaWindowDirection.Consumed,
            QuotaWindowValueKind.Percent,
            used,
            unit: null,
            resetsAt,
            TimeSpan.FromHours(5));
        return state with
        {
            IsEnabled = true,
            Observation = new QuotaObservation(
                state.Account,
                new QuotaSource("Fake provider", "1.0", QuotaDeliveryMode.OnDemand),
                Start,
                Start,
                [window],
                bankedResets: null,
                planLabel: null),
        };
    }

    private AccountListItemViewModel Add(QuotaAccountState state)
    {
        Source[state.Account.AccountId] = state;
        Delivery.ReconcileDirty([state.Account.AccountId]);
        return Row(state.Account.AccountId);
    }

    private bool TryRead(QuotaAccountId accountId, out QuotaAccountState? state)
    {
        Reads.Add(accountId);
        OnRead?.Invoke(accountId);
        return Source.TryGetValue(accountId, out state) && !Unresolved.Contains(accountId);
    }
}
