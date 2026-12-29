using BaboJUPulse.Core.SharedDomain.SharedInputs.SharedOperations;

namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

/// <summary>
/// Owns and serializes display-preference load, save, and reset operations. Initial load
/// and settings commits cannot overlap, and shutdown closes admission, cancels admitted
/// work, and exposes <see cref="Completion"/> so the application-lifetime collection owner
/// is retained until any filesystem work actually ends or the process terminates.
/// </summary>
public sealed class DisplayPreferencesOperationHost : IDisposable
{
    private readonly DisplayPreferencesStore _store;
    private readonly SerializedOperationEngine _engine = new();

    public DisplayPreferencesOperationHost()
        : this(new DisplayPreferencesStore())
    {
    }

    internal DisplayPreferencesOperationHost(DisplayPreferencesStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    /// <summary>
    /// The token is captured by the caller before disposal and cancelled when shutdown
    /// stops admission. Reading the token after <see cref="Dispose"/> is not supported.
    /// </summary>
    public CancellationToken LifetimeToken => _engine.LifetimeToken;

    /// <summary>
    /// Completes only after every admitted load, save, or reset has actually ended. The
    /// bounded <see cref="StopAsync"/> result does not satisfy this separately.
    /// </summary>
    public Task Completion => _engine.Completion;

    public Task<DisplayPreferencesLoadResult> LoadAsync(CancellationToken cancellationToken) =>
        _engine.ExecuteAsync(_store.LoadAsync, cancellationToken);

    public Task<DisplayPreferencesStoreResult> SaveAsync(
        DisplayPreferences preferences,
        CancellationToken cancellationToken) =>
        _engine.ExecuteAsync(token => _store.SaveAsync(preferences, token), cancellationToken);

    public Task<DisplayPreferencesStoreResult> ResetAsync(CancellationToken cancellationToken) =>
        _engine.ExecuteAsync(_store.ResetAsync, cancellationToken);

    /// <summary>
    /// Stops admission and cancels admitted work. Returns true when admitted operations
    /// did not end within <paramref name="grace"/>; <see cref="Completion"/> still tracks
    /// their actual end so ownership is not released early.
    /// </summary>
    public Task<bool> StopAsync(TimeSpan grace) => _engine.StopAsync(grace);

    public void Dispose() => _engine.Dispose();
}
