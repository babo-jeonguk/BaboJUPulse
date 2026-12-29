namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Quotas;

public enum QuotaRefreshShutdownOutcome
{
    Completed,
    Faulted,
    TimedOut,
}

/// <summary>
/// The observed outcome of stopping one account's quota refresh. A timeout means the
/// work was still running after the grace period; it does not mean cancellation failed.
/// </summary>
public sealed record QuotaRefreshShutdownResult
{
    private QuotaRefreshShutdownResult(QuotaRefreshShutdownOutcome outcome, Exception? fault)
    {
        Outcome = outcome;
        Fault = fault;
    }

    public QuotaRefreshShutdownOutcome Outcome { get; }

    public Exception? Fault { get; }

    public static QuotaRefreshShutdownResult Completed { get; } =
        new(QuotaRefreshShutdownOutcome.Completed, null);

    public static QuotaRefreshShutdownResult TimedOut { get; } =
        new(QuotaRefreshShutdownOutcome.TimedOut, null);

    public static QuotaRefreshShutdownResult Faulted(Exception fault)
    {
        ArgumentNullException.ThrowIfNull(fault);
        return new QuotaRefreshShutdownResult(QuotaRefreshShutdownOutcome.Faulted, fault);
    }
}
