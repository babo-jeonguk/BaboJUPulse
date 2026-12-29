using BaboJUPulse.Core.SharedDomain.SharedInputs.SharedOperations;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

public sealed class NotificationPreferencesOperationHost : IDisposable
{
    private readonly NotificationPreferencesStore _store;
    private readonly SerializedOperationEngine _engine = new();

    public NotificationPreferencesOperationHost()
        : this(new NotificationPreferencesStore())
    {
    }

    internal NotificationPreferencesOperationHost(NotificationPreferencesStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
    }

    /// <summary>Read this before <see cref="Dispose"/>. A later read is not supported.</summary>
    public CancellationToken LifetimeToken => _engine.LifetimeToken;

    /// <summary>
    /// Completes after a stop, once all admitted work has ended. A timeout of <see cref="StopAsync"/>
    /// does not complete it.
    /// </summary>
    public Task Completion => _engine.Completion;

    public Task<NotificationPreferencesLoadResult> LoadAsync(CancellationToken cancellationToken) =>
        _engine.ExecuteAsync(_store.LoadAsync, cancellationToken);

    public Task<NotificationPreferencesStoreResult> SaveAsync(
        NotificationPreferences preferences,
        CancellationToken cancellationToken) =>
        _engine.ExecuteAsync(token => _store.SaveAsync(preferences, token), cancellationToken);

    public Task<NotificationPreferencesStoreResult> ResetAsync(CancellationToken cancellationToken) =>
        _engine.ExecuteAsync(_store.ResetAsync, cancellationToken);

    /// <summary>Returns true when admitted work still runs after <paramref name="grace"/>.</summary>
    public Task<bool> StopAsync(TimeSpan grace) => _engine.StopAsync(grace);

    public void Dispose() => _engine.Dispose();
}
