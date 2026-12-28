namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// A session-local graphics adapter LUID. The high part is signed in the native
/// structure but is treated as its exact 32-bit value here.
/// </summary>
public readonly record struct GpuLuid(uint LowPart, int HighPart);
