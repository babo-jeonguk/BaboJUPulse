# Product scope

> **Status:** product intent. This document describes what BaboJUPulse is meant to become. It is not a statement that any capability is implemented. Canonical terminology is in [GLOSSARY.md](../GLOSSARY.md).

## Problem

A developer running local AI coding agents repeatedly checks two unrelated places: Windows resource monitors for CPU, memory, GPU, and temperatures, and several provider dashboards for subscription quota and reset times. The checks are small but frequent, and each one interrupts the work it is meant to support.

BaboJUPulse should make those checks ambient. The information lives in the Windows taskbar and system tray; there is no dashboard to open and no main window to manage.

## Product shape

The final product has:

- A persistent taskbar readout for the metrics the user chooses.
- A system tray icon that opens a compact detail popup.
- Notifications for resource thresholds and quota events.
- Configuration for metric visibility, ordering, accounts, and startup behavior.

The taskbar and tray are the primary interface. A settings surface may exist, but it is secondary and should not become a general dashboard.

### Initial Alpha and final goal

The initial Application Walking Skeleton and Alpha are tray-first. They use a **Tray Icon** and a compact **Tray Popup**, and they do not include a **Taskbar Readout** or an experimental taskbar readout. CPU utilization and RAM usage are the initial system metrics. GPU utilization, dedicated GPU memory, and shared GPU memory have a conditional source decision in [ADR-0005](adr/0005-gpu-and-vram-metric-sources.md); implementation is tracked by [Issue #28](https://github.com/babo-jeonguk/BaboJUPulse/issues/28). CPU and GPU temperatures remain unavailable until their sources are decided.

The final product keeps the persistent taskbar readout as a goal. No supported taskbar technique has been selected; [ADR-0003](adr/0003-taskbar-integration-strategy.md) records the deferral and the conditions for reopening technical selection. The tray-first Alpha is a staged delivery decision, not a reduction of the final product scope.

## Intended capabilities

### System monitoring

- CPU utilization.
- RAM usage.
- GPU utilization.
- GPU VRAM usage.
- CPU and GPU temperatures where the hardware, driver, and vendor interfaces expose them.

Readings must carry their own freshness and availability. A metric that cannot be read is shown as unavailable, not as zero. CPU utilization and RAM usage have decided initial sources in [ADR-0004](adr/0004-system-metric-sources.md). GPU utilization and dedicated/shared GPU memory have a conditional source decision in [ADR-0005](adr/0005-gpu-and-vram-metric-sources.md) for one hardware adapter and one physical node; unsupported adapters and mappings stay explicit. CPU and GPU temperatures remain deferred candidates; their availability depends on the eventual source decision and on the hardware, drivers, and vendor interfaces.

### AI subscription monitoring

- Claude Code, Codex, Antigravity, and OpenCode Go.
- Multiple accounts per provider.
- Remaining quota.
- Quota reset time.
- Provider-specific quota windows.
- Banked or manually available quota resets where the provider supports them.
- Custom account aliases.
- Last successful synchronization time.

Provider support is not uniform. Each adapter must document which fields it can supply and how it handles a provider that does not expose a field.

### Windows integration

- Persistent taskbar metrics (final goal; not part of the initial tray-first Alpha).
- System tray icon.
- Compact tray popup.
- Configurable metric visibility and ordering.
- Automatic startup with Windows.
- Resource and quota notifications.

## Non-goals

- A general-purpose process monitor or Task Manager replacement.
- A cross-platform desktop application.
- A cloud service or account system owned by this project.
- A web dashboard or a standalone main window.
- Remote monitoring of another machine.
- Automatic remediation of resource pressure, such as killing processes or changing power plans.

## Constraints

- The product targets Windows 10 version 2004 or later and Windows 11.
- The application should remain lightweight: no Electron runtime, no always-open browser engine, and no background service unless a documented requirement needs one.
- The application should not require administrator rights for normal operation.
- Credentials must stay on the local machine in a Windows-protected store.
- Provider integrations must degrade independently. One unavailable provider must not blank the taskbar or prevent other metrics from updating.
- Taskbar integration must use a supported technique. No technique has been selected; [ADR-0003](adr/0003-taskbar-integration-strategy.md) accepts the tray-first initial surface and defers the final taskbar readout. See [Architecture](architecture.md#decisions-and-open-questions).

## Foundation exit criteria

The foundation is complete when:

- The repository builds and tests on Windows CI.
- The coding standards and quality gates are documented and enforced.
- The branch, commit, and PR workflow is defined.
- The stack decision is recorded in an ADR.
- At least one product feature can be added without re-litigating the project structure.

The foundation is accepted. The tray-first walking skeleton now implements CPU utilization and physical RAM usage behind a Tray Icon and compact Tray Popup. GPU sources are decided conditionally in [ADR-0005](adr/0005-gpu-and-vram-metric-sources.md) and their implementation is tracked by [Issue #28](https://github.com/babo-jeonguk/BaboJUPulse/issues/28). Temperature, provider, settings, notification, packaging, and taskbar work remain future scope.
