namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// Valid for one session. The native high part is signed; here it stands for its exact 32 bits.
/// </summary>
public readonly record struct GpuLuid(uint LowPart, int HighPart);
