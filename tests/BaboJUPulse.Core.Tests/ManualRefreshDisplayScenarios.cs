using System.ComponentModel;
using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Presentation;
using BaboJUPulse.Core.Quotas;
using static BaboJUPulse.Core.Tests.QuotaPresentationFixtures;

namespace BaboJUPulse.Core.Tests;

internal sealed class RowStatusHistory
{
    private readonly List<string> _statuses = [];
    private readonly AccountListItemViewModel _row;

    internal RowStatusHistory(AccountListItemViewModel row)
    {
        _row = row;
        _statuses.Add(row.StatusText);
        row.PropertyChanged += OnChanged;
    }

    internal IReadOnlyList<string> Values => _statuses;

    private void OnChanged(object? sender, PropertyChangedEventArgs args)
    {
        _ = sender;
        if (string.Equals(
                args.PropertyName,
                nameof(AccountListItemViewModel.StatusText),
                StringComparison.Ordinal))
        {
            _statuses.Add(_row.StatusText);
        }
    }
}

internal sealed record DisplayRowSnapshot(
    string StatusText,
    PresentationTone StatusTone,
    string AccessibleName,
    string TooltipText,
    string RefreshTooltip,
    bool CanRefresh,
    bool IsRefreshing);

internal sealed record QuotaPublicationRecord(
    QuotaAccountId AccountId,
    QuotaAccountState? State,
    bool IsEnabled);

internal sealed record ReplacementDisplayResult(
    DisplayRowSnapshot Row,
    bool IsExplicitManualReadRunning,
    bool StateIsEnabled,
    QuotaAccountState? State,
    long? AdmissionGeneration,
    string DetailAfterReplacement,
    DisplayRowSnapshot AfterTick,
    bool RunningAfterTick);

internal sealed record QueuedRefreshResult(
    DisplayRowSnapshot AfterClick,
    DisplayRowSnapshot AfterDrain,
    DisplayRowSnapshot Terminal,
    bool RunningAfterDrain,
    bool RunningAtTerminal,
    string DetailDuringRead);

internal sealed record InstantTerminalResult(
    IReadOnlyList<string> StatusHistory,
    string DetailDuringRead,
    DisplayRowSnapshot BeforeDrainAfterTerminal,
    DisplayRowSnapshot Terminal,
    bool RunningAtTerminal);

internal sealed record OldRemovalResult(
    bool ReplacementRowKept,
    string ReplacementStatus,
    bool RemovedRowRestored,
    IReadOnlyList<QuotaAccountId> RemainingItemIds);

internal sealed record UnresolvedRegisteredResult(
    bool DeferredAfterDrain,
    bool RowVisibleAfterDrain,
    IReadOnlyList<QuotaAccountId> AppliedIdsDuringDrain,
    bool RowVisibleAfterTick,
    bool DeferredAfterTick,
    string StatusAfterTick);

internal sealed record DisableDisplayResult(
    bool RunningBeforeDisable,
    bool OtherAccountStillRunning,
    bool DisabledRowRefreshing,
    string OtherRowStatus,
    bool AutomaticRunning);

internal static class DisplayRefreshScenarios
{
    internal static async Task<ReplacementDisplayResult> RunReplacementWithoutAttemptTimeAsync()
    {
        using var fixture = DisplayRuntimeFixture.Create();
        await DisplayRuntimeActions.ActivateAsync(fixture);
        fixture.Drain();
        Assert.True(fixture.ClickExplicit(fixture.AccountId, out var admission));
        await DisplayRuntimeWaits.WaitForProviderCallsAsync(fixture, 1);
        await DisplayRuntimeWaits.WaitForRuntimeStatusAsync(fixture, fixture.AccountId, QuotaRefreshStatus.Ready);
        await DisplayRuntimeActions.ReplaceRuntimeAsync(fixture);
        fixture.Drain();
        var state = fixture.CurrentState(fixture.AccountId);
        var result = new ReplacementDisplayResult(
            Snapshot(fixture.Row(fixture.AccountId)),
            fixture.ViewModel.IsExplicitManualReadRunning,
            state?.IsEnabled == true,
            state,
            admission?.RuntimeGeneration,
            fixture.ViewModel.Quota.StatusText,
            Snapshot(fixture.Row(fixture.AccountId)),
            false);
        fixture.Tick();
        return result with
        {
            AfterTick = Snapshot(fixture.Row(fixture.AccountId)),
            RunningAfterTick = fixture.ViewModel.IsExplicitManualReadRunning,
        };
    }

    internal static async Task<QueuedRefreshResult> RunQueuedWaitingBeforeClickAsync()
    {
        using var fixture = DisplayRuntimeFixture.Create();
        fixture.Provider.Blocks();
        await DisplayRuntimeActions.ActivateAsync(fixture);
        fixture.Drain();
        fixture.InvalidateQuota(fixture.AccountId);
        Assert.True(fixture.ClickExplicit(fixture.AccountId, out _));
        var afterClick = Snapshot(fixture.Row(fixture.AccountId));
        var detailDuringRead = fixture.ViewModel.Quota.StatusText;
        fixture.Drain();
        var afterDrain = Snapshot(fixture.Row(fixture.AccountId));
        var runningAfterDrain = fixture.ViewModel.IsExplicitManualReadRunning;
        fixture.Provider.ReleaseSuccess();
        await DisplayRuntimeWaits.WaitForRuntimeStatusAsync(fixture, fixture.AccountId, QuotaRefreshStatus.Ready);
        fixture.Drain();
        var result = new QueuedRefreshResult(
            afterClick,
            afterDrain,
            Snapshot(fixture.Row(fixture.AccountId)),
            runningAfterDrain,
            fixture.ViewModel.IsExplicitManualReadRunning,
            detailDuringRead);
        return result;
    }

    internal static async Task<InstantTerminalResult> RunInstantTerminalBeforeDrainAsync()
    {
        using var fixture = DisplayRuntimeFixture.Create();
        fixture.Provider.ReturnsFailure(QuotaFailureKind.PreflightRejected);
        await DisplayRuntimeActions.ActivateAsync(fixture);
        fixture.Drain();
        var row = fixture.Row(fixture.AccountId);
        if (row is null)
        {
            throw new InvalidOperationException("The expected account row was not present.");
        }

        var history = new RowStatusHistory(row);
        Assert.True(fixture.ClickExplicit(fixture.AccountId, out _));
        var detailDuringRead = fixture.ViewModel.Quota.StatusText;
        await DisplayRuntimeWaits.WaitForRuntimeStatusAsync(
            fixture,
            fixture.AccountId,
            QuotaRefreshStatus.PreflightRejected);
        var beforeDrain = Snapshot(fixture.Row(fixture.AccountId));
        fixture.Drain();
        return new InstantTerminalResult(
            history.Values,
            detailDuringRead,
            beforeDrain,
            Snapshot(fixture.Row(fixture.AccountId)),
            fixture.ViewModel.IsExplicitManualReadRunning);
    }

    internal static async Task<OldRemovalResult> RunOldRemovalAndPayloadAsync()
    {
        using var fixture = DisplayRuntimeFixture.Create();
        await DisplayRuntimeActions.ActivateAsync(fixture);
        fixture.Drain();
        Assert.False(await DisplayRuntimeActions.RemoveRuntimeAsync(fixture));
        await DisplayRuntimeActions.ActivateReplacementRuntimeAsync(fixture);
        fixture.Drain();
        var replacementRow = fixture.Row(fixture.AccountId);
        var kept = replacementRow is not null;
        var replacementStatus = replacementRow?.StatusText ?? string.Empty;

        Assert.True(fixture.ClickExplicit(fixture.AccountId, out _));
        await DisplayRuntimeWaits.WaitForProviderCallsAsync(fixture, 1);
        await DisplayRuntimeWaits.WaitForRuntimeStatusAsync(fixture, fixture.AccountId, QuotaRefreshStatus.Ready);
        _ = await DisplayRuntimeActions.RemoveRuntimeAsync(fixture);
        fixture.Drain();
        var remaining = fixture.ViewModel.AccountList.Items
            .Select(item => item.AccountId)
            .ToArray();
        return new OldRemovalResult(
            kept,
            replacementStatus,
            remaining.Length > 0,
            remaining);
    }

    internal static async Task<UnresolvedRegisteredResult> RunUnresolvedRegisteredIdAsync()
    {
        using var fixture = DisplayRuntimeFixture.Create();
        fixture.InvalidateQuota(fixture.AccountId);
        fixture.Drain();
        var deferredAfterDrain = fixture.DeferredAccountIds.Contains(fixture.AccountId);
        var visibleAfterDrain = fixture.Row(fixture.AccountId) is not null;
        var appliedDuringDrain = fixture.AppliedAccountIds.ToArray();
        await DisplayRuntimeActions.ActivateAsync(fixture);
        fixture.Tick();
        var row = fixture.Row(fixture.AccountId);
        var result = new UnresolvedRegisteredResult(
            deferredAfterDrain,
            visibleAfterDrain,
            appliedDuringDrain,
            row is not null,
            fixture.DeferredAccountIds.Contains(fixture.AccountId),
            row?.StatusText ?? string.Empty);
        return result;
    }

    internal static async Task<DisableDisplayResult> RunDisableOnlyThisAccountAsync()
    {
        using var fixture = DisplayRuntimeFixture.Create();
        fixture.Provider.Blocks();
        await DisplayRuntimeActions.ActivateAsync(fixture);
        fixture.Drain();
        Assert.True(fixture.ClickExplicit(fixture.AccountId, out _));
        var otherId = QuotaAccountId.New();
        fixture.ViewModel.UpdateQuota(
            otherId,
            State(QuotaRefreshStatus.Refreshing, isExplicitManual: true, accountId: otherId),
            isEnabled: true);
        var runningBeforeDisable = fixture.ViewModel.IsExplicitManualReadRunning;
        DisplayRuntimeActions.PublishDisabled(fixture);
        fixture.Drain();
        var otherRow = fixture.Row(otherId);
        var result = new DisableDisplayResult(
            runningBeforeDisable,
            fixture.ViewModel.IsExplicitManualReadRunning,
            fixture.Row(fixture.AccountId)?.IsRefreshing == true,
            otherRow?.StatusText ?? string.Empty,
            false);
        fixture.ViewModel.UpdateQuota(
            otherId,
            State(QuotaRefreshStatus.Refreshing, isExplicitManual: false, accountId: otherId),
            isEnabled: true);
        fixture.Provider.ReleaseSuccess();
        return result with { AutomaticRunning = fixture.ViewModel.IsExplicitManualReadRunning };
    }

    internal static async Task<IReadOnlyList<QuotaPublicationRecord>> RunPublicationPayloadsAsync()
    {
        using var fixture = DisplayRuntimeFixture.Create();
        fixture.Provider.ReturnsFailure(QuotaFailureKind.PreflightRejected);
        await DisplayRuntimeActions.ActivateAsync(fixture);
        fixture.Drain();
        Assert.True(fixture.ClickExplicit(fixture.AccountId, out _));
        await DisplayRuntimeWaits.WaitForRuntimeStatusAsync(
            fixture,
            fixture.AccountId,
            QuotaRefreshStatus.PreflightRejected);
        fixture.Drain();
        _ = await DisplayRuntimeActions.RemoveRuntimeAsync(fixture);
        fixture.Drain();
        return fixture.Publications;
    }

    private static DisplayRowSnapshot Snapshot(AccountListItemViewModel? row)
    {
        if (row is null)
        {
            throw new InvalidOperationException("The expected account row was not present.");
        }

        return new DisplayRowSnapshot(
            row.StatusText,
            row.StatusTone,
            row.AccessibleName,
            row.TooltipText,
            row.RefreshTooltip,
            row.CanRefresh,
            row.IsRefreshing);
    }
}

internal sealed class DisplayRuntimeFixture : IDisposable
{
    private readonly ManualTimeProvider _time =
        new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly AccountRuntimeSet _set;
    private readonly TrayPopupViewModel _viewModel;
    private readonly DisplayQuotaPipeline _pipeline;

    private DisplayRuntimeFixture()
    {
        Account = TestAccount.Create("antigravity", "Manual");
        AccountId = new QuotaAccountId(Account.Configuration.AccountId);
        Provider = RuntimeManualSupport.CreateProvider(Account.Configuration);
        _viewModel = new TrayPopupViewModel(_time, TimeSpan.FromSeconds(3));
        _pipeline = new DisplayQuotaPipeline(_viewModel, ReadState);
        _set = CreateSet();
        _ = _set.GetOrCreate(Account.Configuration);
    }

    internal TestAccount Account { get; }

    internal QuotaAccountId AccountId { get; }

    internal QuotaRefreshFakeProvider Provider { get; }

    internal TrayPopupViewModel ViewModel => _viewModel;

    internal AccountRuntimeSet Set => _set;

    internal IReadOnlyList<QuotaAccountId> AppliedAccountIds => _pipeline.AppliedAccountIds;

    internal IReadOnlyList<QuotaAccountId> DeferredAccountIds => _pipeline.DeferredAccountIds;

    internal IReadOnlyList<QuotaPublicationRecord> Publications => _pipeline.Publications;

    internal static DisplayRuntimeFixture Create() => new();

    internal bool ClickExplicit(QuotaAccountId accountId, out QuotaAccountState? admission)
    {
        admission = null;
        if (!_set.TryGet(accountId, out var runtime) ||
            !runtime.TryRequestRowRefresh(out admission))
        {
            return false;
        }

        var row = Row(accountId);
        if (row is not { IsExplicitManual: true })
        {
            return true;
        }

        if (admission is not null)
        {
            _viewModel.UpdateQuota(accountId, admission, admission.IsEnabled);
        }
        else if (_set.TryReadCurrentState(accountId, out var current))
        {
            _viewModel.UpdateQuota(accountId, current, current?.IsEnabled == true);
        }

        return true;
    }

    internal void InvalidateQuota(QuotaAccountId accountId) => _pipeline.InvalidateQuota(accountId);

    internal void Drain() => _pipeline.Drain();

    internal void Tick() => _pipeline.Tick();

    internal AccountListItemViewModel? Row(QuotaAccountId accountId) =>
        _viewModel.AccountList.Items.FirstOrDefault(item => item.AccountId == accountId);

    internal QuotaAccountState? CurrentState(QuotaAccountId accountId) =>
        _set.TryReadCurrentState(accountId, out var state) ? state : null;

    public void Dispose()
    {
        Provider.ReleaseSuccess();
        _pipeline.Stop();
        _set.Dispose();
    }

    private AccountRuntimeSet CreateSet() =>
        new(
            _time,
            new QuotaRefreshPolicy(minimumManualRefreshAge: TimeSpan.Zero),
            new QuotaProviderCompositionResolver(
            [
                new ManualComposition(
                    Account.Configuration.ProviderId,
                    () => Provider),
            ]),
            PublishQuota);

    private bool ReadState(QuotaAccountId accountId, out QuotaAccountState? state) =>
        _set.TryReadCurrentState(accountId, out state);

    private void PublishQuota(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled) =>
        _pipeline.Publish(accountId, state, isEnabled);
}

internal static class DisplayRuntimeActions
{
    internal static async Task ActivateAsync(DisplayRuntimeFixture fixture) =>
        Assert.Equal(
            QuotaActivationOutcome.Activated,
            await BoundedWait.ForAsync(
                fixture.Set.ActivateAsync(
                    fixture.Account.Configuration,
                    fixture.Account.Key,
                    CancellationToken.None),
                "the account activation"));

    internal static Task<QuotaActivationOutcome> ReplaceRuntimeAsync(DisplayRuntimeFixture fixture) =>
        BoundedWait.ForAsync(
            fixture.Set.ActivateAsync(
                fixture.Account.Configuration,
                fixture.Account.Key,
                CancellationToken.None),
            "the replacement activation");

    internal static async Task ActivateReplacementRuntimeAsync(DisplayRuntimeFixture fixture)
    {
        var runtime = fixture.Set.GetOrCreate(fixture.Account.Configuration);
        Assert.Equal(
            QuotaActivationOutcome.Activated,
            await BoundedWait.ForAsync(
                runtime.ActivateAsync(
                    fixture.Account.Configuration,
                    fixture.Account.Key,
                    CancellationToken.None),
                "the replacement runtime activation"));
    }

    internal static Task<bool> RemoveRuntimeAsync(DisplayRuntimeFixture fixture) =>
        BoundedWait.ForAsync(
            fixture.Set.RemoveAsync(fixture.AccountId),
            "the account removal");

    internal static void PublishDisabled(DisplayRuntimeFixture fixture)
    {
        Assert.True(fixture.Set.TryGet(fixture.AccountId, out var runtime));
        runtime.PublishDisabled();
    }
}

internal static class DisplayRuntimeWaits
{
    internal static Task WaitForProviderCallsAsync(DisplayRuntimeFixture fixture, int count) =>
        BoundedWait.ForAsync(
            fixture.Provider.WaitForCallsAsync(count),
            $"the provider to reach {count} calls");

    internal static async Task WaitForRuntimeStatusAsync(
        DisplayRuntimeFixture fixture,
        QuotaAccountId accountId,
        QuotaRefreshStatus status)
    {
        await BoundedWait.UntilAsync(
            () => fixture.Set.TryReadCurrentState(accountId, out var state) &&
                state?.Status == status,
            $"the runtime status to become {status}");
    }
}

internal sealed class DisplayQuotaPipeline
{
    private readonly TrayPopupViewModel _viewModel;
    private readonly TryReadQuotaState _reader;
    private readonly LatestMetricPublicationBuffer _buffer = new();
    private readonly QuotaDisplayDelivery _delivery;
    private readonly List<QuotaPublicationRecord> _publications = [];
    private readonly List<QuotaAccountId> _appliedAccounts = [];
    private readonly object _gate = new();

    internal DisplayQuotaPipeline(TrayPopupViewModel viewModel, TryReadQuotaState reader)
    {
        _viewModel = viewModel;
        _reader = reader;
        _delivery = new QuotaDisplayDelivery(_reader, ApplyState);
    }

    internal IReadOnlyList<QuotaAccountId> AppliedAccountIds
    {
        get
        {
            lock (_gate)
            {
                return [.. _appliedAccounts];
            }
        }
    }

    internal IReadOnlyList<QuotaAccountId> DeferredAccountIds => _delivery.DeferredAccountIds;

    internal IReadOnlyList<QuotaPublicationRecord> Publications
    {
        get
        {
            lock (_gate)
            {
                return [.. _publications];
            }
        }
    }

    internal void Publish(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        lock (_gate)
        {
            _publications.Add(new QuotaPublicationRecord(accountId, state, isEnabled));
        }

        _ = _buffer.InvalidateQuota(accountId);
    }

    internal void InvalidateQuota(QuotaAccountId accountId) => _ = _buffer.InvalidateQuota(accountId);

    internal void Drain()
    {
        var batch = _buffer.Drain();
        foreach (var accountId in batch.DirtyQuotaAccounts)
        {
            _ = _delivery.ApplyCurrent(accountId);
        }
    }

    internal void Tick()
    {
        _viewModel.RefreshFreshness();
        var visible = _viewModel.AccountList.Items.Select(item => item.AccountId).ToArray();
        var visibleSet = visible.ToHashSet();
        var seen = new HashSet<QuotaAccountId>(visible);
        var ids = new List<QuotaAccountId>(visible);
        foreach (var deferred in _delivery.DeferredAccountIds)
        {
            if (seen.Add(deferred))
            {
                ids.Add(deferred);
            }
        }

        foreach (var accountId in ids)
        {
            var isVisible = visibleSet.Contains(accountId);
            var resolved = _delivery.ApplyCurrent(accountId, out var state);
            if (resolved && isVisible && state is not null)
            {
                lock (_gate)
                {
                    _publications.Add(new QuotaPublicationRecord(accountId, state, state.IsEnabled));
                }
            }
        }
    }

    internal void Stop()
    {
        _delivery.Stop();
        _buffer.Stop();
    }

    private void ApplyState(QuotaAccountId accountId, QuotaAccountState? state, bool isEnabled)
    {
        lock (_gate)
        {
            _appliedAccounts.Add(accountId);
        }

        _viewModel.UpdateQuota(accountId, state, isEnabled);
    }
}
