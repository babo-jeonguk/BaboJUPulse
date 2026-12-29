using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.SharedDomain.Accounts;


public sealed class QuotaPublicationGate
{
    private static long _nextRuntimeGeneration;

    private readonly object _gate = new();
    private object? _currentGeneration;
    private long? _runtimeGeneration;

    public static object CreateGeneration() => new();

    public void Activate(object generation)
    {
        ArgumentNullException.ThrowIfNull(generation);
        lock (_gate)
        {
            _currentGeneration = generation;
            _runtimeGeneration = Interlocked.Increment(ref _nextRuntimeGeneration);
        }
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _currentGeneration = null;
            _runtimeGeneration = null;
        }
    }

    /// <summary>Adds the runtime generation, which a consumer uses only to discard stale state.</summary>
    public QuotaAccountState? Annotate(QuotaAccountState? state)
    {
        lock (_gate)
        {
            return state is null || _runtimeGeneration is not { } generation
                ? state
                : state with { RuntimeGeneration = generation };
        }
    }

    /// <summary>Returns false for a late result of a replaced generation.</summary>
    public bool TryPublishState(
        object generation,
        QuotaAccountState state,
        Action<QuotaAccountState> publish)
    {
        ArgumentNullException.ThrowIfNull(generation);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(publish);

        lock (_gate)
        {
            if (!ReferenceEquals(_currentGeneration, generation))
            {
                return false;
            }

            publish(_runtimeGeneration is { } runtimeGeneration
                ? state with { RuntimeGeneration = runtimeGeneration }
                : state);
            return true;
        }
    }
}
