namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

internal enum PreferenceCommitOutcome
{
    Applied,
    Retry,
    Canceled,
}

/// <summary>The outcome of one commit and the value that is applied after it.</summary>
internal readonly record struct PreferenceCommit<TPreferences>(
    PreferenceCommitOutcome Outcome,
    TPreferences Applied);

/// <summary>
/// The shared session lifecycle of one preference document. It shares one initial load,
/// admits one settings session at a time, keeps the applied value, and decides whether a
/// commit may still be published. The owner supplies the load and the write, and keeps
/// every rule about the content of its document.
/// </summary>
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

    /// <param name="load">Reads the document.</param>
    /// <param name="preferencesOf">Takes the preferences out of a load result.</param>
    /// <param name="unreadable">
    /// The result of an expected storage failure. Its preferences are the defaults that
    /// apply until the first load is recorded.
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

    /// <summary>
    /// Waits for the shared initial load, then admits one settings session. A concurrent
    /// request returns false without creating a second draft or re-applying the startup
    /// load over a later committed preference.
    /// </summary>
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
    /// Runs one write and applies its value. The write receives the applied value and
    /// returns the value to apply, or null when storage failed. A commit before the first
    /// load has been recorded is canceled without writing. A failed or canceled write keeps
    /// the applied value, and a write that finishes after <see cref="Stop"/> is not
    /// published.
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
