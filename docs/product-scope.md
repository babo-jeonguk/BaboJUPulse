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
- Configuration for accounts, notification thresholds, and startup behavior.

The taskbar and tray are the primary interface. A settings surface may exist, but it is secondary and should not become a general dashboard.

The initial surface is tray-first. `README.md` describes the current capabilities. A persistent readout remains a goal subject to the [taskbar integration decision](adr/0003-taskbar-integration-strategy.md).

## Intended capabilities

### System monitoring

- CPU utilization.
- RAM usage.
- GPU utilization.
- GPU dedicated and shared memory.
- CPU and GPU temperatures where the hardware, driver, and vendor interfaces expose them.

Each reading must expose freshness and availability. Show unavailable readings explicitly. Use [CPU and RAM sources](adr/0004-system-metric-sources.md) and [GPU sources](adr/0005-gpu-and-vram-metric-sources.md) as the baseline for source decisions.

### AI subscription monitoring

- Claude Code, Codex, Antigravity and OpenCode Go.
- Multiple accounts where separate local authorization contexts can be maintained. Distinct contexts do not prove distinct subscriptions.
- Quota used.
- Quota reset time.
- Provider-specific quota windows.
- Banked or manually available quota resets where the provider supports them.
- Custom account aliases.
- Last successful synchronization time.

Expose only supported fields. Keep unavailable values, uncertain identity and failed refreshes distinct. See [account limits](accounts.md) and [provider boundaries](architecture/providers.md).

### Windows integration

- Persistent taskbar metrics (final goal; not part of the initial tray-first Alpha).
- System tray icon.
- Compact tray popup.
- Unified Settings window for local Account ordering, notification thresholds, and startup configuration.
- Opt-in sign-in startup for the current Windows user.
- Opt-in local resource and quota notifications subject to Windows delivery policy.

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
- Taskbar integration must use a supported technique.
- No release process exists yet. An ADR decides packaging, signing, update channels and versioning before the first distributable build.
