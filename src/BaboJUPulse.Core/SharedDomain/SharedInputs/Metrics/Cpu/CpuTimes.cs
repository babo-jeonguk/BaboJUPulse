namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Cpu;

/// <summary>
/// One cumulative <c>GetSystemTimes</c> observation. Kernel time includes idle time.
/// </summary>
public sealed record CpuTimes(ulong Idle, ulong Kernel, ulong User, DateTimeOffset ObservedAt);
