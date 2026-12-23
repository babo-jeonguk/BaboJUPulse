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

### Initial Alpha and final goal

The initial Application Walking Skeleton and Alpha are tray-first. They use a **Tray Icon** and a compact **Tray Popup** with four fixed metric tiles for CPU utilization, RAM usage, GPU utilization, and dedicated GPU memory, plus a unified secondary **Settings** window for local **Account** order, notification preferences, and current-user sign-in startup. They do not include a **Taskbar Readout** or an experimental taskbar readout. CPU utilization, RAM usage, GPU utilization, dedicated GPU memory, and shared GPU memory are the initial system metrics. [ADR-0005](adr/0005-gpu-and-vram-metric-sources.md) limits GPU support to one hardware adapter and one physical node; unsupported adapters and mappings stay explicit. The current account slice implements multiple explicitly configured Codex, OpenCode Go, and Claude Code **Accounts**, plus one Antigravity Account, running concurrently through the opt-in [ADR-0006](adr/0006-provider-quota-sources.md), [ADR-0007](adr/0007-account-identity-and-credential-ownership.md), [ADR-0008](adr/0008-user-supplied-key-enrollment.md), [ADR-0009](adr/0009-claude-code-passive-capture.md), [ADR-0010](adr/0010-antigravity-passive-capture.md), [ADR-0011](adr/0011-concurrent-provider-accounts.md), [ADR-0012](adr/0012-staged-same-provider-accounts.md), and [ADR-0013](adr/0013-claude-code-independent-capture-contexts.md) boundaries. Antigravity multi-account and further providers remain future scope. [ADR-0016](adr/0016-antigravity-manual-quota-refresh.md) implements an explicit manual-only Antigravity source for new enrollment, and [ADR-0021](adr/0021-single-action-antigravity-refresh.md) makes Refresh a single action with child-only CLI update suppression, while existing passive records keep their legacy behavior. [ADR-0020](adr/0020-claude-code-setup-diagnosis.md) adds bounded read-only setup diagnosis of the declared folder's user-level `statusLine` while the setup screen is open, without writing settings, and allows reopening setup for an Account that has not connected. CPU and GPU temperatures remain unavailable until their sources are decided. The current Alpha persists local Account-order preferences separately from the **Account Collection**, with fixed popup metric presentation. It also supports an explicit, reversible, current-user sign-in **Startup Registration** under [ADR-0014](adr/0014-windows-sign-in-startup-registration.md); startup is off by default and changes independently of Account-order or notification preferences. Opt-in **Resource Alerts** and **Quota Alerts** are delivered through the existing **Tray Icon** under [ADR-0015](adr/0015-tray-icon-notifications.md); notifications are off by default, separate from Account-order and startup settings, and do not add a taskbar readout or provider request. Taskbar readout remains future scope.

The final product keeps the persistent taskbar readout as a goal. No supported taskbar technique has been selected; [ADR-0003](adr/0003-taskbar-integration-strategy.md) records the deferral and the conditions for reopening technical selection. The tray-first Alpha is a staged delivery decision, not a reduction of the final product scope.

## Intended capabilities

### System monitoring

- CPU utilization.
- RAM usage.
- GPU utilization.
- GPU dedicated and shared memory.
- CPU and GPU temperatures where the hardware, driver, and vendor interfaces expose them.

Readings must carry their own freshness and availability. A metric that cannot be read is shown as unavailable, not as zero. CPU utilization and RAM usage have decided initial sources in [ADR-0004](adr/0004-system-metric-sources.md). GPU utilization and dedicated/shared GPU memory have a conditional source decision in [ADR-0005](adr/0005-gpu-and-vram-metric-sources.md) for one hardware adapter and one physical node; unsupported adapters and mappings stay explicit. CPU and GPU temperatures remain deferred candidates; their availability depends on the eventual source decision and on the hardware, drivers, and vendor interfaces.

### AI subscription monitoring

- Claude Code, Codex, Antigravity, and OpenCode Go. Codex, OpenCode Go, Claude Code, and both manual and legacy passive Antigravity modes are implemented providers. [ADR-0016](adr/0016-antigravity-manual-quota-refresh.md) decides the manual source for new enrollment.
- Multiple accounts per provider. The current stage monitors multiple Codex, OpenCode Go, and Claude Code accounts concurrently with distinct local contexts, and at most one Antigravity account across manual and legacy passive modes. Antigravity multi-account follows only if a documented independent context and stable identity exist.
- Remaining quota.
- Quota reset time.
- Provider-specific quota windows.
- Banked or manually available quota resets where the provider supports them.
- Custom account aliases.
- Last successful synchronization time.

Provider support is not uniform. Each adapter must document which fields it can supply and how it handles a provider that does not expose a field. The implemented Codex adapter reports ChatGPT subscription quota read through an owned app-server child, retains provider bucket and primary/secondary window identity, and reports the authoritative banked-reset count only when the provider supplies it. It does not assume a universal window schedule, infer a reset success, or consume a reset. The implemented OpenCode Go adapter reads the documented usage endpoint with a user-supplied key, reports rolling, weekly, and monthly consumed percentages, and explicitly leaves plan, banked resets, source time, and verified workspace identity unavailable. The implemented Claude Code adapter reads a bounded local snapshot produced by a bundled forwarding helper that the user adds to Claude Code for a user-declared existing configuration directory. Multiple accounts require distinct directories that resolve to different physical locations; the directory is a routing and collision context, not verified subscription identity. Enrollment and refresh do not read its settings, credentials, or contents; while the setup screen is open, [ADR-0020](adr/0020-claude-code-setup-diagnosis.md) reads only the top-level `statusLine` in that directory's `settings.json`, read-only and bounded, and never writes it. The adapter reports the documented 5-hour and weekly consumed percentages and optional reset instants, treats zero as valid and missing windows as unavailable, shows passed resets as expired, keeps one opaque local producer selected so a different session's cached value is ambiguous rather than silently fresh, and explicitly leaves plan, banked resets, verified account identity, and backend source time unavailable. It never edits Claude settings, starts Claude Code, or requests inference. Distinct directories do not prove distinct subscriptions, and a copied command, broadcast wrapper, shared credential, project or managed status line, or same-directory login change remains outside verification. The implemented Antigravity adapter reads a bounded local snapshot produced by a manually installed forwarding helper after the user confirms the intended account email. It reports the documented dynamic quota buckets as remaining percentages, treats zero as valid, leaves disabled and amount-only buckets unavailable, uses only valid absolute reset times, displays the optional plan tier as a label, rejects a different email as an account mismatch, and never persists the raw email or conversation identifier. It keeps the retained value ambiguous rather than fresh when a different conversation reports different cached content, and explicitly leaves banked resets, verified account identity, and backend source time unavailable. It never edits Antigravity settings, starts Antigravity, reads credentials, or requests inference. [ADR-0016](adr/0016-antigravity-manual-quota-refresh.md) implements the replacement manual-only source for new enrollment, and [ADR-0017](adr/0017-antigravity-per-selection-approval-and-enrollment-path-discovery.md) removes its fixed release restriction and adds bounded enrollment path discovery. The user explicitly approves a trusted Google-signed Windows x64 native executable named `antigravity.exe` or `agy.exe` at enrollment, and one activation of **Refresh** starts at most one attempt without a confirmation dialog or repeated consent. The adapter runs one fixed-argument process with owned tree termination, a child-only `AGY_CLI_DISABLE_AUTO_UPDATE=true` environment entry, and a bounded strict parser. Unknown, absent, or arbitrary version metadata is descriptive only; the exact per-selection SHA-256 is used only to detect a changed binary, which fails closed until explicit removal and re-enrollment. Add Account offers bounded read-only local path candidates for Codex executables, Claude Code configuration directories, and Antigravity executables while keeping Codex home independent, Claude Code contexts distinct, OpenCode Go key-only, and manual Browse always available. Existing passive records keep the legacy path above. The manual result has local retrieval time only, no verified identity, and is excluded from quota and recovery alerts; automatic polling remains out of scope. Windows-native execution is the only supported provider environment; WSL integration is out of scope.

### Windows integration

- Persistent taskbar metrics (final goal; not part of the initial tray-first Alpha).
- System tray icon.
- Compact tray popup.
- Unified Settings window for local Account ordering, notification thresholds, and startup configuration.
- Automatic startup with Windows. Implemented as opt-in, reversible current-user registration for the unpackaged Alpha under [ADR-0014](adr/0014-windows-sign-in-startup-registration.md); Windows may still delay or disable a registered startup app.
- Resource and quota notifications. Implemented as opt-in, local, bounded observations delivered through the existing **Tray Icon** under [ADR-0015](adr/0015-tray-icon-notifications.md); no guaranteed OS delivery, persistent history, or provider request.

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

The foundation is accepted. The tray-first walking skeleton now implements CPU utilization, physical RAM usage, GPU utilization, dedicated GPU memory, and shared GPU memory sampling behind a Tray Icon and compact Tray Popup with four fixed metric tiles. It also implements a unified secondary Settings window for local Account order, notifications, and startup. GPU coverage follows the conditional one-adapter, one-node contract in [ADR-0005](adr/0005-gpu-and-vram-metric-sources.md). The current provider stage monitors multiple opt-in Codex, OpenCode Go, and Claude Code accounts with distinct local contexts, plus one Antigravity account, concurrently and presents a compact account list with independent detail under [ADR-0006](adr/0006-provider-quota-sources.md), [ADR-0007](adr/0007-account-identity-and-credential-ownership.md), [ADR-0008](adr/0008-user-supplied-key-enrollment.md), [ADR-0009](adr/0009-claude-code-passive-capture.md), [ADR-0010](adr/0010-antigravity-passive-capture.md), [ADR-0011](adr/0011-concurrent-provider-accounts.md), [ADR-0012](adr/0012-staged-same-provider-accounts.md), and [ADR-0013](adr/0013-claude-code-independent-capture-contexts.md); Antigravity multi-account, further providers, temperature, broader settings, packaging, and taskbar work remain future scope. [ADR-0016](adr/0016-antigravity-manual-quota-refresh.md) implements an explicit manual-only Antigravity source for new enrollment while existing passive records remain legacy. Startup registration is implemented as opt-in, reversible current-user registration for the unpackaged Alpha under [ADR-0014](adr/0014-windows-sign-in-startup-registration.md), and opt-in resource and quota notifications are implemented through the existing **Tray Icon** under [ADR-0015](adr/0015-tray-icon-notifications.md). The Windows-native runtime, authorized live Codex read, authorized live OpenCode Go read with its actual key scope, and authorized live Claude Code and Antigravity status-line captures are separate runtime gates, not implied by build or synthetic-test success. The Antigravity manual source's supported session-closed native path has passed its separately authorized acceptance gate; concurrent-session safety, verified identity, zero model turns or tokens, and universal process containment remain unverified or unobserved.
