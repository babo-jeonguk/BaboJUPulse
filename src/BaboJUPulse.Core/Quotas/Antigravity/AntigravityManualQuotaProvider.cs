namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>
/// Deep Antigravity manual adapter behind the shared quota port. It rechecks the selected
/// executable without executing it, rejects an existing or indeterminate Antigravity
/// process, runs exactly one fixed-argument CLI process, and maps only the bounded
/// structured response. The result is a local acquisition of the current unverified CLI
/// sign-in, not a verified subscription identity or a provider source time.
/// </summary>
internal sealed class AntigravityManualQuotaProvider : IQuotaProvider
{
    private readonly AntigravityManualExecutableGate _gate;
    private readonly IAntigravityProcessPreflight _preflight;
    private readonly IAntigravityCliRunner _runner;
    private readonly string _executablePath;
    private readonly string _version;
    private readonly TimeProvider _timeProvider;

    internal AntigravityManualQuotaProvider(
        string executablePath,
        string version,
        AntigravityManualExecutableGate gate,
        IAntigravityProcessPreflight preflight,
        IAntigravityCliRunner runner,
        TimeProvider timeProvider)
    {
        _executablePath = executablePath;
        _version = version;
        _gate = gate;
        _preflight = preflight;
        _runner = runner;
        _timeProvider = timeProvider;
    }

    public ProviderId ProviderId => AntigravityQuotaProvider.AntigravityProviderId;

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

        if (!_gate.IsAccepted())
        {
            return Failure(QuotaFailureKind.Unsupported);
        }

        if (!IsPreflightClear())
        {
            return Failure(QuotaFailureKind.PreflightRejected);
        }

        var run = await _runner.RunAsync(_executablePath, cancellationToken).ConfigureAwait(false);
        return MapRun(account, run, cancellationToken);
    }

    private bool IsUnsupportedAccount(QuotaAccount account) =>
        account.ProviderId != ProviderId ||
        account.AuthorizationKind != QuotaAuthorizationKind.DelegatedProviderLogin;

    private bool IsPreflightClear() =>
        _preflight.Inspect(_executablePath) == AntigravityProcessPreflightOutcome.Clear;

    private QuotaReadResult MapRun(
        QuotaAccount account,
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
            // The owned tree could not be confirmed empty. Do not publish a value while
            // claiming complete containment.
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
            _version,
            _timeProvider.GetUtcNow()));
    }

    private static QuotaReadResult Failure(QuotaFailureKind kind) =>
        QuotaReadResult.Failed(new QuotaReadFailure(kind));
}
