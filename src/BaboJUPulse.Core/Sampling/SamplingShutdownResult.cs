namespace BaboJUPulse.Core.Sampling;

public enum SamplingShutdownOutcome
{
    Completed,
    Faulted,
    TimedOut,
}

/// <summary>
/// The observed outcome of stopping metric sampling. A timeout means the work was
/// still running after the grace period; it does not mean cancellation failed or that
/// the work's resources were released.
/// </summary>
public sealed record SamplingShutdownResult
{
    private SamplingShutdownResult(SamplingShutdownOutcome outcome, Exception? fault)
    {
        Outcome = outcome;
        Fault = fault;
    }

    public SamplingShutdownOutcome Outcome { get; }

    public Exception? Fault { get; }

    public static SamplingShutdownResult Completed { get; } =
        new(SamplingShutdownOutcome.Completed, null);

    public static SamplingShutdownResult TimedOut { get; } =
        new(SamplingShutdownOutcome.TimedOut, null);

    public static SamplingShutdownResult Faulted(Exception fault)
    {
        ArgumentNullException.ThrowIfNull(fault);
        return new SamplingShutdownResult(SamplingShutdownOutcome.Faulted, fault);
    }
}
