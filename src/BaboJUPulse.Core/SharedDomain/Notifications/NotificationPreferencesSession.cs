using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

public enum NotificationPreferencesCommitOutcome
{
    Applied,
    Retry,
    Canceled,
}

/// <summary>
/// <see cref="Preferences"/> may be presented only after an
/// <see cref="NotificationPreferencesCommitOutcome.Applied"/> outcome.
/// </summary>
public sealed record NotificationPreferencesCommitResult(
    NotificationPreferencesCommitOutcome Outcome,
    NotificationPreferences Preferences);

public sealed class NotificationPreferencesSession
{
    private readonly NotificationPreferencesOperationHost _operations;
    private readonly PreferenceSession<NotificationPreferences, NotificationPreferencesLoadResult> _session;

    public NotificationPreferencesSession(NotificationPreferencesOperationHost operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        _operations = operations;
        _session = new(
            operations.LoadAsync,
            result => result.Preferences,
            new NotificationPreferencesLoadResult(
                NotificationPreferences.Default,
                NotificationPreferencesLoadStatus.Invalid));
    }

    public NotificationPreferences Applied => _session.Applied;

    public bool IsAccepting => _session.IsAccepting;

    public Task<NotificationPreferencesLoadResult> LoadAsync(CancellationToken cancellationToken) =>
        _session.LoadAsync(cancellationToken);

    /// <summary>Waits for the initial load. Returns false while another session is open.</summary>
    public Task<bool> TryBeginSettingsAsync(CancellationToken cancellationToken) =>
        _session.TryBeginSettingsAsync(cancellationToken);

    public void EndSettings() => _session.EndSettings();

    public async Task<NotificationPreferencesCommitResult> CommitAsync(
        NotificationPreferences preferences,
        bool resetRequested,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        var commit = await _session.CommitAsync(
            async (_, token) =>
            {
                var result = resetRequested
                    ? await _operations.ResetAsync(token).ConfigureAwait(false)
                    : await _operations.SaveAsync(preferences, token).ConfigureAwait(false);
                return !result.IsSuccess ? null
                    : resetRequested ? NotificationPreferences.Default
                    : preferences;
            },
            cancellationToken).ConfigureAwait(false);
        return new NotificationPreferencesCommitResult(
            commit.Outcome switch
            {
                PreferenceCommitOutcome.Applied => NotificationPreferencesCommitOutcome.Applied,
                PreferenceCommitOutcome.Retry => NotificationPreferencesCommitOutcome.Retry,
                _ => NotificationPreferencesCommitOutcome.Canceled,
            },
            commit.Applied);
    }

    public void Stop() => _session.Stop();
}
