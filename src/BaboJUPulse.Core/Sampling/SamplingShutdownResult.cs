namespace BaboJUPulse.Core.Sampling;

public enum SamplingShutdownOutcome
{
    Completed,
    Faulted,
    TimedOut,
}

/// <summary>
/// A timeout means that work still ran after the grace period, not that cancellation failed or that
/// resources were released.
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
