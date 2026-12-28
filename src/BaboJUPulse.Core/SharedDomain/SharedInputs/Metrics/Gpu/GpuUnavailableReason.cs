namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

/// <summary>
/// Why a GPU metric has no current value. Unsupported capability and a temporary
/// acquisition failure are distinct reasons, not zero values.
/// </summary>
public enum GpuUnavailableReason
{
    None,
    NoHardwareAdapter,
    MultipleHardwareAdapters,
    SnapshotInvalidated,
    MappingUnavailable,
    AdapterEnumerationFailed,
    QueryFailed,
    CounterUnavailable,
    NoEngineInstances,
    NoMemoryInstance,
    MalformedInstance,
    DuplicateInstance,
    UnknownAdapter,
    InvalidStatus,
    ConflictingEngineType,
    InvalidValue,
    EngineOutOfRange,
    UnsupportedEnvironment,
    UnexpectedFailure,
}
