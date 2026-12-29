namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

internal enum PreferenceCommitOutcome
{
    Applied,
    Retry,
    Canceled,
}

internal readonly record struct PreferenceCommit<TPreferences>(
    PreferenceCommitOutcome Outcome,
    TPreferences Applied);

internal sealed class PreferenceSession<TPreferences, TLoadResult>
    where TPreferences : class
    where TLoadResult : class
{
    private readonly Func<CancellationToken, Task<TLoadResult>> _load;
    private readonly Func<TLoadResult, TPreferences> _preferencesOf;
    private readonly TLoadResult _unreadable;
    private readonly object _gate = new();
    private Task<TLoadResult>? _loadTask;
    private TPreferences _applied;
    private int _settingsActive;
    private bool _loadRecorded;
    private bool _accepting = true;

    /// <param name="unreadable">
    /// The result after an expected storage failure. Its defaults apply until the first load is recorded.
    /// </param>
    internal PreferenceSession(
        Func<CancellationToken, Task<TLoadResult>> load,
        Func<TLoadResult, TPreferences> preferencesOf,
        TLoadResult unreadable)
    {
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(preferencesOf);
        ArgumentNullException.ThrowIfNull(unreadable);

        _load = load;
        _preferencesOf = preferencesOf;
        _unreadable = unreadable;
        _applied = preferencesOf(unreadable);
    }

    internal TPreferences Applied
    {
        get
        {
            lock (_gate)
            {
                return _applied;
            }
        }
    }

    internal bool IsAccepting
    {
        get
        {
            lock (_gate)
            {
                return _accepting;
            }
        }
    }

    internal async Task<TLoadResult> LoadAsync(CancellationToken cancellationToken)
    {
        var load = GetOrStartLoad(cancellationToken);
        var completed = false;
        TLoadResult result;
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

        RecordLoadOnce(_preferencesOf(result));
        return result;
    }

    /// <summary>Waits for the initial load. Returns false while another session is open.</summary>
    internal async Task<bool> TryBeginSettingsAsync(CancellationToken cancellationToken)
    {
        try
        {
            _ = await LoadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }

        return IsAccepting && Interlocked.CompareExchange(ref _settingsActive, 1, 0) == 0;
    }

    internal void EndSettings() => Volatile.Write(ref _settingsActive, 0);

    /// <summary>
    /// The write gets the applied value and returns the value to apply, or null when the storage
    /// failed.
    /// </summary>
    internal async Task<PreferenceCommit<TPreferences>> CommitAsync(
        Func<TPreferences, CancellationToken, Task<TPreferences?>> write,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(write);

        TPreferences applied;
        lock (_gate)
        {
            if (!_accepting || !_loadRecorded)
            {
                return new(PreferenceCommitOutcome.Canceled, _applied);
            }

            applied = _applied;
        }

        TPreferences? written;
        try
        {
            written = await write(applied, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new(PreferenceCommitOutcome.Canceled, Applied);
        }

        lock (_gate)
        {
            if (!_accepting)
            {
                return new(PreferenceCommitOutcome.Canceled, _applied);
            }

            if (written is null)
            {
                return new(PreferenceCommitOutcome.Retry, _applied);
            }

            _applied = written;
            return new(PreferenceCommitOutcome.Applied, written);
        }
    }

    internal void Stop()
    {
        lock (_gate)
        {
            _accepting = false;
        }
    }

    private Task<TLoadResult> GetOrStartLoad(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!_accepting)
            {
                throw new OperationCanceledException("Preference operations have stopped.");
            }

            if (_loadTask is null || _loadTask.IsCanceled || _loadTask.IsFaulted)
            {
                _loadTask = LoadWithFallbackAsync(cancellationToken);
            }

            return _loadTask;
        }
    }

    private async Task<TLoadResult> LoadWithFallbackAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _load(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (IsExpectedStorageFailure(exception))
        {
            return _unreadable;
        }
    }

    private void ClearFailedLoad(Task<TLoadResult> load)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_loadTask, load) && _accepting)
            {
                _loadTask = null;
            }
        }
    }

    private void RecordLoadOnce(TPreferences preferences)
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
}
