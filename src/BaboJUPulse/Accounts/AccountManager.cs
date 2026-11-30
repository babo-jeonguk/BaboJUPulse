using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;
using BaboJUPulse.Infrastructure;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Facade for one explicitly configured Codex account. Enrollment, local settings, and
/// the running refresh runtime are separate modules with their own responsibilities; the
/// shared operation gate keeps their local state transitions serialized.
/// </summary>
internal sealed class AccountManager : IDisposable
{
    private readonly AccountRuntime _runtime;
    private readonly AccountEnrollmentWorkflow _enrollment;
    private readonly AccountSettingsService _settings;
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private bool _disposed;

    internal AccountManager(
        LocalAccountStore store,
        TimeProvider timeProvider,
        Action<QuotaAccountState?, bool> publish,
        Action<string> showMessage)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(publish);
        ArgumentNullException.ThrowIfNull(showMessage);

        _runtime = new AccountRuntime(timeProvider, QuotaRefreshPolicy.Default, publish);
        var binding = new AccountBindingService(new WindowsAccountKeyStore(), timeProvider);
        var bindingWorkflow = new AccountBindingWorkflow(store, binding, _runtime);
        _enrollment = new AccountEnrollmentWorkflow(
            timeProvider,
            _runtime,
            bindingWorkflow,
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
        CodexEnrollmentInput input,
        CancellationToken cancellationToken) => _enrollment.EnrollAsync(input, cancellationToken);

    internal Task<AccountOperationResult> RebindAsync(CancellationToken cancellationToken) =>
        _enrollment.RebindAsync(cancellationToken);

    internal Task<AccountOperationResult> EnableAsync(CancellationToken cancellationToken) =>
        _settings.EnableAsync(cancellationToken);

    internal Task<AccountOperationResult> DisableAsync(CancellationToken cancellationToken) =>
        _settings.DisableAsync(cancellationToken);

    internal Task<AccountOperationResult> UpdateAliasAsync(string alias, CancellationToken cancellationToken) =>
        _settings.UpdateAliasAsync(alias, cancellationToken);

    internal Task<AccountOperationResult> RemoveAsync(CancellationToken cancellationToken) =>
        _settings.RemoveAsync(cancellationToken);

    internal Task<bool> StopAsync() => _runtime.StopAsync();

    internal AccountConfiguration? Configuration => _runtime.Configuration;

    internal static AccountManager CreateDefault(
        TimeProvider timeProvider,
        Action<QuotaAccountState?, bool> publish,
        Action<string> showMessage) =>
        new(new LocalAccountStore(), timeProvider, publish, showMessage);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _runtime.Dispose();
        _operationGate.Dispose();
    }
}
