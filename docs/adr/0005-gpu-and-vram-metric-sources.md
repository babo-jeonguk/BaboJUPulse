# ADR-0005: GPU and VRAM metric sources

- **Status:** Accepted
- **Date:** 2026-11-30
- **Deciders:** Maintainer

## Context

[ADR-0004](0004-system-metric-sources.md) implemented CPU utilization and physical RAM usage and deferred GPU utilization, VRAM usage, and temperatures until normal-user access, source semantics, and coverage were established. [Issue #27](https://github.com/babo-jeonguk/BaboJUPulse/issues/27) researched Windows PDH GPU counters and DXGI adapter metadata on a normal-user Windows 11 Intel UHD system. The research is conditional evidence, not a universal compatibility proof. [Issue #28](https://github.com/babo-jeonguk/BaboJUPulse/issues/28) accepts a narrow continuation and implements it in the same issue and pull request.

The product language is defined in [GLOSSARY.md](../../GLOSSARY.md). A **Metric** is a system resource BaboJUPulse can report. A **Metric Sample** carries a value or an explicit unavailable outcome, an original observation time, and separate **Availability** and **Freshness**. A **GPU Adapter** is a session-local graphics adapter identity, not a persistent hardware identity. GPU utilization is an estimate derived from the busiest physical engine. Dedicated and shared GPU memory are distinct quantities and are not physical RAM.

The observed PDH instance schema is an assumption, not a guaranteed API contract. The tested system exposed English counter names; a localized-only counter name was not available.

## Decision

### Scope and identity

- The initial implementation supports exactly one non-software DXGI adapter with one consistently mapped physical node.
- Adapter identity is the full session-local DXGI LUID joined to the PDH instance LUID, plus the physical node. The DXGI description is a display label only. Enumeration order, description, process ID, and engine type are not identity.
- Software adapters are excluded. Rows for a recognized software adapter are ignored. Rows with an unknown LUID, malformed instance names, duplicate semantic keys, or inconsistent nodes fail closed instead of being guessed, merged, or defaulted.
- Zero hardware adapters, multiple hardware adapters, ambiguous or multi-node mappings, and an adapter snapshot that changes after selection produce explicit unsupported or unavailable outcomes. Automatic hot-plug or driver recovery is not included in this decision, and no LUID or PID is persisted.

### GPU utilization

- Use the English PDH counter `\GPU Engine(*)\Utilization Percentage`.
- Parse instances of the observed shape `pid_<n>_luid_<hi>_<lo>_phys_<n>_eng_<n>_engtype_<type>`. The high and low LUID parts must both be validated, including a nonzero high part. The engine type is metadata, not the unique engine key.
- Group valid process contributions by `(LUID, physical node, engine index)`, sum the process values within each physical engine, and use the maximum engine sum as the adapter utilization. Never add different engines, average engines, merge adapters, or use the maximum process contribution as adapter utilization.
- Accept only per-item PDH statuses that represent valid or new data. A malformed, duplicate, ambiguous, invalid, missing, negative, nonfinite, or implausible item makes the current utilization unavailable. A valid zero is zero; no instances is unavailable.
- The first successful rate collection establishes the baseline and does not publish zero. New instances may be invalid for one collection and recover on the next.
- Retain raw summed values above 100 through 102 percent with an explicit saturation flag. Values above 102 percent are unavailable. Do not silently clamp; presentation may cap at 100 only with a visible saturation indicator. The two-percentage-point tolerance is provisional evidence from an observed 101.83 percent, not a universal precision guarantee.

### GPU memory

- Use the English PDH counters `\GPU Adapter Memory(*)\Dedicated Usage` and `\GPU Adapter Memory(*)\Shared Usage`, joined to the same LUID and physical node. Report exact bytes for each separately.
- Use DXGI `DedicatedVideoMemory` as dedicated capacity. A dedicated percentage is available only when capacity is positive and usage is at most capacity. If capacity is zero or unknown, or usage exceeds capacity, retain the valid bytes and withhold the percentage. Do not clamp.
- Shared usage is bytes only. There is no shared percentage and no dedicated-plus-shared total percentage. Do not substitute `QueryVideoMemoryInfo` process usage, `Total Committed`, or summed GPU process memory for adapter-wide usage.
- On a UMA adapter, the dedicated reservation is not overall GPU memory utilization. Display dedicated and shared separately with clear labels, including a valid zero dedicated value. Do not infer UMA from a vendor name or a small capacity, and do not show a generic 0 percent VRAM headline.

### Acquisition, sampling, and presentation

- One Windows acquisition boundary owns the PDH query, the three wildcard counters, safe query and buffer ownership, per-counter and per-item status, and pure DXGI adapter metadata. Use English counter paths, dynamic instances, two-call sizing with bounded retries and allocation bounds, and per-metric partial failure isolation.
- Scope native support to the verified 64-bit process architecture. Validate marshalling and structure sizes instead of assuming probe offsets are portable. Create, use, and release DXGI COM objects in an owned MTA scope; do not carry thread-affine COM resources across arbitrary continuations.
- Add one GPU acquisition loop at approximately two seconds to the existing independent CPU and RAM loops. Use a six-second freshness window per GPU metric; CPU and RAM remain approximately one second with a three-second window. One acquisition may publish a coherent batch, but utilization, dedicated memory, and shared memory keep independent availability, freshness, and original observation times. Preserve bounded latest-value delivery and the existing shutdown ownership.
- Add a compact accessible GPU section to the **Tray Popup** with the adapter label, utilization including saturation, dedicated used/capacity and any eligible percentage, shared bytes, and explicit status or freshness. Show an explicit multiple-GPU or unsupported state when the narrow contract is not satisfied. Do not add settings, adapter selection, a dashboard, a **Taskbar Readout**, or a new scheduler framework.

### Deferred

GPU temperature sources remain deferred. Multi-GPU selection and aggregation, multi-node support, persistent identity, guaranteed hot-plug or driver recovery, exact Task Manager parity, Windows 10 coverage, discrete-GPU coverage, localized-only counter names, and device-change behavior are not established by this decision.

## Alternatives considered

### `System.Diagnostics.PerformanceCounter`

Rejected for this slice. It wraps PDH but conflates the first rate reading with a valid zero, hides per-item `CStatus`, requires re-enumeration for dynamic instances, and adds a runtime package without improving the required semantics.

### Vendor APIs

NVML, ADLX, and Intel Level Zero remain candidates for temperature or vendor-specific coverage. They were not selected as the initial cross-vendor source because coverage, licensing, and normal-user semantics differ by vendor and driver.

### DXGI process memory budget

Rejected as adapter-wide usage. `QueryVideoMemoryInfo` reports the calling process's budget and usage, not system-wide GPU memory.

### WMI or external command-line polling

Rejected as a default high-frequency path. They add process, parsing, and latency cost, and WMI exposes the same underlying performance provider rather than an independent source.

### Per-process GPU memory sums or `Total Committed`

Rejected. Cross-process shared memory can be counted more than once, and `Total Committed` is not dedicated plus shared usage.

### Multi-adapter aggregation or a guessed default adapter

Rejected for the initial slice. The reviewed sources do not establish a safe selection policy, and merging adapters would mislabel the metric.

## Consequences

### Positive

- GPU utilization, dedicated GPU memory, and shared GPU memory can be added to the existing tray-first product without a new runtime package, driver, elevation, or scheduler.
- The busiest-engine, exact-byte, and independent-failure rules prevent several plausible but wrong headline values.
- Unsupported hardware and mapping states stay explicit instead of becoming zero or a merged reading.
- CPU and RAM behavior remain independent and unchanged.

### Negative

- Only one non-software adapter with one physical node is supported initially.
- The implementation depends on observed PDH instance naming and wildcard behavior that is not a stable public contract.
- Dedicated memory on UMA is not an overall GPU memory utilization value, so the popup must show dedicated and shared separately.
- Exact Task Manager parity, discrete-GPU coverage, Windows 10 coverage, and localized-only counter names remain unverified.

### Risks and limits

- Instance names, engine groups, and per-item status behavior can change across Windows builds and drivers.
- Summed process utilization can slightly exceed 100 percent; the accepted tolerance is provisional.
- Device changes can invalidate the adapter snapshot. The initial implementation withholds affected values rather than recovering automatically.
- Synchronous PDH calls cannot be interrupted by cancellation. Shutdown retains the existing bounded grace and deferred resource ownership.

### Follow-up

- Verify the implementation on actual interactive Windows hardware and record only observed coverage.
- Record any later multi-GPU, multi-node, hot-plug, discrete-GPU, Windows 10, or localization work in a continuation or superseding decision.
- Keep temperature sources deferred until their licensing, normal-user access, and semantics are established.
- Do not rewrite ADR-0004; this document is its GPU and VRAM continuation.

## Evidence and verification status

The research handoff in Issue #27 reported normal-user Windows 11 24H2 x64 coverage on one Intel UHD UMA adapter plus one software adapter, WDDM 3.0, successful workload response, 24 controlled self-tests, and a bounded diagnostic record. Typical PDH latency was a few milliseconds with an observed maximum of 53.19 milliseconds. The WMI cross-check used the same underlying provider and is not independent proof.

The research verified the single-adapter, single-node, software-exclusion, LUID-join, baseline, per-item status, buffer sizing, busiest-engine response, and dedicated/shared separation paths. Multi-GPU, discrete GPU, Windows 10, localized-only counter names, device changes, persistent identity, and direct Task Manager parity were not verified. This ADR records a conditional decision and does not claim universal compatibility.

The implementation in Issue #28 uses the pure Core contract, the Windows PDH/DXGI source, an independent two-second GPU loop, bounded latest-value publication, per-metric GPU freshness, and the compact **Tray Popup** presentation. An actual normal-user Windows 11 24H2 x64 check on the available Intel UHD system observed the adapter label, utilization, dedicated bytes/capacity with a valid zero dedicated value, shared bytes, workload response, recovery after the workload, popup close/reopen, and a clean Exit. That check does not establish discrete-GPU, multi-GPU, multi-node, Windows 10, localized-only counter, device-change, or Task Manager parity coverage. Detailed runtime evidence belongs in the issue and pull request, not in this decision record.

## References

- [Issue #27 research handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/27#issuecomment-7268548351) and the immutable diagnostic record at commit `b7c87caa9c44ca7b6012f33e2471b604d2ffb53e` under `experiments/gpu-metrics/`.
- Microsoft: [`PdhAddEnglishCounterW`](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhaddenglishcounterw).
- Microsoft: [`PdhGetFormattedCounterArrayW`](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhgetformattedcounterarrayw).
- Microsoft: [`PdhCollectQueryData`](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhcollectquerydata).
- Microsoft: [`DXGI_ADAPTER_DESC1`](https://learn.microsoft.com/en-us/windows/win32/api/dxgi/ns-dxgi-dxgi_adapter_desc1).
- Microsoft: [`DXGI_QUERY_VIDEO_MEMORY_INFO`](https://learn.microsoft.com/en-us/windows/win32/api/dxgi1_4/ns-dxgi1_4-dxgi_query_video_memory_info).
- Microsoft: [GPUs in the Task Manager](https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/).
- [ADR-0004](0004-system-metric-sources.md) for the CPU/RAM decision, the **Metric Sample** contract, and the deferred GPU/temperature candidates.
- [GLOSSARY](../../GLOSSARY.md), [Architecture](../architecture/architecture.md), and [Product scope](../product-scope.md) for current product language and boundaries.
