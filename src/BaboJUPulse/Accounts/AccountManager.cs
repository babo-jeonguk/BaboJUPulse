using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Accounts;

public sealed record AccountProviderChoice(ProviderId ProviderId, string DisplayName);

/// <summary>
/// Facade for one explicitly configured provider account. Provider enrollment,
/// composition resolution, local settings, and the running refresh runtime are separate
/// modules; the shared operation gate keeps their local state transitions serialized.
/// </summary>
internal sealed class AccountManager : IDisposable
{
    private readonly AccountRuntime _runtime;
    private readonly AccountEnrollmentCoordinator _enrollment;
    private readonly AccountSettingsService _settings;
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private bool _disposed;
    private bool _stopped;

    internal AccountManager(
        LocalAccountStore store,
        TimeProvider timeProvider,
        IReadOnlyList<IQuotaProviderComposition> compositions,
        Action<QuotaAccountState?, bool> publish,
        Action<string> showMessage)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(compositions);
        ArgumentNullException.ThrowIfNull(publish);
        ArgumentNullException.ThrowIfNull(showMessage);

        if (compositions.Count == 0)
        {
            throw new ArgumentException("At least one provider composition is required.", nameof(compositions));
        }

        var components = AccountManagerComposition.Create(
            new AccountManagerInputs(
                store,
                timeProvider,
                compositions,
                _operationGate,
                publish,
                showMessage));
        _runtime = components.Runtime;
        _enrollment = components.Enrollment;
        _settings = components.Settings;
    }

    internal IReadOnlyList<AccountProviderChoice> Providers => _enrollment.Providers;

    internal bool IsEnabled => _runtime.IsEnabled;

    internal bool HasAccount => _runtime.HasAccount;

    internal QuotaAccountState? GetCurrentState() => _runtime.GetCurrentState();

    internal bool TryRequestRefresh(QuotaRefreshTrigger trigger) => _runtime.TryRequestRefresh(trigger);

    internal Task LoadAsync(CancellationToken cancellationToken) => _settings.LoadAsync(cancellationToken);

    internal Task<AccountOperationResult> EnrollAsync(
        ProviderId providerId,
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        _enrollment.EnrollAsync(providerId, request, cancellationToken);

    internal Task<AccountOperationResult> EnrollAsync(
        ProviderId providerId,
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken) =>
        _enrollment.EnrollAsync(providerId, request, providerSecret, cancellationToken);

    internal Task<AccountOperationResult> RebindAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        _enrollment.RebindAsync(request, cancellationToken);

    internal Task<AccountOperationResult> EnableAsync(CancellationToken cancellationToken) =>
        _settings.EnableAsync(cancellationToken);

    internal Task<AccountOperationResult> DisableAsync(CancellationToken cancellationToken) =>
        _settings.DisableAsync(cancellationToken);

    internal Task<AccountOperationResult> UpdateAliasAsync(string alias, CancellationToken cancellationToken) =>
        _settings.UpdateAliasAsync(alias, cancellationToken);

    internal Task<AccountOperationResult> RemoveAsync(CancellationToken cancellationToken) =>
        _settings.RemoveAsync(cancellationToken);

    internal async Task<bool> StopAsync()
    {
        var timedOut = false;
        await _operationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            timedOut = await _runtime.StopAsync().ConfigureAwait(false);
            _stopped = true;
        }
        finally
        {
            _operationGate.Release();
        }

        return timedOut;
    }

    internal AccountConfiguration? Configuration => _runtime.Configuration;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _runtime.Dispose();
        if (_stopped)
        {
            _operationGate.Dispose();
        }
    }
}
