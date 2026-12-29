using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

public sealed class AccountRuntimeSet : IAccountActivation, IDisposable
{
    private readonly TimeProvider _timeProvider;
    private readonly QuotaRefreshPolicy _policy;
    private readonly AccountProviderFactory _providerFactory;
    private readonly IProviderOperationLimiter _operationLimiter;
    private readonly Action<QuotaAccountId, QuotaAccountState?, bool> _publish;
    private readonly object _gate = new();
    private readonly Dictionary<Guid, AccountRuntime> _runtimes = [];
    private readonly Dictionary<Guid, AccountLifecycleGate> _lifecycleGates = [];
    private readonly List<AccountRuntime> _retired = [];
    private readonly TaskCompletionSource _operationsDrained =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task<bool>? _stopTask;
    private int _activeOperations;
    private bool _acceptingOperations = true;
    private bool _disposed;

    public AccountRuntimeSet(
        TimeProvider timeProvider,
        QuotaRefreshPolicy policy,
        QuotaProviderCompositionResolver compositions,
        Action<QuotaAccountId, QuotaAccountState?, bool> publish,
        Func<AccountConfiguration, byte[]?>? providerSecretReader = null,
        IProviderOperationLimiter? operationLimiter = null)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(compositions);
        ArgumentNullException.ThrowIfNull(publish);

        _timeProvider = timeProvider;
        _policy = policy;
        _operationLimiter = operationLimiter ?? new ProviderOperationLimiter();
        _providerFactory = new AccountProviderFactory(
            compositions,
            providerSecretReader,
            _operationLimiter);
        _publish = publish;
    }

    public IProviderOperationLimiter OperationLimiter => _operationLimiter;

    public IReadOnlyList<AccountRuntime> Runtimes
    {
        get
        {
            lock (_gate)
            {
                return [.. _runtimes.Values];
            }
        }
    }

    public bool TryGet(
        QuotaAccountId accountId,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out AccountRuntime? runtime)
    {
        lock (_gate)
        {
            if (_runtimes.TryGetValue(accountId.Value, out var found))
            {
                runtime = found;
                return true;
            }
        }

        runtime = null;
        return false;
    }

    internal bool TryReadCurrentState(QuotaAccountId accountId, out QuotaAccountState? state)
    {
        AccountRuntime runtime;
        lock (_gate)
        {
            if (!_runtimes.TryGetValue(accountId.Value, out var found))
            {
                state = null;
                return true;
            }

            runtime = found;
        }

        if (!runtime.TryReadCurrentState(out state))
        {
            return false;
        }

        lock (_gate)
        {
            if (!_runtimes.TryGetValue(accountId.Value, out var current) ||
                !ReferenceEquals(current, runtime))
            {
                state = null;
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// A gate is kept until the whole set is disposed, so that a running removal cannot race a new
    /// gate.
    /// </summary>
    internal AccountLifecycleGate GetLifecycleGate(QuotaAccountId accountId)
    {
        lock (_gate)
        {
            ThrowIfDisposedLocked();
            if (!_lifecycleGates.TryGetValue(accountId.Value, out var gate))
            {
                gate = new AccountLifecycleGate();
                _lifecycleGates.Add(accountId.Value, gate);
            }

            return gate;
        }
    }

    internal bool IsLifecycleGateHeld(QuotaAccountId accountId)
    {
        lock (_gate)
        {
            return _lifecycleGates.TryGetValue(accountId.Value, out var gate) &&
                gate.IsHeld;
        }
    }

    /// <summary>Returns null once shutdown has started.</summary>
    internal IDisposable? TryBeginOperation()
    {
        lock (_gate)
        {
            if (_disposed || !_acceptingOperations)
            {
                return null;
            }

            _activeOperations++;
            return new OperationScope(this);
        }
    }

    private void EndOperation()
    {
        lock (_gate)
        {
            _activeOperations--;
            TrySignalOperationsDrainedLocked();
        }
    }

    private void CloseAdmissionLocked()
    {
        _acceptingOperations = false;
        TrySignalOperationsDrainedLocked();
    }

    private void TrySignalOperationsDrainedLocked()
    {
        if (!_acceptingOperations && _activeOperations == 0)
        {
            _operationsDrained.TrySetResult();
        }
    }

    private void ThrowIfDisposedLocked()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    public AccountRuntime GetOrCreate(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var accountId = new QuotaAccountId(configuration.AccountId);
        lock (_gate)
        {
            ThrowIfDisposedLocked();
            if (!_lifecycleGates.ContainsKey(accountId.Value))
            {
                _lifecycleGates.Add(accountId.Value, new AccountLifecycleGate());
            }

            if (_runtimes.TryGetValue(accountId.Value, out var existing))
            {
                return existing;
            }

            var created = new AccountRuntime(
                _timeProvider,
                _policy,
                _providerFactory,
                (state, enabled) => _publish(accountId, state, enabled));
            _runtimes.Add(accountId.Value, created);
            return created;
        }
    }

    public async Task<QuotaActivationOutcome> ActivateAsync(
        AccountConfiguration configuration,
        byte[] key,
        CancellationToken cancellationToken = default)
    {
        var runtime = GetOrCreate(configuration);
        return await runtime.ActivateAsync(configuration, key, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> StopAsync(QuotaAccountId accountId)
    {
        if (!TryGet(accountId, out var runtime))
        {
            return false;
        }

        return await runtime.StopAsync().ConfigureAwait(false);
    }

    /// <summary>Returns true when a read still runs. The runtime is then kept until that read ends.</summary>
    public async Task<bool> RemoveAsync(QuotaAccountId accountId)
    {
        AccountRuntime runtime;
        lock (_gate)
        {
            if (!_runtimes.TryGetValue(accountId.Value, out var found))
            {
                return false;
            }

            _ = _runtimes.Remove(accountId.Value);
            runtime = found;
        }

        var timedOut = await runtime.RemoveAsync().ConfigureAwait(false);
        if (timedOut)
        {
            lock (_gate)
            {
                _retired.Add(runtime);
            }

            _ = runtime.RetiredReadsCompletion.ContinueWith(
                completed =>
                {
                    _ = completed.Exception;
                    lock (_gate)
                    {
                        _retired.Remove(runtime);
                    }

                    runtime.Dispose();
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return true;
        }

        runtime.Dispose();
        return false;
    }

    public Task<bool> StopAllAsync()
    {
        lock (_gate)
        {
            CloseAdmissionLocked();
            if (_stopTask is not null)
            {
                return _stopTask;
            }

            _stopTask = StopAllCoreAsync([.. _runtimes.Values]);
            return _stopTask;
        }
    }

    private static async Task<bool> StopAllCoreAsync(IReadOnlyList<AccountRuntime> runtimes)
    {
        var outcomes = await Task
            .WhenAll(runtimes.Select(runtime => runtime.StopAsync()))
            .ConfigureAwait(false);
        return outcomes.Any(timedOut => timedOut);
    }

    /// <summary>
    /// Unlike <see cref="StopAllAsync"/>, also waits for admitted operations and for reads that outlive
    /// the grace.
    /// </summary>
    public async Task<bool> StopAndCompleteAsync()
    {
        var timedOut = await StopAllAsync().ConfigureAwait(false);
        await WaitForOperationsDrainedAsync().ConfigureAwait(false);
        timedOut |= await StopCurrentRuntimesAsync().ConfigureAwait(false);
        await Completion.ConfigureAwait(false);
        return timedOut;
    }

    private Task WaitForOperationsDrainedAsync()
    {
        lock (_gate)
        {
            return _operationsDrained.Task;
        }
    }

    private Task<bool> StopCurrentRuntimesAsync()
    {
        AccountRuntime[] runtimes;
        lock (_gate)
        {
            runtimes = [.. _runtimes.Values];
        }

        return StopAllCoreAsync(runtimes);
    }

    /// <summary>
    /// Covers the runtimes at the time of the call, also removed ones. It covers the admitted operations
    /// only when admission has already closed.
    /// </summary>
    public Task Completion
    {
        get
        {
            AccountRuntime[] runtimes;
            bool admissionClosed;
            lock (_gate)
            {
                runtimes = [.. _runtimes.Values, .. _retired];
                admissionClosed = !_acceptingOperations;
            }

            var tasks = runtimes
                .Select(runtime => runtime.Completion)
                .ToList();
            if (admissionClosed)
            {
                lock (_gate)
                {
                    tasks.Add(_operationsDrained.Task);
                }
            }

            return tasks.Count == 0
                ? Task.CompletedTask
                : Task.WhenAll(tasks);
        }
    }

    public void Dispose()
    {
        AccountRuntime[] runtimes;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CloseAdmissionLocked();
            runtimes = [.. _runtimes.Values, .. _retired];
            _runtimes.Clear();
            _retired.Clear();
            foreach (var gate in _lifecycleGates.Values)
            {
                gate.Dispose();
            }

            _lifecycleGates.Clear();
        }

        foreach (var runtime in runtimes)
        {
            runtime.Dispose();
        }

        if (_operationLimiter is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    private sealed class OperationScope : IDisposable
    {
        private AccountRuntimeSet? _owner;

        internal OperationScope(AccountRuntimeSet owner) => _owner = owner;

        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            owner?.EndOperation();
        }
    }
}
