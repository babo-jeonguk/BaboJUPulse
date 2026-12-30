# System metrics

## Features

[Windows collectors](../../src/BaboJUPulse/SystemMetrics/) isolate native calls. [Core sampling](../../src/BaboJUPulse.Core/Sampling/) runs one loop per collector with at most one read in flight. A synchronous GPU read cannot block CPU or RAM. Expected failures become unavailable readings. An unexpected exception publishes a failure before the loop faults.

CPU utilization uses the difference between two system time samples. RAM uses physical memory totals. The GPU collector relates engine and memory readings to the selected adapter. Preserve unsupported counters and missing capacity explicitly. Shared usage has no verified percentage denominator.

The collector owns native GPU resources until any outstanding read finishes. Cancellation alone cannot interrupt synchronous Windows calls.

See [CPU and RAM sources](../adr/0004-system-metric-sources.md) and [GPU selection and memory](../adr/0005-gpu-and-vram-metric-sources.md).

## Relationships

- **[Tray](tray.md)** — Publishes typed samples or failures with their observation times through the callback supplied at startup.
