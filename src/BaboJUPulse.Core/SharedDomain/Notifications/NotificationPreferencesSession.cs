using BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

namespace BaboJUPulse.Core.SharedDomain.Notifications;

public enum NotificationPreferencesCommitOutcome
{
    Applied,
    Retry,
    Canceled,
}

/// <summary>
/// The result of one settings commit. <see cref="Preferences"/> is the state that may be
/// presented only for an <see cref="NotificationPreferencesCommitOutcome.Applied"/>
/// outcome.
/// </summary>
public sealed record NotificationPreferencesCommitResult(
    NotificationPreferencesCommitOutcome Outcome,
    NotificationPreferences Preferences);

/// <summary>
/// Owns initial-load and settings-session admission, the applied notification preferences,
/// and commit publication. A durable commit is applied immediately; a storage failure or
/// cancellation leaves the previously applied state in place, and a commit that finishes
/// after teardown is not published to the closing UI.
/// </summary>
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

    /// <summary>
    /// Waits for the shared initial load, then admits one settings session. A concurrent
    /// request returns false without creating a second draft or re-applying the startup
    /// load over a later committed preference.
    /// </summary>
    public Task<bool> TryBeginSettingsAsync(CancellationToken cancellationToken) =>
        _session.TryBeginSettingsAsync(cancellationToken);

    public void EndSettings() => _session.EndSettings();

    /// <summary>
    /// Commits one explicit settings result admitted after the initial load has been
    /// published. A commit before the first load completion returns Canceled without
    /// writing or changing applied state. A reset removes the durable document and applies
    /// the all-off defaults. A storage failure or cancellation before durable commit
    /// returns Retry/Canceled with the applied state unchanged.
    /// </summary>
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
