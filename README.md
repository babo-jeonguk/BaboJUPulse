# BaboJUPulse

A lightweight Windows tray utility that keeps system resource use and AI coding subscription quotas visible without a separate dashboard.

> **Status: tray-first walking skeleton.** The application runs as a normal-user Windows tray process with a **Tray Icon** and a compact **Tray Popup** showing live CPU utilization, physical RAM usage, GPU utilization, dedicated GPU memory, and shared GPU memory. The GPU contract in [ADR-0005](docs/adr/0005-gpu-and-vram-metric-sources.md) supports one hardware adapter and one physical node; unsupported hardware and mapping states stay explicit. The popup can also opt in to one explicitly configured Codex, OpenCode Go, or Claude Code **Account** and show its provider-defined **Quota Windows**, **Banked Resets** where supplied, last receipt or sync, and explicit failure, unavailable, expired, conflict, or stale state under [ADR-0006](docs/adr/0006-provider-quota-sources.md), [ADR-0007](docs/adr/0007-account-identity-and-credential-ownership.md), [ADR-0008](docs/adr/0008-user-supplied-key-enrollment.md), and [ADR-0009](docs/adr/0009-claude-code-passive-capture.md). Claude Code capture is an explicitly unverified local context fed by a manually installed forwarding helper. The taskbar readout, temperature metrics, concurrent accounts, other providers, notifications, broader settings, packaging, and startup registration are not implemented. The Windows-native runtime, an authorized live Codex read, an authorized live OpenCode Go read with its actual key scope, and an authorized live Claude Code status-line capture remain separate verification gates. Do not install this build expecting a complete monitor.

## Why it exists

The information that matters while coding is scattered across Task Manager, vendor utilities, and several provider dashboards. BaboJUPulse is intended to put the repeated checks in one place: the Windows taskbar and system tray.

The product deliberately has no standalone main window. The taskbar readout, tray icon, and compact tray popup are the interface.

## Current walking skeleton

- One **Tray Icon** per running instance, with an Open command and an Exit command. Windows may place the icon in the notification-area overflow.
- A compact **Tray Popup** opened from the icon. It shows CPU busy-time percentage, physical RAM used/total GiB, GPU utilization, dedicated GPU memory, and shared GPU memory, with current availability and observation time for each reading.
- CPU and physical RAM are sampled independently about once per second. GPU metrics are sampled independently about once every two seconds. Closing the popup does not stop sampling.
- A reading that is not refreshed within its freshness window (three seconds for CPU/RAM, six seconds for each GPU metric) is shown as stale instead of current; explicit read failures, warm-up, unsupported coverage, genuine zero, and GPU saturation stay distinct. Only the latest result for each collector is queued for the UI.
- Quota monitoring is disabled by default. The user explicitly chooses Codex, OpenCode Go, or Claude Code. For Codex, the user selects a Windows-native Codex executable, optionally an existing Codex home, and an alias, then consents before the app-server can start. For OpenCode Go, the user enters an API key in a masked local dialog, confirms the unverified alias, and consents to storing the key in Windows Credential Manager and sending it only to the documented usage endpoint. For Claude Code, the user confirms an unverified local capture context, consents to the bounded local handoff, and installs the forwarding command manually. Quota refreshes about every ten minutes with jitter, retains the last successful observation with its original value-content and receipt times, becomes stale after thirty minutes, and suspends polling on auth-required, permission-denied, unsupported, account-mismatch, or missing-binding states. A passive source instead shows non-suspending waiting, no-window, expired-window, and conflict states. A manual or popup-open refresh is allowed only when the last read is at least two minutes old and not under backoff, and a passive refresh reads only local evidence.
- Only a local account UUID, alias, selected Codex paths, a keyed binding fingerprint, an opaque OpenCode Go secret reference, and non-secret Claude Code capture generation/context routing metadata are persisted under local application data. Claude Code also persists an opaque producer marker derived from the documented session ID, never the raw session ID. The HMAC key and, when present, the provider secret live in separate namespaced Windows Credential Manager entries. No token, email, provider user or workspace identifier, raw session ID, raw key, key digest, raw payload, or raw response is stored.
- OpenCode Go reports rolling, weekly, and monthly consumed percentages. Plan, banked resets, source time, and verified workspace identity are unavailable from that endpoint. The protected key is read per request, checked against the binding, and zeroed after use; deleting or replacing it while monitoring is active fails closed on the next read before any request. Key replacement is explicit removal and new enrollment. Incomplete protected-entry or configuration cleanup is reported explicitly and can be retried; a readable recoverable saved account is adopted after a failure or restart, and re-enrollment does not overwrite its pending cleanup targets. An unreadable saved record can be replaced by explicit re-enrollment or removed.
- Claude Code reports the documented 5-hour and weekly subscription windows through its status line. The user installs a separate forwarding helper in their own Claude settings; BaboJUPulse never edits settings, starts Claude Code, or requests inference. The payload has no stable account identity or backend source timestamp, so the account is labeled an unverified local capture context, shows waiting before the first data, preserves the original value-content age across repeated receipts and restart, treats zero as valid and missing windows as unavailable, shows a passed reset as expired without a new event, and reports a different local session's conflicting cached value as unavailable without advancing the selected value's age. A per-enrollment capture generation and marker reject old commands and late writers after removal or re-enrollment, and an opaque producer marker keeps one local session selected without claiming account identity. Installation, coexistence, and manual removal are in [Claude Code status line](docs/claude-code-statusline.md).
- Sampling continues across an Explorer restart, and the icon is restored without restarting the application.
- Exit stops UI delivery, requests metric and quota cancellation, and waits up to two seconds for running reads before closing. GPU native resources are released only after an in-flight read finishes; an owned Codex child is terminated on cancellation or timeout. A quota read that does not finish keeps its owned resources until completion.
- No standalone main window, taskbar readout, temperature metric, concurrent accounts, additional providers, notifications, broader settings, packaging, or startup-registration feature.

CPU utilization comes from `GetSystemTimes`, RAM usage from `GlobalMemoryStatusEx`, and GPU metrics from documented PDH counters joined to DXGI adapter metadata; these readings are not promised to match Task Manager exactly. [ADR-0004](docs/adr/0004-system-metric-sources.md) records the CPU/RAM sources. [ADR-0005](docs/adr/0005-gpu-and-vram-metric-sources.md) records the conditional GPU contract: one non-software adapter, one physical node, busiest-engine utilization, and separately reported dedicated and shared memory. Codex quota comes only from the documented local app-server reads after explicit consent; [ADR-0006](docs/adr/0006-provider-quota-sources.md) records the source and [ADR-0007](docs/adr/0007-account-identity-and-credential-ownership.md) records the account and credential boundary. OpenCode Go quota comes only from the documented HTTPS usage GET with the user's key; [ADR-0008](docs/adr/0008-user-supplied-key-enrollment.md) records its key-bound enrollment and credential boundary. Synthetic, controlled-child, and controlled-HTTP tests do not prove a live Windows provider login, response, or key scope.

## Scope

| Area | Current and planned capability |
| --- | --- |
| System monitoring | Current: CPU utilization, physical RAM usage, GPU utilization, dedicated GPU memory, and shared GPU memory. GPU metrics support one hardware adapter and one physical node; multiple adapters, ambiguous mappings, and unsupported environments are explicit. Planned: CPU/GPU temperatures where the hardware and drivers expose them |
| AI subscriptions | Current: one explicitly configured Codex, OpenCode Go, or Claude Code account with provider-defined quota windows, reset instants where supplied, banked-reset count only where supplied, account alias, last successful sync or local receipt, and explicit failure, unavailable, expired, conflict, or stale state. Planned: Antigravity; concurrent accounts; other provider-specific fields where documented |
| Windows integration | Current: Tray Icon and compact Tray Popup. Planned: persistent taskbar metrics (final goal), configurable metric visibility and ordering, startup with Windows, and resource or quota notifications |

This is product intent, not a promise that every provider exposes every field. Provider-specific limitations will be documented with each adapter. The initial Alpha is tray-first and does not include the taskbar readout; [ADR-0003](docs/adr/0003-taskbar-integration-strategy.md) records the taskbar deferral and the final goal.

## What it is not

- Not a general-purpose process monitor or a replacement for Task Manager.
- Not a cross-platform desktop app.
- Not a cloud service; account and metric ownership stays on the local machine unless a provider requires a network request.
- Not a dashboard with a main window.

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11.
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build from source.
- No administrator rights are required.

GPU readings depend on hardware, drivers, and the available performance counters. They are not guaranteed on every machine; unsupported adapters and mappings are reported explicitly. Temperature readings remain future scope.

## Build from source

```powershell
git clone https://github.com/babo-jeonguk/BaboJUPulse.git
cd BaboJUPulse
./scripts/setup-dev.ps1
dotnet build BaboJUPulse.slnx -c Release
```

WSL and Linux contributors can compile the Windows-targeted projects with `./scripts/setup-dev.sh` and the same `dotnet build` command. The WPF executable still only runs on Windows.

After building, start the tray process with `dotnet run --project src/BaboJUPulse -c Release` or the published executable. There is no startup main window; find the **Tray Icon** in the notification area or its overflow, use it to open the **Tray Popup**, and use **Exit** to stop the process. The build and test commands remain the required smoke check on platforms that cannot run WPF.

## Quality gates

```powershell
dotnet restore BaboJUPulse.slnx
dotnet format BaboJUPulse.slnx --verify-no-changes --no-restore
dotnet build BaboJUPulse.slnx -c Release --no-restore -warnaserror
dotnet test BaboJUPulse.slnx -c Release --no-build
```

CI runs the same gates on `windows-latest`. Warnings are errors, nullable reference types are enabled, formatting is verified rather than auto-applied, and restore audits direct and transitive packages. Selected analyzers reject blocking waits, dispatcher blocking, TLS validation bypass, arbitrary command strings, and excessive complexity or coupling.

Documentation changes also get a lightweight check that does not build the application:

```bash
bash scripts/test-check-documentation.sh
bash scripts/check-documentation.sh
```

It validates relative links, heading fragments, Git-ignored and local-only targets, table shape, fenced-code closure, and the public-content policy. The separate `documentation` workflow runs the same checks on every pull request and push to `main`; the required `build` check remains mandatory on the final head.

Suppression approval, gate integrity, and known limitations are in [Quality gates](docs/agents/quality-gates.md); the tool decisions are in [ADR-0002](docs/adr/0002-static-analysis-and-architecture-enforcement.md).

## Contributing

Bug reports and feature requests are welcome through the repository issue templates. Read [CONTRIBUTING.md](CONTRIBUTING.md) before opening a pull request. It covers issue search, branch setup, validation, review, privacy, and licensing. You may use any editor, IDE, or local workflow.

The internal agent workflow is described in [Development workflow](docs/agents/development-workflow.md). It is not a requirement for external contributors.

## Documentation

- [Product scope](docs/product-scope.md) — intended capabilities, constraints, and non-goals.
- [GLOSSARY](GLOSSARY.md) — canonical product-domain terminology.
- [Architecture](docs/architecture.md) — current shape and the boundaries future features must respect.
- [Development](docs/development.md) — setup, build/run, tests, workflow scripts, and troubleshooting.
- [Claude Code status line](docs/claude-code-statusline.md) — manual forwarding-helper installation, coexistence, freshness wording, and removal.
- [Development workflow](docs/agents/development-workflow.md) — issue-to-merge sequence and stage transitions.
- [Issue tracker](docs/agents/issue-tracker.md) and [triage labels](docs/agents/triage-labels.md) — issue readiness and repository labels.
- [Pull request](docs/agents/pull-request.md) and [PR merge](docs/agents/pr-merge.md) — PR evidence, documentation freshness, merge, and cleanup.
- [GitHub operations](docs/agents/github-operations.md) — issues, PRs, commits, publication, and local-only artifacts.
- [Quality gates](docs/agents/quality-gates.md) — verification, documentation validation, analyzer enforcement, suppressions, and limitations.
- [Architecture decisions](docs/adr/) — accepted decisions and their rationale.
- [Coding standards](CODING_STANDARDS.md) — enforceable engineering rules.
- [Agent guide](AGENTS.md) — entry point and task routing for coding agents.
- [Documentation map](docs/README.md) — index of all project documentation.

## Security

Do not commit credentials, tokens, account identifiers, local configuration, or references to local-only working artifacts. The implemented Codex path delegates login and refresh to the provider CLI and never reads its credential files. Its protected per-account HMAC key stays in Windows Credential Manager. The implemented OpenCode Go path stores the user-supplied key in a separate namespaced Windows Credential Manager entry and checks a transient key-derived digest through the existing binding fingerprint before each documented usage GET. The implemented Claude Code path reads only a bounded app-owned snapshot containing two quota windows, a sanitized CLI version, an opaque producer marker, and routing/timing metadata; it reads the documented session identifier only in memory to derive that marker and never persists it, and it does not read Claude credentials, transcripts, project paths, or prompts. The forwarding helper emits no stdout or network request. Keys, digests, raw payloads, and provider responses must never appear in source, logs, crash reports, fixtures, or public evidence. Removing the local account does not revoke provider-side access; revoke or delete the key in OpenCode Console and then replace or remove the local account. Claude Code forwarding commands are removed manually from the user's own settings. The application never revokes keys remotely and does not claim protection against same-user malware, administrators, or copied profiles.

Report vulnerabilities privately as described in [SECURITY.md](SECURITY.md), not in a public issue.

## License

[MIT](LICENSE)
