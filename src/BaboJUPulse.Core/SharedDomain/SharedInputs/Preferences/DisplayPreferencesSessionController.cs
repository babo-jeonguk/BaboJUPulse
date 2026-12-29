namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Preferences;

public enum DisplayPreferencesCommitOutcome
{
    Applied,
    Retry,
    Canceled,
}

/// <summary>
/// <see cref="Preferences"/> and <see cref="AccountOrder"/> may be presented only after an
/// <see cref="DisplayPreferencesCommitOutcome.Applied"/> outcome.
/// </summary>
public sealed record DisplayPreferencesCommitResult(
    DisplayPreferencesCommitOutcome Outcome,
    DisplayPreferences Preferences,
    IReadOnlyList<Guid> AccountOrder);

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

    /// <summary>Waits for the initial load. Returns false while another session is open.</summary>
    public Task<bool> TryBeginSettingsAsync(CancellationToken cancellationToken) =>
        _session.TryBeginSettingsAsync(cancellationToken);

    public void EndSettings() => _session.EndSettings();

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
