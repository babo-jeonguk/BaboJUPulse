using BaboJUPulse.Core.Preferences;

namespace BaboJUPulse.Core.Notifications;

public enum NotificationPreferencesCommitOutcome
{
    Applied,
    Retry,
    Canceled,
}

/// <summary>
/// The result of one settings commit. <see cref="Preferences"/> is the state that may be
/// presented only for an <see cref="NotificationPreferencesCommitOutcome.Applied"/>
/// outcome.
/// </summary>
public sealed record NotificationPreferencesCommitResult(
    NotificationPreferencesCommitOutcome Outcome,
    NotificationPreferences Preferences);

/// <summary>
/// Owns initial-load and settings-session admission, the applied notification preferences,
/// and commit publication. A durable commit is applied immediately; a storage failure or
/// cancellation leaves the previously applied state in place, and a commit that finishes
/// after teardown is not published to the closing UI.
/// </summary>
public sealed class NotificationPreferencesSession
{
    private readonly NotificationPreferencesOperationHost _operations;
    private readonly object _gate = new();
    private readonly PreferenceSettingsAdmission _settingsAdmission = new();
    private Task<NotificationPreferencesLoadResult>? _loadTask;
    private NotificationPreferences _applied = NotificationPreferences.Default;
    private bool _loadRecorded;
    private bool _accepting = true;

    public NotificationPreferencesSession(NotificationPreferencesOperationHost operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        _operations = operations;
    }

    public NotificationPreferences Applied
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

    public Task<NotificationPreferencesLoadResult> LoadAsync(CancellationToken cancellationToken) =>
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

        lock (_gate)
        {
            if (!_accepting)
            {
                return false;
            }
        }

        return _settingsAdmission.TryBegin();
    }

    public void EndSettings() => _settingsAdmission.End();

    /// <summary>
    /// Commits one explicit settings result admitted after the initial load has been
    /// published. A commit before the first load completion returns Canceled without
    /// writing or changing applied state. A reset removes the durable document and applies
    /// the all-off defaults. A storage failure or cancellation before durable commit
    /// returns Retry/Canceled with the applied state unchanged.
    /// </summary>
    public async Task<NotificationPreferencesCommitResult> CommitAsync(
        NotificationPreferences preferences,
        bool resetRequested,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        lock (_gate)
        {
            if (!_accepting || !_loadRecorded)
            {
                return CurrentLocked(NotificationPreferencesCommitOutcome.Canceled);
            }
        }

        NotificationPreferencesStoreResult result;
        try
        {
            result = resetRequested
                ? await _operations.ResetAsync(cancellationToken).ConfigureAwait(false)
                : await _operations.SaveAsync(preferences, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return Current(NotificationPreferencesCommitOutcome.Canceled);
        }

        if (!IsAccepting)
        {
            return Current(NotificationPreferencesCommitOutcome.Canceled);
        }

        if (!result.IsSuccess)
        {
            return Current(NotificationPreferencesCommitOutcome.Retry);
        }

        var applied = resetRequested ? NotificationPreferences.Default : preferences;
        lock (_gate)
        {
            if (!_accepting)
            {
                return CurrentLocked(NotificationPreferencesCommitOutcome.Canceled);
            }

            _applied = applied;
            return new NotificationPreferencesCommitResult(
                NotificationPreferencesCommitOutcome.Applied,
                applied);
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _accepting = false;
        }
    }

    private async Task<NotificationPreferencesLoadResult> AwaitLoadAsync(CancellationToken cancellationToken)
    {
        var load = GetOrStartLoad(cancellationToken);
        var completed = false;
        NotificationPreferencesLoadResult result;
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

    private Task<NotificationPreferencesLoadResult> GetOrStartLoad(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_accepting)
            {
                throw new OperationCanceledException("Notification preference operations have stopped.");
            }

            if (_loadTask is null || _loadTask.IsCanceled || _loadTask.IsFaulted)
            {
                _loadTask = LoadWithFallbackAsync(cancellationToken);
            }

            return _loadTask;
        }
    }

    private async Task<NotificationPreferencesLoadResult> LoadWithFallbackAsync(CancellationToken cancellationToken)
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
            return new NotificationPreferencesLoadResult(
                NotificationPreferences.Default,
                NotificationPreferencesLoadStatus.Invalid);
        }
    }

    private void ClearFailedLoad(Task<NotificationPreferencesLoadResult> load)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_loadTask, load) && _accepting)
            {
                _loadTask = null;
            }
        }
    }

    private void RecordLoadOnce(NotificationPreferences preferences)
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

    private NotificationPreferencesCommitResult Current(NotificationPreferencesCommitOutcome outcome)
    {
        lock (_gate)
        {
            return CurrentLocked(outcome);
        }
    }

    private NotificationPreferencesCommitResult CurrentLocked(NotificationPreferencesCommitOutcome outcome) =>
        new(outcome, _applied);
}
