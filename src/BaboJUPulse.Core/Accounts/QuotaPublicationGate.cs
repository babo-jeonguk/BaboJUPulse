namespace BaboJUPulse.Core.Accounts;


/// <summary>
/// Guards publication from one account generation. A new generation suppresses every
/// late result from the previous generation, including a read that finishes after a
/// disable, removal, or rebind. The guard is a small testable seam separate from the
/// provider adapter.
/// </summary>
public sealed class QuotaPublicationGate
{
    private readonly object _gate = new();
    private object? _currentGeneration;

    public static object CreateGeneration() => new();

    public void Activate(object generation)
    {
        ArgumentNullException.ThrowIfNull(generation);
        lock (_gate)
        {
            _currentGeneration = generation;
        }
    }

    public void Invalidate()
    {
        lock (_gate)
        {
            _currentGeneration = null;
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
}
