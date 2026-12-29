using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;

/// <summary>
/// Owns one <see cref="AccountRuntime"/> per local **QuotaAccountId**. It reuses the
/// account-scoped coordinator and publication gate rather than introducing a scheduler
/// or a provider registry. A removed runtime is retained only until its owned reads
/// actually complete.
/// </summary>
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

    /// <summary>
    /// The shared bound for enrollment validation, regular reads, and retired reads.
    /// </summary>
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
    /// Returns the lifecycle gate for one Account. A gate is created with the runtime
    /// and released only when the whole set is disposed, so an in-flight removal cannot
    /// race a newly created gate.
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

    /// <summary>
    /// Admits one in-process Account operation. Once shutdown starts, new operations are
    /// rejected and <see cref="Completion"/> waits for the admitted ones to finish.
    /// </summary>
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

    /// <summary>
    /// Removes one Account. Returns true when the runtime still owns an outstanding read
    /// and was retained until that read completes.
    /// </summary>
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

    /// <summary>
    /// Stops every owned runtime concurrently, so the overall wait is bounded by one
    /// stop grace rather than one grace per Account.
    /// </summary>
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
    /// Closes admission, lets already-admitted Account operations finish, stops every
    /// runtime they created, and waits for every owned read to actually complete. This is
    /// the ownership-drain boundary for application shutdown; <see cref="StopAllAsync"/>
    /// alone is bounded and may not include a runtime created by admitted work.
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
    /// Completes only after every owned runtime, including one retained after a timed-out
    /// stop or removal, and every admitted Account operation has actually finished. The
    /// bounded shutdown result does not satisfy this separately.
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
