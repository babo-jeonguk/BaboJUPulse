namespace BaboJUPulse.Core.Quotas.Antigravity;

/// <summary>
/// Deep Antigravity manual adapter behind the shared quota port. It rechecks the approved
/// executable path and per-selection digest without executing it, rejects an existing or
/// indeterminate Antigravity process, runs exactly one fixed-argument CLI process, and
/// maps only the bounded structured response. The result is a local acquisition of the
/// current unverified CLI sign-in, not a verified subscription identity or a provider
/// source time.
/// </summary>
internal sealed class AntigravityManualQuotaProvider : IQuotaProvider
{
    private readonly AntigravityManualExecutableGate _gate;
    private readonly IAntigravityProcessPreflight _preflight;
    private readonly IAntigravityCliRunner _runner;
    private readonly string _executablePath;
    private readonly TimeProvider _timeProvider;

    internal AntigravityManualQuotaProvider(
        string executablePath,
        AntigravityManualExecutableGate gate,
        IAntigravityProcessPreflight preflight,
        IAntigravityCliRunner runner,
        TimeProvider timeProvider)
    {
        _executablePath = executablePath;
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

        var approved = _gate.InspectApproved();
        if (approved is null)
        {
            return Failure(QuotaFailureKind.ExecutableRejected);
        }

        if (!IsPreflightClear())
        {
            return Failure(QuotaFailureKind.PreflightRejected);
        }

        var run = await _runner.RunAsync(_executablePath, cancellationToken).ConfigureAwait(false);
        return MapRun(account, approved.ObservedVersion, run, cancellationToken);
    }

    private bool IsUnsupportedAccount(QuotaAccount account) =>
        account.ProviderId != ProviderId ||
        account.AuthorizationKind != QuotaAuthorizationKind.DelegatedProviderLogin;

    private bool IsPreflightClear() =>
        _preflight.Inspect(_executablePath) == AntigravityProcessPreflightOutcome.Clear;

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
            observedVersion,
            _timeProvider.GetUtcNow()));
    }

    private static QuotaReadResult Failure(QuotaFailureKind kind) =>
        QuotaReadResult.Failed(new QuotaReadFailure(kind));
}
