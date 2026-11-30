using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Core.Quotas.Codex;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Facade for one explicitly configured provider account. The provider composition,
/// local settings, and running refresh runtime are separate modules; the shared
/// operation gate keeps their local state transitions serialized.
/// </summary>
internal sealed class AccountManager : IDisposable
{
    private readonly AccountRuntime _runtime;
    private readonly AccountEnrollmentWorkflow _enrollment;
    private readonly AccountSettingsService _settings;
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private bool _disposed;
    private bool _stopped;

    internal AccountManager(
        LocalAccountStore store,
        TimeProvider timeProvider,
        IQuotaProviderComposition composition,
        Action<QuotaAccountState?, bool> publish,
        Action<string> showMessage)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(composition);
        ArgumentNullException.ThrowIfNull(publish);
        ArgumentNullException.ThrowIfNull(showMessage);

        _runtime = new AccountRuntime(timeProvider, QuotaRefreshPolicy.Default, composition, publish);
        var binding = new AccountBindingService(new WindowsAccountKeyStore(), timeProvider);
        var bindingWorkflow = new AccountBindingWorkflow(store, binding, _runtime);
        _enrollment = new AccountEnrollmentWorkflow(
            _runtime,
            bindingWorkflow,
            composition,
            _operationGate);
        _settings = new AccountSettingsService(
            store,
            _runtime,
            binding,
            bindingWorkflow,
            showMessage,
            _operationGate);
    }

    internal bool IsEnabled => _runtime.IsEnabled;

    internal bool HasAccount => _runtime.HasAccount;

    internal QuotaAccountState? GetCurrentState() => _runtime.GetCurrentState();

    internal bool TryRequestRefresh(QuotaRefreshTrigger trigger) => _runtime.TryRequestRefresh(trigger);

    internal Task LoadAsync(CancellationToken cancellationToken) => _settings.LoadAsync(cancellationToken);

    internal Task<AccountOperationResult> EnrollAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) => _enrollment.EnrollAsync(request, cancellationToken);

    internal Task<AccountOperationResult> RebindAsync(
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) => _enrollment.RebindAsync(request, cancellationToken);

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

    internal static AccountManager CreateDefault(
        TimeProvider timeProvider,
        Action<QuotaAccountState?, bool> publish,
        Action<string> showMessage) =>
        new(
            new LocalAccountStore(),
            timeProvider,
            new CodexProviderComposition(timeProvider),
            publish,
            showMessage);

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
