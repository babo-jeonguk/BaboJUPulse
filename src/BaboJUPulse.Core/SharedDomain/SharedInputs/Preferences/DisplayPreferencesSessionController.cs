namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

public enum DisplayPreferencesCommitOutcome
{
    Applied,
    Retry,
    Canceled,
}

/// <summary>
/// The result of one settings commit. <see cref="Preferences"/> and
/// <see cref="AccountOrder"/> are the state that may be presented only for an
/// <see cref="DisplayPreferencesCommitOutcome.Applied"/> outcome.
/// </summary>
public sealed record DisplayPreferencesCommitResult(
    DisplayPreferencesCommitOutcome Outcome,
    DisplayPreferences Preferences,
    IReadOnlyList<Guid> AccountOrder);

/// <summary>
/// Owns initial-load and settings-session admission, the applied display preferences, and
/// commit publication. The coordinator supplies the account snapshot and dialog surface;
/// this boundary decides whether a session may start, whether a commit is published, and
/// whether the applied state must remain unchanged after cancellation or teardown.
/// </summary>
public sealed class DisplayPreferencesSessionController
{
    private readonly DisplayPreferencesOperationHost _operations;
    private readonly PreferenceSession<DisplayPreferences, DisplayPreferencesLoadResult> _session;

    public DisplayPreferencesSessionController(DisplayPreferencesOperationHost operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        _operations = operations;
        _session = new(
            operations.LoadAsync,
            result => result.Preferences,
            new DisplayPreferencesLoadResult(
                DisplayPreferences.Default,
                DisplayPreferencesLoadStatus.Invalid));
    }

    public DisplayPreferences Applied => _session.Applied;

    public bool IsAccepting => _session.IsAccepting;

    public Task<DisplayPreferencesLoadResult> LoadAsync(CancellationToken cancellationToken) =>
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
    /// Commits one draft admitted after the initial load has been published. A commit
    /// before the first load completion returns Canceled without writing or changing
    /// applied state. A storage failure or cancellation before durable commit returns
    /// Retry/Canceled with the applied state unchanged. A durable commit that finishes
    /// after teardown returns Canceled so the closing UI is not published.
    /// </summary>
    public async Task<DisplayPreferencesCommitResult> CommitAsync(
        DisplayPreferencesDraft draft,
        AccountOrderSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(snapshot);

        IReadOnlyList<Guid>? defaultOrder = null;
        var commit = await _session.CommitAsync(
            async (applied, token) =>
            {
                var built = draft.Build(
                    applied.AccountOrder,
                    snapshot.Accounts,
                    snapshot.IsAuthoritative);
                if (!draft.ResetRequested || !snapshot.IsAuthoritative)
                {
                    var saved = await _operations.SaveAsync(built, token).ConfigureAwait(false);
                    return saved.IsSuccess ? built : null;
                }

                var reset = await _operations.ResetAsync(token).ConfigureAwait(false);
                if (!reset.IsSuccess)
                {
                    return null;
                }

                // The session publishes the defaults when this returns, so the order that
                // is presented with them must be ready first.
                defaultOrder = DefaultOrder(snapshot);
                return DisplayPreferences.Default;
            },
            cancellationToken).ConfigureAwait(false);
        return commit.Outcome switch
        {
            PreferenceCommitOutcome.Applied => new DisplayPreferencesCommitResult(
                DisplayPreferencesCommitOutcome.Applied,
                commit.Applied,
                defaultOrder ?? commit.Applied.AccountOrder),
            PreferenceCommitOutcome.Retry => Unchanged(DisplayPreferencesCommitOutcome.Retry, commit.Applied),
            _ => Unchanged(DisplayPreferencesCommitOutcome.Canceled, commit.Applied),
        };
    }

    public void Stop() => _session.Stop();

    private static IReadOnlyList<Guid> DefaultOrder(AccountOrderSnapshot snapshot) =>
        AccountOrderReconciler.Reconcile(
            [],
            [],
            snapshot.Accounts.Select(account => account.AccountId).ToArray(),
            configuredAccountsAuthoritative: true);

    private static DisplayPreferencesCommitResult Unchanged(
        DisplayPreferencesCommitOutcome outcome,
        DisplayPreferences applied) =>
        new(outcome, applied, applied.AccountOrder);
}
