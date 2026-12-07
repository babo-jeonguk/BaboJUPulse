using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Core.Accounts;


/// <summary>
/// Guards publication from one account generation. A new generation suppresses every
/// late result from the previous generation, including a read that finishes after a
/// disable, removal, or rebind. The guard is a small testable seam separate from the
/// provider adapter.
/// </summary>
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

    /// <summary>
    /// Adds the session-local runtime generation to a state that is read outside a
    /// publication callback. The consumer uses it only to discard stale condition state.
    /// </summary>
    public QuotaAccountState? Annotate(QuotaAccountState? state)
    {
        lock (_gate)
        {
            return state is null || _runtimeGeneration is not { } generation
                ? state
                : state with { RuntimeGeneration = generation };
        }
    }

    public bool TryPublish(object generation, Action publish)
    {
        ArgumentNullException.ThrowIfNull(generation);
        ArgumentNullException.ThrowIfNull(publish);

        lock (_gate)
        {
            if (!ReferenceEquals(_currentGeneration, generation))
            {
                return false;
            }

            publish();
            return true;
        }
    }

    /// <summary>
    /// Publishes a state annotated with the runtime generation guarded by this instance.
    /// A late result from a replaced generation is suppressed exactly like
    /// <see cref="TryPublish"/>.
    /// </summary>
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
