namespace BaboJUPulse.Core.Preferences;

public enum DisplayPreferencesCommitOutcome
{
    Applied,
    Retry,
    Canceled,
}

/// <summary>
/// The result of one settings commit. <see cref="Preferences"/> and
/// <see cref="AccountOrder"/> are the state that may be presented only for an
/// <see cref="DisplayPreferencesCommitOutcome.Applied"/> outcome.
/// </summary>
public sealed record DisplayPreferencesCommitResult(
    DisplayPreferencesCommitOutcome Outcome,
    DisplayPreferences Preferences,
    IReadOnlyList<Guid> AccountOrder);

/// <summary>
/// Owns initial-load and settings-session admission, the applied display preferences, and
/// commit publication. The coordinator supplies the account snapshot and dialog surface;
/// this boundary decides whether a session may start, whether a commit is published, and
/// whether the applied state must remain unchanged after cancellation or teardown.
/// </summary>
public sealed class DisplayPreferencesSessionController
{
    private readonly DisplayPreferencesOperationHost _operations;
    private readonly PreferenceSettingsAdmission _settingsAdmission = new();
    private readonly object _gate = new();
    private Task<DisplayPreferencesLoadResult>? _loadTask;
    private DisplayPreferences _applied = DisplayPreferences.Default;
    private bool _loadRecorded;
    private bool _accepting = true;

    public DisplayPreferencesSessionController(DisplayPreferencesOperationHost operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        _operations = operations;
    }

    public DisplayPreferences Applied
    {
        get
        {
            lock (_gate)
            {
                return _applied;
            }
        }
    }

    public bool IsAccepting
    {
        get
        {
            lock (_gate)
            {
                return _accepting;
            }
        }
    }

    public Task<DisplayPreferencesLoadResult> LoadAsync(CancellationToken cancellationToken) =>
        AwaitLoadAsync(cancellationToken);

    /// <summary>
    /// Waits for the shared initial load, then admits one settings session. A concurrent
    /// request returns false without creating a second draft or re-applying the startup
    /// load over a later committed preference.
    /// </summary>
    public async Task<bool> TryBeginSettingsAsync(CancellationToken cancellationToken)
    {
        try
        {
            _ = await AwaitLoadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        if (!IsAccepting)
        {
            return false;
        }

        return _settingsAdmission.TryBegin();
    }

    public void EndSettings() => _settingsAdmission.End();

    /// <summary>
    /// Commits one draft admitted after the initial load has been published. A commit
    /// before the first load completion returns Canceled without writing or changing
    /// applied state. A storage failure or cancellation before durable commit returns
    /// Retry/Canceled with the applied state unchanged. A durable commit that finishes
    /// after teardown returns Canceled so the closing UI is not published.
    /// </summary>
    public async Task<DisplayPreferencesCommitResult> CommitAsync(
        DisplayPreferencesDraft draft,
        AccountOrderSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(snapshot);

        lock (_gate)
        {
            if (!_accepting || !_loadRecorded)
            {
                return CurrentLocked(DisplayPreferencesCommitOutcome.Canceled);
            }
        }

        var applied = Applied;
        var built = draft.Build(
            applied.AccountOrder,
            snapshot.Accounts,
            snapshot.IsAuthoritative);
        var deleteOnReset = draft.ResetRequested && snapshot.IsAuthoritative;
        DisplayPreferencesStoreResult result;
        try
        {
            result = deleteOnReset
                ? await _operations.ResetAsync(cancellationToken).ConfigureAwait(false)
                : await _operations.SaveAsync(built, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return Current(DisplayPreferencesCommitOutcome.Canceled);
        }

        if (!IsAccepting)
        {
            return Current(DisplayPreferencesCommitOutcome.Canceled);
        }

        if (!result.IsSuccess)
        {
            return Current(DisplayPreferencesCommitOutcome.Retry);
        }

        if (deleteOnReset)
        {
            var defaultOrder = AccountOrderReconciler.Reconcile(
                [],
                [],
                snapshot.Accounts.Select(account => account.AccountId).ToArray(),
                configuredAccountsAuthoritative: true);
            return SetApplied(
                DisplayPreferences.Default,
                defaultOrder,
                DisplayPreferencesCommitOutcome.Applied);
        }

        return SetApplied(
            built,
            built.AccountOrder,
            DisplayPreferencesCommitOutcome.Applied);
    }

    public void Stop()
    {
        lock (_gate)
        {
            _accepting = false;
        }
    }

    private async Task<DisplayPreferencesLoadResult> AwaitLoadAsync(CancellationToken cancellationToken)
    {
        var load = GetOrStartLoad(cancellationToken);
        var completed = false;
        DisplayPreferencesLoadResult result;
        try
        {
            result = await load.ConfigureAwait(false);
            completed = true;
        }
        finally
        {
            if (!completed)
            {
                ClearFailedLoad(load);
            }
        }

        RecordLoadOnce(result.Preferences);
        return result;
    }

    private Task<DisplayPreferencesLoadResult> GetOrStartLoad(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_accepting)
            {
                throw new OperationCanceledException("Display preference operations have stopped.");
            }

            if (_loadTask is null || _loadTask.IsCanceled || _loadTask.IsFaulted)
            {
                _loadTask = LoadWithFallbackAsync(cancellationToken);
            }

            return _loadTask;
        }
    }

    private async Task<DisplayPreferencesLoadResult> LoadWithFallbackAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _operations.LoadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
            return new DisplayPreferencesLoadResult(
                DisplayPreferences.Default,
                DisplayPreferencesLoadStatus.Invalid);
        }
    }

    private void ClearFailedLoad(Task<DisplayPreferencesLoadResult> load)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_loadTask, load) && _accepting)
            {
                _loadTask = null;
            }
        }
    }

    private void RecordLoadOnce(DisplayPreferences preferences)
    {
        lock (_gate)
        {
            if (!_accepting || _loadRecorded)
            {
                return;
            }

            _applied = preferences;
            _loadRecorded = true;
        }
    }

    private static bool IsExpectedStorageFailure(Exception exception) =>
        exception is IOException or
            UnauthorizedAccessException or
            InvalidOperationException or
            NotSupportedException or
            System.Security.SecurityException;

    private DisplayPreferencesCommitResult SetApplied(
        DisplayPreferences preferences,
        IReadOnlyList<Guid> accountOrder,
        DisplayPreferencesCommitOutcome outcome)
    {
        lock (_gate)
        {
            if (!_accepting)
            {
                return CurrentLocked(DisplayPreferencesCommitOutcome.Canceled);
            }

            _applied = preferences;
            return new DisplayPreferencesCommitResult(outcome, preferences, accountOrder);
        }
    }

    private DisplayPreferencesCommitResult Current(DisplayPreferencesCommitOutcome outcome)
    {
        lock (_gate)
        {
            return CurrentLocked(outcome);
        }
    }

    private DisplayPreferencesCommitResult CurrentLocked(DisplayPreferencesCommitOutcome outcome) =>
        new(outcome, _applied, _applied.AccountOrder);
}
