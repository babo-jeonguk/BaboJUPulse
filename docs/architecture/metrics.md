# System metrics

## Features

- Reads CPU utilization, physical RAM, GPU utilization, and dedicated and shared GPU memory.
- Samples each source on its own, so a slow GPU read does not delay CPU or RAM.
- Reports an unsupported counter, a missing capacity or a failed read as unavailable, never as zero.
- Reports shared GPU memory without a percentage, because no total is verified.

Decisions: [CPU and RAM sources](../adr/0004-system-metric-sources.md), [GPU sources](../adr/0005-gpu-and-vram-metric-sources.md).

## Relationships

- **Tray**: each sample or failure, with the time of its observation.
