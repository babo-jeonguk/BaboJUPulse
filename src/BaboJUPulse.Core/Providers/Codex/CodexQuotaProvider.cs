using System.IO;
using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Codex;

/// <summary>
/// Deep Codex adapter behind the shared quota port. It owns executable launch,
/// allowlisted JSON-RPC calls, bounded process and message lifetimes, identity
/// verification, response mapping, and child cleanup. Provider DTOs, process handles,
/// and raw identity values do not leave this module.
/// </summary>
public sealed class CodexQuotaProvider : IQuotaProvider
{
    private readonly CodexProviderOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly IQuotaBindingVerifier? _bindingVerifier;

    public CodexQuotaProvider(
        CodexProviderOptions options,
        TimeProvider timeProvider,
        IQuotaBindingVerifier? bindingVerifier = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _options = options;
        _timeProvider = timeProvider;
        _bindingVerifier = bindingVerifier;
    }

    public static ProviderId CodexProviderId { get; } = new("codex");

    public ProviderId ProviderId => CodexProviderId;

    public async Task<QuotaReadResult> ReadQuotaAsync(QuotaAccount account, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);

        if (account.ProviderId != ProviderId ||
            account.AuthorizationKind != QuotaAuthorizationKind.DelegatedProviderLogin)
        {
            return QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.Unsupported));
        }

        if (_bindingVerifier is null)
        {
            return QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.AccountMismatch));
        }

        return await RunAsync(
            excludeResetCreditDetails: true,
            raw => CreateReadResult(account, raw),
            CreateReadFailure,
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<QuotaEnrollmentResult> EnrollAsync(CancellationToken cancellationToken) =>
        await RunAsync(
            excludeResetCreditDetails: false,
            CreateEnrollmentResult,
            CreateEnrollmentFailure,
            cancellationToken).ConfigureAwait(false);

    private QuotaReadResult CreateReadResult(QuotaAccount account, CodexRawObservation raw)
    {
        var material = CreateBindingMaterial(raw);
        if (_bindingVerifier is null || !_bindingVerifier.Matches(material))
        {
            return QuotaReadResult.Failed(new QuotaReadFailure(QuotaFailureKind.AccountMismatch));
        }

        var observation = QuotaObservation.WithAcquisitionFallback(
            account,
            CreateSource(raw.Session),
            raw.AcquiredAt,
            raw.Limits.Windows,
            raw.Limits.BankedResets,
            raw.Limits.PlanLabel ?? CodexResponseMapper.FormatPlanLabel(raw.Account.PlanType));
        return QuotaReadResult.Success(observation);
    }

    private QuotaEnrollmentResult CreateEnrollmentResult(CodexRawObservation raw) =>
        QuotaEnrollmentResult.Success(new QuotaEnrollment(
            ProviderId,
            QuotaAuthorizationKind.DelegatedProviderLogin,
            CreateSource(raw.Session),
            CreateBindingMaterial(raw),
            raw.Limits.PlanLabel ?? CodexResponseMapper.FormatPlanLabel(raw.Account.PlanType)));

    private async Task<T> RunAsync<T>(
        bool excludeResetCreditDetails,
        Func<CodexRawObservation, T> project,
        Func<QuotaFailureKind, T> createFailure,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.OperationTimeout);

        try
        {
            var reader = new CodexSessionReader(_options, _timeProvider);
            var raw = await reader.ReadAsync(excludeResetCreditDetails, timeout.Token).ConfigureAwait(false);
            return project(raw);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return createFailure(QuotaFailureKind.Transient);
        }
        catch (CodexProtocolException exception)
        {
            return createFailure(exception.Kind);
        }
        catch (IOException)
        {
            return createFailure(QuotaFailureKind.Transient);
        }
        catch (InvalidOperationException)
        {
            return createFailure(QuotaFailureKind.Unsupported);
        }
    }

    private static QuotaReadResult CreateReadFailure(QuotaFailureKind kind) =>
        QuotaReadResult.Failed(new QuotaReadFailure(kind));

    private static QuotaEnrollmentResult CreateEnrollmentFailure(QuotaFailureKind kind) =>
        QuotaEnrollmentResult.Failed(new QuotaReadFailure(kind));

    private static QuotaBindingMaterial CreateBindingMaterial(CodexRawObservation raw)
    {
        var userId = raw.Account.UserId;
        var accountId = raw.Limits.AccountId;
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(accountId))
        {
            throw new CodexProtocolException(
                QuotaFailureKind.AccountMismatch,
                "The Codex subscription identity was incomplete.");
        }

        return QuotaBindingMaterial.FromStableParts("codex.chatgpt", userId, accountId);
    }

    private static QuotaSource CreateSource(CodexSessionInfo session) =>
        new("Codex app-server", FormatVersion(session.UserAgent), QuotaDeliveryMode.OnDemand);

    private static string? FormatVersion(string userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return null;
        }

        var trimmed = userAgent.Trim();
        return trimmed.Length > QuotaSource.MaximumVersionLength
            ? trimmed[..QuotaSource.MaximumVersionLength]
            : trimmed;
    }
}
