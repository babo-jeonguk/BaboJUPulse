namespace BaboJUPulse.Core.SharedDomain.SharedInputs.Metrics.Gpu;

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
