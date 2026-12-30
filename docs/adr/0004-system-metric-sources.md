# ADR-0004: System metric sources

- **Status:** Accepted
- **Date:** 2026-11-29
- **Deciders:** Maintainer

## Context

The Application Walking Skeleton needs at least one real system **Metric** before GPU and temperature integrations are settled. CPU utilization and RAM usage are available through documented Windows APIs that run as a normal user. GPU utilization, VRAM usage, and temperatures have multiple vendor-specific paths, different coverage, licensing constraints, and unresolved semantics. Waiting for all of them would delay the first collector and the tray-first surface.

The product language is defined in [GLOSSARY.md](../../GLOSSARY.md). A **Metric** is a system resource BaboJUPulse can report. A **Metric Sample** is a reading of one **Metric** at a point in time, including whether the reading was available and when it was observed. **Availability** describes whether a **Metric** can be read in the current environment, and **Freshness** describes how current a **Metric Sample** is. This ADR fixes the meaning and initial sources for CPU and RAM, records GPU and temperature work as deferred candidates, and defines the sampling contract that later collectors must follow.

The decisions below are based on Microsoft API documentation and the vendor documentation cited at the end. API documentation describes an interface; it is not runtime proof. No collector exists yet, and this ADR does not claim Windows runtime coverage, exact Task Manager parity, or measured interval cost.

## Decision

### Metric Sample contract

A **Metric Sample** represents one observation of one **Metric**. It carries:

- The **Metric** identity and the unit of its value.
- Either an available value or an explicit unavailable outcome; never a fabricated zero or sentinel value.
- The observation time at which the value was obtained.
- **Availability** and **Freshness** as separate properties.
- When retained, the original observation time of the retained value rather than the time of a later refresh attempt.

The current read outcome must remain visible. A failed current read must not be hidden by a cached successful sample. If a last successful sample is retained for display, it must be marked stale and keep its original observation time; a refresh attempt does not make it fresh. A genuine zero reading is available and is not the same as unavailable. Unsupported hardware or capability and a temporary read failure are both unavailable outcomes but remain distinguishable, because one is expected to persist and the other may recover. The concrete value, availability, and freshness types are left to implementation.

### CPU utilization

**Metric:** CPU utilization as a percentage of busy time over an interval, for the whole system.

**Source:** [`GetSystemTimes`](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getsystemtimes), which returns cumulative idle, kernel, and user times in 100-nanosecond ticks. Kernel time includes idle time. For two valid readings separated by an interval:

```text
deltaIdle   = idle2 - idle1
deltaKernel = kernel2 - kernel1
deltaUser   = user2 - user1
total       = deltaKernel + deltaUser
utilization = 100 * (1 - deltaIdle / total)
```

The first reading establishes a baseline and produces no utilization sample; it must not be reported as zero. A subsequent reading computes a sample from the delta since the previous successful baseline. An idle delta of zero is valid and represents a fully busy interval. A nonpositive total delta, any negative component delta, a negative idle delta, an idle delta greater than the total delta, an arithmetic result outside the valid range caused by counter skew, or a failed API call makes that sample unavailable. This list is not exhaustive: any other invalid delta is also unavailable. Do not clamp or substitute a value to hide invalid input.

`GetSystemTimes` sums all processors when the system has 64 or fewer processors. On systems with more than 64 processors, Microsoft documents that it returns only the primary processor group that the calling thread belongs to. Processor-group-only data must not be presented as system-wide CPU utilization. Detect that the API does not provide supported aggregate coverage, for example by checking the active processor-group count and total active processor count, and report the **Metric** as unavailable until a verified aggregate path exists. Do not silently relabel a group reading as system-wide.

The CPU percentage is not promised to match Task Manager exactly. Task Manager uses its own sampling and presentation rules.

### RAM usage

**Metric:** Used physical memory in bytes and as a percentage of total physical memory.

**Source:** [`GlobalMemoryStatusEx`](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-globalmemorystatusex) with a [`MEMORYSTATUSEX`](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/ns-sysinfoapi-memorystatusex) structure.

```text
usedBytes   = ullTotalPhys - ullAvailPhys
usedPercent = 100 * usedBytes / ullTotalPhys
```

`ullAvailPhys` is the physical memory that can be immediately reused without writing its contents to disk; Microsoft describes it as the sum of the standby, free, and zero lists. The **Metric Sample** keeps the exact used-byte value. GiB and percentage formatting belong at the presentation boundary, not in the stored sample. A zero total, an available value greater than the total, or a failed API call makes the sample unavailable. Do not use commit, page-file, or virtual-address-space values as RAM usage. The `dwMemoryLoad` field is an approximate percentage and is not the source of the byte value. RAM usage is not promised to match Task Manager exactly.

### Deferred GPU and temperature candidates

The following are candidates for follow-up work, not adopted dependencies or validated coverage. They must not be implemented until licensing, normal-user access, runtime support, and precise **Metric** semantics are established.

**GPU utilization.** The candidate source is the Windows PDH [`GPU Engine` counters](https://learn.microsoft.com/en-us/windows/win32/perfctrs/using-the-pdh-functions-to-consume-counter-data), aggregated per adapter and engine. Do not sum engine percentages indiscriminately: GPU engines can run in parallel and can share underlying cores, and multiple process instances can overlap. The Microsoft explanation of Task Manager's GPU view says that its headline percentage uses the busiest engine as a representative value rather than an average or a sum ([GPUs in the task manager](https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/)). That is a description of one product's presentation choice, not a general counter contract. A future decision must verify the counter instance naming, per-adapter identity, process contribution, engine set, and whether the product should show one adapter or a documented multi-adapter aggregation. The reviewed primary references do not define a stable public instance-naming or aggregation contract for these counters.

**VRAM usage.** The candidate sources are the PDH `GPU Adapter Memory` counters, including dedicated and shared usage, together with DXGI adapter identification and capacity. [`DXGI_ADAPTER_DESC1`](https://learn.microsoft.com/en-us/windows/win32/api/dxgi/ns-dxgi-dxgi_adapter_desc1) exposes `DedicatedVideoMemory`, `DedicatedSystemMemory`, `SharedSystemMemory`, and `AdapterLuid`; [`IDXGIFactory6::EnumAdapterByGpuPreference`](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_6/nf-dxgi1_6-idxgifactory6-enumadapterbygpupreference) orders adapters by preference. Dedicated and shared memory are different quantities and must not be conflated. Integrated GPUs, multi-GPU systems, and adapter identity between PDH and DXGI require verification. [`QueryVideoMemoryInfo`](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_4/nf-dxgi1_4-idxgiadapter3-queryvideomemoryinfo) reports the calling process's budget and usage, and [`DXGI_QUERY_VIDEO_MEMORY_INFO`](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_4/ns-dxgi1_4-dxgi_query_video_memory_info) documents `CurrentUsage` as the application's current video memory usage. It is not system-wide VRAM usage and must not be presented as such.

**GPU temperatures.** Candidates are NVIDIA NVML, AMD ADLX, and an Intel/vendor-specific investigation. [NVML](https://docs.nvidia.com/deploy/nvml-api/index.html) is NVIDIA's monitoring and management library for NVIDIA GPUs, with limited support identified for some non-data-center GPUs; its current documentation and distribution terms must be reviewed before adoption. [ADLX](https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/performance-monitoring/) exposes performance-monitoring interfaces including GPU temperature, usage, and VRAM, with [support-discovery methods](https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/performance-monitoring/iadlxgpumetricssupport/) that must be honored. Intel [Level Zero Sysman](https://oneapi-src.github.io/level-zero-spec/level-zero/latest/sysman/api.html) exposes temperature APIs, but coverage on the supported consumer GPUs and drivers is unverified. A vendor path is justified only where a common native path cannot provide the **Metric** with acceptable coverage and semantics.

**CPU temperatures.** [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/README.md) is a candidate library. It is licensed under [MPL 2.0](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/LICENSE), and its own documentation states that some sensors require administrator privileges. Because the product must run without elevation, only normal-user-readable sensors could be considered; otherwise the **Metric** stays unavailable. No kernel driver of our own is introduced.

For every deferred collector:

- Prefer documented native Windows APIs. Use a vendor-specific path only where it provides necessary coverage or semantics that the native path cannot.
- Do not require elevation and do not ship or install an own kernel driver for temperature.
- Do not use WMI or external CLI polling as a default high-frequency path. If either is investigated, it needs a separate decision with cost, latency, and security evidence.
- Establish licensing, normal-user access, runtime support, and precise **Metric** semantics before implementation.
- Record the remaining decisions in a follow-up ADR or an explicit continuation or superseding decision. Do not rewrite this ADR to make a later choice appear original.

### Scheduling, failure isolation, and test seams

The application owns sampling. Each collector is scheduled independently, and the same collector must not have overlapping refreshes. A failed or slow collector must not stop the other collectors or the UI. Cancellation and cleanup must release timers, native handles, and event subscriptions. Sampling is independent of host visibility: closing the **Tray Popup** does not stop sampling. Collection must not block the UI thread.

Suggested initial defaults are CPU and RAM every 1 second, GPU and VRAM every 2 seconds, and temperatures every 3 seconds. These are starting values for measurement and tuning, not permanent architecture invariants. A later measured decision may change them.

Keep native acquisition separate from pure computation. The formula, aggregation, availability, and freshness rules belong in a pure component that can be tested without Windows. The native boundary is a real seam that can supply controlled readings or failures. Do not add a speculative scheduler framework, generic pipeline, or collector hierarchy before a concrete requirement needs it.

### Verification expectations

This ADR does not implement tests. Future work is expected to verify:

- **Calculation:** first-reading baseline, idle zero, a fully busy interval, normal delta arithmetic, invalid or nonpositive deltas, counter skew, and the exact CPU formula.
- **RAM:** exact byte subtraction, percentage calculation, zero total, available greater than total, and API failure.
- **Failure and freshness:** unavailable versus zero, unsupported capability versus temporary failure, retained last-successful data marked stale with its original observation time, and a failed current read not hidden by cached success.
- **Scheduling:** independent collectors, no overlapping refresh of the same collector, failure isolation, cancellation, cleanup, and sampling while the popup is closed or the host is not visible.
- **Integration and manual verification:** compare CPU and RAM readings with Windows performance tools on the target OS without asserting exact parity; verify multi-processor-group behavior where such hardware is available; verify normal-user operation and absence of UI-thread blocking. Windows runtime verification must be recorded separately from build or test success.

## Alternatives considered

### CPU through PDH `Processor Information` counters

A viable alternative for Task Manager-like sampling, but it adds PDH query management and formatted-counter semantics before the product needs them. `GetSystemTimes` is documented, inexpensive, and sufficient for an initial busy-time percentage. PDH remains available for a later measured revision.

### CPU through undocumented or kernel interfaces

Rejected. They add compatibility and support risk without a demonstrated need.

### RAM from `MEMORYSTATUSEX.dwMemoryLoad`

Rejected as the primary value. Microsoft describes it as an approximate percentage, while the product needs exact bytes and a percentage derived from them.

### RAM from commit, page-file, or virtual-memory fields

Rejected. Those describe different resources and would mislabel the **Metric**. They are not physical RAM usage.

### GPU and temperatures through WMI or external command-line tools

Rejected as default high-frequency paths. They add latency, process, parsing, and support costs. A separate decision would be needed to use either.

### Adopt a vendor SDK or hardware-monitoring library now

Rejected for this decision. Licensing, normal-user access, hardware coverage, and sensor semantics are not established. Naming a candidate is not adoption.

### Add a generic collector or scheduler framework

Rejected. The immediate need is two concrete collectors with a small, testable seam. A framework would be speculative architecture.

## Consequences

### Positive

- CPU and RAM can be implemented now with documented, normal-user APIs and explicit formulas.
- The **Metric Sample** contract distinguishes available zero, unavailable capability, temporary failure, and stale retained data before code exists.
- GPU, VRAM, and temperature work can proceed later without blocking the walking skeleton or pretending unsupported coverage exists.
- Pure calculation and native acquisition have a clear test seam without a speculative framework.
- The first collector behavior is independent of the tray or taskbar host.

### Negative

- GPU utilization, VRAM, and temperatures are initially unavailable rather than implemented.
- CPU utilization is unavailable on systems where the API does not provide verified system-wide aggregate coverage.
- RAM usage is physical-memory usage, not commit or page-file usage, and may not match users' expectations from other tools.
- No exact Task Manager parity is promised, so users may see small differences.
- Temperature support may remain unavailable on hardware that exposes sensors only to elevated or driver-backed tools.

### Risks and limits

- Counter deltas can be affected by suspend/resume, virtualization, and interval scheduling. The implementation must treat invalid deltas as unavailable rather than inventing a value.
- The suggested sampling intervals are untested starting points.
- The deferred sources may not provide acceptable coverage or licensing terms.
- This ADR records a design decision, not runtime behavior.

### Follow-up

- Implement the CPU and RAM collectors and the tray-first walking skeleton in separate implementation work.
- Verify the processor-group coverage rule on multi-group hardware before claiming system-wide CPU utilization there.
- Record a follow-up ADR or explicit continuation for GPU utilization, VRAM, GPU temperatures, and CPU temperatures after licensing, normal-user access, runtime support, and **Metric** semantics are established.
- Measure collector cost and adjust the initial intervals only with evidence.
- Record Windows runtime verification separately; do not infer it from this document.

## References

- Microsoft: [`GetSystemTimes`](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getsystemtimes) — cumulative idle, kernel, and user times; processor-group behavior above 64 processors.
- Microsoft: [`GlobalMemoryStatusEx`](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-globalmemorystatusex) and [`MEMORYSTATUSEX`](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/ns-sysinfoapi-memorystatusex) — physical memory totals and availability.
- Microsoft: [`GetActiveProcessorGroupCount`](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getactiveprocessorgroupcount) and [`GetActiveProcessorCount`](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getactiveprocessorcount) — processor-group coverage detection.
- Microsoft: [Using the PDH functions to consume counter data](https://learn.microsoft.com/en-us/windows/win32/perfctrs/using-the-pdh-functions-to-consume-counter-data) — performance-data collection.
- Microsoft: [`DXGI_ADAPTER_DESC1`](https://learn.microsoft.com/en-us/windows/win32/api/dxgi/ns-dxgi-dxgi_adapter_desc1), [`IDXGIFactory6::EnumAdapterByGpuPreference`](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_6/nf-dxgi1_6-idxgifactory6-enumadapterbygpupreference), [`IDXGIAdapter3::QueryVideoMemoryInfo`](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_4/nf-dxgi1_4-idxgiadapter3-queryvideomemoryinfo), and [`DXGI_QUERY_VIDEO_MEMORY_INFO`](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_4/ns-dxgi1_4-dxgi_query_video_memory_info) — adapter identity, capacity, budget, and process usage.
- Microsoft: [GPUs in the task manager](https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/) — engine and memory concepts and the busiest-engine presentation choice.
- NVIDIA: [NVML API Reference Guide](https://docs.nvidia.com/deploy/nvml-api/index.html).
- AMD: [ADLX performance monitoring](https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/performance-monitoring/) and [metrics support discovery](https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/performance-monitoring/iadlxgpumetricssupport/).
- Intel: [oneAPI Level Zero Sysman](https://oneapi-src.github.io/level-zero-spec/level-zero/latest/sysman/api.html).
- LibreHardwareMonitor: [README](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/README.md) and [MPL 2.0 license](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/LICENSE).
- [GLOSSARY](../../GLOSSARY.md), [Architecture](../architecture/architecture.md), and [Product scope](../product-scope.md) for the current product language and boundaries.
- [ADR-0001](0001-windows-desktop-stack.md) for the stack, OS target, and non-elevated process constraint.
