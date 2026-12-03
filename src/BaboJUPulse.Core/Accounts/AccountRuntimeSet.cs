using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;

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
    private readonly Dictionary<Guid, SemaphoreSlim> _lifecycleGates = [];
    private readonly List<AccountRuntime> _retired = [];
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

    /// <summary>
    /// Returns the lifecycle gate for one Account. A gate is created with the runtime
    /// and released only when the whole set is disposed, so an in-flight removal cannot
    /// race a newly created gate.
    /// </summary>
    internal SemaphoreSlim GetLifecycleGate(QuotaAccountId accountId)
    {
        lock (_gate)
        {
            if (!_lifecycleGates.TryGetValue(accountId.Value, out var gate))
            {
                gate = new SemaphoreSlim(1, 1);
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
                gate.CurrentCount == 0;
        }
    }

    public AccountRuntime GetOrCreate(AccountConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var accountId = new QuotaAccountId(configuration.AccountId);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_lifecycleGates.ContainsKey(accountId.Value))
            {
                _lifecycleGates.Add(accountId.Value, new SemaphoreSlim(1, 1));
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
    public async Task<bool> StopAllAsync()
    {
        AccountRuntime[] runtimes;
        lock (_gate)
        {
            runtimes = [.. _runtimes.Values];
        }

        var outcomes = await Task
            .WhenAll(runtimes.Select(runtime => runtime.StopAsync()))
            .ConfigureAwait(false);
        return outcomes.Any(timedOut => timedOut);
    }

    /// <summary>
    /// Completes only after every owned runtime, including one retained after a timed-out
    /// stop or removal, has actually finished its provider work. The bounded shutdown
    /// result does not satisfy this separately.
    /// </summary>
    public Task Completion
    {
        get
        {
            AccountRuntime[] runtimes;
            lock (_gate)
            {
                runtimes = [.. _runtimes.Values, .. _retired];
            }

            return runtimes.Length == 0
                ? Task.CompletedTask
                : Task.WhenAll(runtimes.Select(runtime => runtime.Completion));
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
}
