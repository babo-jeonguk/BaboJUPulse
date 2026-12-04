using BaboJUPulse.Core.Accounts;
using BaboJUPulse.Core.Quotas;

namespace BaboJUPulse.Accounts;

/// <summary>
/// Selects the explicit provider composition for enrollment and rebind. It is the host's
/// small lookup, not a provider registry shared by runtime or presentation. All provider
/// workflows share one enrollment reservation set and one operation bound.
/// </summary>
internal sealed class AccountEnrollmentCoordinator
{
    private readonly Dictionary<string, AccountEnrollmentWorkflow> _enrollments;
    private readonly AccountRuntimeSet _runtimes;

    internal AccountEnrollmentCoordinator(
        AccountRuntimeSet runtimes,
        AccountBindingWorkflow bindingWorkflow,
        IReadOnlyList<IQuotaProviderComposition> compositions,
        IProviderOperationLimiter operationLimiter,
        AccountEnrollmentReservations reservations)
    {
        ArgumentNullException.ThrowIfNull(runtimes);
        ArgumentNullException.ThrowIfNull(bindingWorkflow);
        ArgumentNullException.ThrowIfNull(compositions);
        ArgumentNullException.ThrowIfNull(operationLimiter);
        ArgumentNullException.ThrowIfNull(reservations);

        _runtimes = runtimes;
        _enrollments = new Dictionary<string, AccountEnrollmentWorkflow>(StringComparer.Ordinal);
        foreach (var composition in compositions)
        {
            _enrollments.Add(
                composition.ProviderId.Value,
                new AccountEnrollmentWorkflow(
                    runtimes,
                    bindingWorkflow,
                    composition,
                    operationLimiter,
                    reservations));
        }

        Providers = compositions
            .Select(composition => new AccountProviderChoice(
                composition.ProviderId,
                FormatDisplayName(composition.ProviderId),
                FormatDetail(composition.ProviderId)))
            .ToArray();
    }

    internal IReadOnlyList<AccountProviderChoice> Providers { get; }

    internal Task<AccountOperationResult> EnrollAsync(
        ProviderId providerId,
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        Find(providerId)?.EnrollAsync(request, cancellationToken) ?? Unsupported();

    internal Task<AccountOperationResult> EnrollAsync(
        ProviderId providerId,
        AccountEnrollmentRequest request,
        ReadOnlyMemory<byte> providerSecret,
        CancellationToken cancellationToken) =>
        Find(providerId)?.EnrollAsync(request, providerSecret, cancellationToken) ?? Unsupported();

    internal Task<AccountOperationResult> RebindAsync(
        QuotaAccountId accountId,
        AccountEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        if (!_runtimes.TryGet(accountId, out var runtime) ||
            runtime.Configuration is not { } configuration)
        {
            return Unsupported();
        }

        return Find(new ProviderId(configuration.ProviderId))?.RebindAsync(
            accountId,
            request,
            cancellationToken) ?? Unsupported();
    }

    private AccountEnrollmentWorkflow? Find(ProviderId providerId) =>
        _enrollments.TryGetValue(providerId.Value, out var enrollment) ? enrollment : null;

    private static Task<AccountOperationResult> Unsupported() =>
        Task.FromResult(AccountOperationResult.ProviderFailure(
            new QuotaReadFailure(QuotaFailureKind.Unsupported)));

    private static string FormatDisplayName(ProviderId providerId) => providerId.Value switch
    {
        "antigravity" => "Antigravity (unverified local context)",
        "claude-code" => "Claude Code (unverified local context)",
        "codex" => "Codex",
        "opencode-go" => "OpenCode Go",
        _ => providerId.Value,
    };

    private static string FormatDetail(ProviderId providerId) => providerId.Value switch
    {
        "antigravity" => "One account in this release. Antigravity documents one shared local sign-in and settings file, so independent concurrent account contexts are not available.",
        "claude-code" => "Multiple accounts are allowed. Each requires a distinct existing Claude Code configuration directory.",
        "codex" => "Multiple accounts are allowed. Each requires a distinct existing Codex home.",
        "opencode-go" => "Multiple accounts are allowed. Each requires its own key.",
        _ => "One account in this release.",
    };
}
