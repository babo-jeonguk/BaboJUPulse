using BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

namespace BaboJUPulse.Core.Providers.Antigravity;

internal sealed class AntigravityManualQuotaProvider : IQuotaProvider
{
    private readonly AntigravityManualExecutableGate _gate;
    private readonly IAntigravityCliRunner _runner;
    private readonly string _executablePath;
    private readonly TimeProvider _timeProvider;

    internal AntigravityManualQuotaProvider(
        string executablePath,
        AntigravityManualExecutableGate gate,
        IAntigravityCliRunner runner,
        TimeProvider timeProvider)
    {
        _executablePath = executablePath;
        _gate = gate;
        _runner = runner;
        _timeProvider = timeProvider;
    }

    public ProviderId ProviderId => AntigravityProviderComposition.AntigravityProviderId;

    public async Task<QuotaReadResult> ReadQuotaAsync(
        QuotaAccount account,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        cancellationToken.ThrowIfCancellationRequested();

        if (IsUnsupportedAccount(account))
        {
            return Failure(QuotaFailureKind.Unsupported);
        }

        var approved = _gate.InspectApproved();
        if (approved is null)
        {
            return Failure(QuotaFailureKind.ExecutableRejected);
        }

        var run = await _runner.RunAsync(_executablePath, cancellationToken).ConfigureAwait(false);
        return MapRun(account, approved.ObservedVersion, run, cancellationToken);
    }

    private bool IsUnsupportedAccount(QuotaAccount account) =>
        account.ProviderId != ProviderId ||
        account.AuthorizationKind != QuotaAuthorizationKind.DelegatedProviderLogin;

    private QuotaReadResult MapRun(
        QuotaAccount account,
        string? observedVersion,
        AntigravityCliRunResult run,
        CancellationToken cancellationToken)
    {
        if (run.Outcome == AntigravityCliRunOutcome.Cancelled)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Failure(QuotaFailureKind.ProviderError);
        }

        if (run.Outcome != AntigravityCliRunOutcome.Success)
        {
            return Failure(QuotaFailureKind.ProviderError);
        }

        if (run.ContainmentUnverified)
        {
            return Failure(QuotaFailureKind.ProviderError);
        }

        var parsed = AntigravityManualUsageParser.Parse(run.StandardOutput.Span);
        if (parsed.Failure is { } failure)
        {
            return Failure(failure);
        }

        return QuotaReadResult.Success(AntigravityManualObservationFactory.Create(
            account,
            parsed.Windows,
            observedVersion,
            _timeProvider.GetUtcNow()));
    }

    private static QuotaReadResult Failure(QuotaFailureKind kind) =>
        QuotaReadResult.Failed(new QuotaReadFailure(kind));
}
