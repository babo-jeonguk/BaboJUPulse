using System.IO;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.ClaudeCode;

/// <summary>
/// Claude Code adapter behind the shared quota port. Each read starts the installed
/// `claude.exe` once for the account's configuration folder and maps its usage answer.
/// The binding is the folder, not the person signed in there: Claude Code's answer does
/// not name an account.
/// </summary>
public sealed class ClaudeCodeQuotaProvider : IQuotaProvider
{
    private const string BindingDomain = "claude-code.config-directory";

    private readonly string _configDirectory;
    private readonly TimeProvider _timeProvider;
    private readonly Func<string?> _findExecutable;
    private readonly IQuotaBindingVerifier? _bindingVerifier;

    internal ClaudeCodeQuotaProvider(
        string configDirectory,
        TimeProvider timeProvider,
        Func<string?> findExecutable,
        IQuotaBindingVerifier? bindingVerifier = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(findExecutable);
        _configDirectory = configDirectory;
        _timeProvider = timeProvider;
        _findExecutable = findExecutable;
        _bindingVerifier = bindingVerifier;
    }

    public static ProviderId ClaudeCodeProviderId { get; } = new("claude-code");

    public ProviderId ProviderId => ClaudeCodeProviderId;

    public async Task<QuotaReadResult> ReadQuotaAsync(
        QuotaAccount account,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        if (CheckAccount(account) is { } mismatch)
        {
            return Failure(mismatch);
        }

        try
        {
            var windows = await ReadWindowsAsync(cancellationToken).ConfigureAwait(false);
            return QuotaReadResult.Success(QuotaObservation.WithAcquisitionFallback(
                account,
                CreateSource(),
                _timeProvider.GetUtcNow(),
                windows,
                bankedResets: null,
                planLabel: null));
        }
        catch (ClaudeCodeUsageException exception)
        {
            return Failure(exception.Kind);
        }
    }

    private QuotaFailureKind? CheckAccount(QuotaAccount account)
    {
        if (account.ProviderId != ProviderId ||
            account.AuthorizationKind != QuotaAuthorizationKind.DelegatedProviderLogin)
        {
            return QuotaFailureKind.Unsupported;
        }

        if (CreateBindingMaterial() is not { } material)
        {
            return QuotaFailureKind.ContextUnavailable;
        }

        return _bindingVerifier?.Matches(material) == true ? null : QuotaFailureKind.AccountMismatch;
    }

    /// <summary>Accepts the folder only after one read that reports at least one limit.</summary>
    internal async Task<QuotaEnrollmentResult> EnrollAsync(CancellationToken cancellationToken)
    {
        if (CreateBindingMaterial() is not { } material)
        {
            return EnrollmentFailure(QuotaFailureKind.ContextUnavailable);
        }

        try
        {
            var windows = await ReadWindowsAsync(cancellationToken).ConfigureAwait(false);
            return windows.Count == 0
                ? EnrollmentFailure(QuotaFailureKind.NoSubscriptionQuota)
                : QuotaEnrollmentResult.Success(new QuotaEnrollment(
                    ProviderId,
                    QuotaAuthorizationKind.DelegatedProviderLogin,
                    CreateSource(),
                    material,
                    planLabel: null,
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        [ClaudeCodeConfigDirectory.SettingKey] = _configDirectory,
                    }));
        }
        catch (ClaudeCodeUsageException exception)
        {
            return EnrollmentFailure(exception.Kind);
        }
    }

    private async Task<List<QuotaWindow>> ReadWindowsAsync(CancellationToken cancellationToken)
    {
        var executable = _findExecutable() ?? throw new ClaudeCodeUsageException(
            QuotaFailureKind.Unsupported,
            "Claude Code was not found.");
        try
        {
            var client = new ClaudeCodeUsageClient(executable, _configDirectory);
            return ClaudeCodeUsageMapper.Map(await client.ReadAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new ClaudeCodeUsageException(
                QuotaFailureKind.Transient,
                "The Claude Code usage request failed.",
                exception);
        }
    }

    private QuotaBindingMaterial? CreateBindingMaterial() =>
        ClaudeCodeConfigDirectory.TryGetIdentity(_configDirectory, out var identity, out _)
            ? QuotaBindingMaterial.FromStableParts(BindingDomain, identity)
            : null;

    private static QuotaSource CreateSource() =>
        new("Claude Code", interfaceVersion: null, QuotaDeliveryMode.OnDemand);

    private static QuotaReadResult Failure(QuotaFailureKind kind) =>
        QuotaReadResult.Failed(new QuotaReadFailure(kind));

    private static QuotaEnrollmentResult EnrollmentFailure(QuotaFailureKind kind) =>
        QuotaEnrollmentResult.Failed(new QuotaReadFailure(kind));
}
