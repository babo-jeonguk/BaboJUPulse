# BaboJUPulse

A lightweight Windows tray utility that keeps system resource use and AI coding subscription quotas visible without a separate dashboard.

> **Status: tray-first walking skeleton.** The application runs as a normal-user Windows tray process with a **Tray Icon** and a compact **Tray Popup** showing live CPU utilization, physical RAM usage, GPU utilization, dedicated GPU memory, and shared GPU memory. The GPU contract in [ADR-0005](docs/adr/0005-gpu-and-vram-metric-sources.md) supports one hardware adapter and one physical node; unsupported hardware and mapping states stay explicit. The popup can also monitor multiple explicitly configured Codex, OpenCode Go, and Claude Code **Accounts**, plus one Antigravity Account, concurrently. It selects one from a compact **Account Collection** list and shows its provider-defined **Quota Windows**, **Banked Resets** where supplied, last receipt or sync, and explicit failure, unavailable, expired, conflict, or stale state under [ADR-0006](docs/adr/0006-provider-quota-sources.md), [ADR-0007](docs/adr/0007-account-identity-and-credential-ownership.md), [ADR-0008](docs/adr/0008-user-supplied-key-enrollment.md), [ADR-0009](docs/adr/0009-claude-code-passive-capture.md), [ADR-0010](docs/adr/0010-antigravity-passive-capture.md), [ADR-0011](docs/adr/0011-concurrent-provider-accounts.md), [ADR-0012](docs/adr/0012-staged-same-provider-accounts.md), and [ADR-0013](docs/adr/0013-claude-code-independent-capture-contexts.md). Claude Code and Antigravity capture are explicitly unverified local contexts fed by manually installed forwarding helpers; multiple Claude Code Accounts require distinct user-declared configuration directories. The **Tray Popup** also has a compact **Display Preferences** surface for metric visibility and order and local **Account** order, plus a small explicit **Startup Registration** surface for opt-in current-user sign-in startup. Antigravity multi-account remains deferred. The taskbar readout, temperature metrics, further providers, notifications, and packaging are not implemented. The Windows-native runtime, an authorized live Codex read, an authorized live OpenCode Go read with its actual key scope, and authorized live Claude Code and Antigravity status-line captures remain separate verification gates. Do not install this build expecting a complete monitor.

## Why it exists

The information that matters while coding is scattered across Task Manager, vendor utilities, and several provider dashboards. BaboJUPulse is intended to put the repeated checks in one place: the Windows taskbar and system tray.

The product deliberately has no standalone main window. The taskbar readout, tray icon, and compact tray popup are the interface.

## Current walking skeleton

- One **Tray Icon** per running instance, with an Open command and an Exit command. Windows may place the icon in the notification-area overflow.
- A compact **Tray Popup** opened from the icon. It shows CPU busy-time percentage, physical RAM used/total GiB, GPU utilization, dedicated GPU memory, and shared GPU memory, with current availability and observation time for each reading. A compact **Display Preferences** dialog can independently show or hide and reorder the five real metrics, and can order configured **Accounts** by local **QuotaAccountId**. Hidden metrics keep sampling and ageing exactly like visible metrics. A small **Startup Registration** dialog exposes explicit Enable, Disable, Repair, and Remove actions for the current-user sign-in entry; startup is off by default and independent of display preferences.
- CPU and physical RAM are sampled independently about once per second. GPU metrics are sampled independently about every two seconds. Closing the popup does not stop sampling, and changing metric visibility or order never changes collector cadence. The popup and secondary settings or account dialogs are clamped to the selected monitor work area at the current DPI; content scrolls inside those bounds.
- A reading that is not refreshed within its freshness window (three seconds for CPU/RAM, six seconds for each GPU metric) is shown as stale instead of current; explicit read failures, warm-up, unsupported coverage, genuine zero, and GPU saturation stay distinct. Only the latest result for each collector is queued for the UI.
- Quota monitoring is disabled by default. The user explicitly chooses Codex, OpenCode Go, Claude Code, or Antigravity. For Codex, the user selects a Windows-native Codex executable, optionally an existing Codex home, and an alias, then consents before the app-server can start. For OpenCode Go, the user enters an API key in a masked local dialog, confirms the unverified alias, and consents to storing the key in Windows Credential Manager and sending it only to the documented usage endpoint. For Claude Code, the user selects an existing configuration directory, confirms an unverified local capture context, consents to the bounded local handoff, and installs the forwarding command manually in that context. For Antigravity, the user confirms the intended account email, consents to the unverified local capture context, and installs the forwarding command manually. Multiple Codex, OpenCode Go, and Claude Code **Accounts** can run concurrently with distinct local contexts, plus one Antigravity Account. The compact **Accounts** list shows provider, alias, and independent status, and selecting an entry by local **QuotaAccountId** shows that Account's detail and actions. An Antigravity provider that already has a disabled or cleanup-incomplete Account remains reserved; Claude Code, Codex, and OpenCode Go may add another Account with a distinct existing configuration directory, Codex home, or separate key. Quota refreshes about every ten minutes with jitter per Account, retains the last successful observation with its original value-content and receipt times, becomes stale after thirty minutes, and suspends polling on auth-required, permission-denied, unsupported, account-mismatch, or missing-binding states. A passive source instead shows non-suspending waiting, identity-unavailable, no-window, expired-window, and conflict states. A manual or popup-open refresh is allowed only when the last read is at least two minutes old and not under backoff, and a passive refresh reads only local evidence.
- A version-3 **Account Collection** persists only each local account UUID, alias, enabled state, authorization kind, selected Codex paths, declared Claude Code configuration directory, keyed binding fingerprint, opaque OpenCode Go secret reference, non-secret passive-capture generation/context routing metadata, pending cleanup references, and verification time under local application data. A version-2 singular record is read lazily and migrated on the first successful mutation without re-enrollment. Claude Code and Antigravity also persist an opaque producer marker derived from the documented conversation or session identifier, never the raw identifier. Antigravity persists a random comparison salt and a keyed email comparison marker, never the raw email. The declared Claude Code directory is a routing and collision declaration; BaboJUPulse does not read its settings, credentials, or contents. The HMAC key and, when present, the provider secret live in separate namespaced Windows Credential Manager entries. No token, email, provider user or workspace identifier, raw session or conversation identifier, raw key, key digest, raw payload, or raw response is stored.
- Display preferences live in a separate versioned `display-preferences.json` file under the same local application data directory, never in `accounts.json` or provider/credential state. It stores only stable metric identifiers with visibility, their order, and an ordered list of local account UUIDs. A missing file uses CPU, GPU utilization, dedicated GPU memory, shared GPU memory, and RAM in that order, all visible, and the original CPU/RAM/GPU tooltip order. Invalid, oversized, or unsupported-version content falls back to those defaults, preserves the original bytes, and shows a recovery note until an explicit settings reset or successful apply replaces it. A failed save leaves the previous file and applied display unchanged. A prior build that does not read this file ignores it and keeps its built-in display; account downgrade is not made safe by this feature.
- OpenCode Go reports rolling, weekly, and monthly consumed percentages. Plan, banked resets, source time, and verified workspace identity are unavailable from that endpoint. The protected key is read per request, checked against the binding, and zeroed after use; deleting or replacing it while monitoring is active fails closed on the next read before any request. Key replacement is explicit removal and new enrollment. Incomplete protected-entry or configuration cleanup is reported explicitly and can be retried; a readable recoverable saved account is adopted after a failure or restart, and re-enrollment does not overwrite its pending cleanup targets. An invalid, duplicate, conflicting, or unidentifiable collection is read-only recovery: it is preserved without automatic repair or deletion, and the affected scope does not authorize reads, cleanup, or re-enrollment until the user follows [Account collection recovery](docs/account-recovery.md).
- Claude Code reports the documented 5-hour and weekly subscription windows through its status line. The user selects an existing Claude Code configuration directory for each Account and installs a separate forwarding helper in that context's own settings; BaboJUPulse never edits settings, starts Claude Code, or requests inference, and does not read the directory's settings or credentials. The payload has no stable account identity or backend source timestamp, so the account is labeled an unverified local capture context, shows waiting before the first data, preserves the original value-content age across repeated receipts and restart, treats zero as valid and missing windows as unavailable, shows a passed reset as expired without a new event, and reports a different local session's conflicting cached value as unavailable without advancing the selected value's age. A per-enrollment capture generation and marker reject old commands and late writers after removal or re-enrollment, and an opaque producer marker keeps one local session selected without claiming account identity. Distinct directories are not proof of distinct subscriptions; a copied command, a broadcast wrapper, shared credentials, a project or managed status line, or a same-directory login change can defeat the intended routing. Installation, coexistence, and manual removal are in [Claude Code status line](docs/claude-code-statusline.md).
- Antigravity reports its documented dynamic quota buckets through its status line. The user confirms the intended account email, installs a separate forwarding helper in their own Antigravity settings, and consents to the unverified local context; BaboJUPulse never edits settings, starts Antigravity, reads credentials, or requests inference. Only an opaque keyed comparison marker is stored, so a different email is rejected as an account mismatch instead of silently rebinding. Bucket IDs stay opaque, `remaining_fraction` maps to a remaining percentage including zero, amount-only and disabled buckets stay unavailable, valid absolute reset times are retained, and the optional plan tier is a label. Repeated content preserves its value-content age; changed content advances only from the selected conversation, while a different conversation's different cached value is explicit ambiguity that never becomes current. A conversation rollover hands off producer selection when it first reports the retained value. Installation, coexistence, and manual removal are in [Antigravity status line](docs/antigravity-statusline.md).
- Sampling continues across an Explorer restart, and the icon is restored without restarting the application.
- Exit stops UI delivery, requests metric and quota cancellation, and waits up to two seconds for running reads before closing. GPU native resources are released only after an in-flight read finishes; an owned Codex child is terminated on cancellation or timeout. A quota read that does not finish keeps its owned resources until completion.
- No standalone main window, taskbar readout, temperature metric, Antigravity multi-account, further providers, notifications, or packaging feature.

### Multiple Codex, OpenCode Go, and Claude Code accounts

For Codex, the first Account may leave the home blank to use the normal Windows default. Each additional Account must select a distinct existing Windows-native Codex home that is already authenticated for the intended subscription; a blank home is rejected once a Codex Account exists. Reusing the same effective home is rejected even when the executable or path spelling differs, and the executable is not an identity. Do not copy auth files, share tokens, or create homes automatically.

For OpenCode Go, each Account needs its own key entered locally in its own masked dialog. BaboJUPulse stores a separate protected key reference and binding per Account, never compares keys, and never claims that two keys belong to different workspaces. Replacement removes the selected Account and asks for a new key; it does not change any sibling Account. Use the OpenCode Console to revoke a key that should no longer work.

For Claude Code, each Account declares one existing configuration directory that you use as `CLAUDE_CONFIG_DIR`. Launch Claude Code with that directory, sign in to the intended local context, and install the generated forwarding command only in that directory's own user `statusLine` settings. Reusing the same effective directory is rejected even when the path is written through a case difference, trailing separator, junction, symbolic link, drive substitution, or supported short-name alias. Distinct directories are local contexts, not proof of distinct subscriptions, and BaboJUPulse cannot verify which directory produced a snapshot. Do not copy a command into another context, broadcast one payload to several helpers, or assume shared credentials are separate. A project or managed `statusLine` can replace the user command. An older Claude Code Account with no declared directory remains usable alone; remove and re-enroll it before adding a second Claude Code Account. See [Claude Code status line](docs/claude-code-statusline.md) and [ADR-0013](docs/adr/0013-claude-code-independent-capture-contexts.md).

Antigravity remains one Account because its documented local sign-in and settings file are shared across local surfaces, so independent concurrent account contexts are not available. That is a limitation of the documented Antigravity contract in this release, not a permanent rejection of the idea. See [ADR-0013](docs/adr/0013-claude-code-independent-capture-contexts.md).

### Windows sign-in startup

Startup registration is off by default. Open the **Startup** surface from the **Tray Popup**, use **Enable startup** to add the current-user entry, and use **Disable startup** to remove it. Only one fixed product-owned value, `BaboJUPulse`, is written under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`; its data is the exact quoted absolute path of the running `BaboJUPulse.exe` apphost with no arguments. Only a local drive-letter apphost path is supported; UNC, device-namespace, stream, reserved-name, malformed-segment, and trailing dot/space forms are rejected. No service, elevated task, installer, startup-folder duplicate, or HKLM entry is created.

The registry value is the source of truth. BaboJUPulse never changes it merely because the application starts, exits, opens settings, or applies display preferences. Each explicit action uses the state that was displayed; if the value changes before the action runs, the action is rejected and the refreshed state is shown. Closing the Startup surface does not undo an action that was already admitted; reopen it to inspect the observed state. A matching value means registered, not guaranteed to launch: Windows may delay or disable startup apps, and a Windows or policy disable is respected. Manage the entry in Windows Settings > Apps > Startup or Task Manager; BaboJUPulse does not read or override undocumented startup-approval data.

If the executable moves, is copied, or is upgraded, the existing entry is stale. BaboJUPulse does not repair it automatically. Open the Startup surface and use **Repair registration** to replace the app-owned stale entry with the current path, or **Remove stale entry** to delete it. A conflicting or unrecognized value is preserved and must be resolved manually. Reverting the source change does not remove an existing OS entry: disable or remove the verified owned entry first. Uninstalling or deleting the executable without disabling startup leaves a stale entry that may require manual cleanup. See [ADR-0014](docs/adr/0014-windows-sign-in-startup-registration.md).

CPU utilization comes from `GetSystemTimes`, RAM usage from `GlobalMemoryStatusEx`, and GPU metrics from documented PDH counters joined to DXGI adapter metadata; these readings are not promised to match Task Manager exactly. [ADR-0004](docs/adr/0004-system-metric-sources.md) records the CPU/RAM sources. [ADR-0005](docs/adr/0005-gpu-and-vram-metric-sources.md) records the conditional GPU contract: one non-software adapter, one physical node, busiest-engine utilization, and separately reported dedicated and shared memory. Codex quota comes only from the documented local app-server reads after explicit consent; [ADR-0006](docs/adr/0006-provider-quota-sources.md) records the source and [ADR-0007](docs/adr/0007-account-identity-and-credential-ownership.md) records the account and credential boundary. OpenCode Go quota comes only from the documented HTTPS usage GET with the user's key; [ADR-0008](docs/adr/0008-user-supplied-key-enrollment.md) records its key-bound enrollment and credential boundary. Antigravity quota comes only from the documented passive status line through a manually installed local helper; [ADR-0010](docs/adr/0010-antigravity-passive-capture.md) records its unverified local context, keyed email comparison, and producer policy. Synthetic, controlled-child, controlled-HTTP, and local-capture tests do not prove a live Windows provider login, response, key scope, or status-line capture.

## Scope

| Area | Current and planned capability |
| --- | --- |
| System monitoring | Current: CPU utilization, physical RAM usage, GPU utilization, dedicated GPU memory, and shared GPU memory. GPU metrics support one hardware adapter and one physical node; multiple adapters, ambiguous mappings, and unsupported environments are explicit. Planned: CPU/GPU temperatures where the hardware and drivers expose them |
| AI subscriptions | Current: multiple Codex, OpenCode Go, and Claude Code Accounts plus one Antigravity Account running concurrently, with a compact Accounts list, provider-defined quota windows, reset instants where supplied, banked-reset count only where supplied, account alias, last successful sync or local receipt, and explicit failure, unavailable, identity-unavailable, expired, conflict, or stale state. Planned: Antigravity multi-account when a documented independent context and stable identity exist, and further provider-specific fields where documented |
| Windows integration | Current: Tray Icon, compact Tray Popup, configurable metric visibility and ordering, local Account ordering through a secondary settings dialog, and opt-in reversible current-user startup registration. Planned: persistent taskbar metrics (final goal) and resource or quota notifications |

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

After building, start the tray process with `dotnet run --project src/BaboJUPulse -c Release` or the published executable. There is no startup main window; find the **Tray Icon** in the notification area or its overflow, use it to open the **Tray Popup**, and use **Exit** to stop the process. Use **Startup** in the popup for explicit opt-in Windows sign-in registration. The build and test commands remain the required smoke check on platforms that cannot run WPF.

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
- [Antigravity status line](docs/antigravity-statusline.md) — intended-email confirmation, manual forwarding-helper installation, coexistence, freshness wording, and removal.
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

Do not commit credentials, tokens, account identifiers, local configuration, or references to local-only working artifacts. The implemented Codex path delegates login and refresh to the provider CLI and never reads its credential files. Its protected per-account HMAC key stays in Windows Credential Manager. The implemented OpenCode Go path stores the user-supplied key in a separate namespaced Windows Credential Manager entry and checks a transient key-derived digest through the existing binding fingerprint before each documented usage GET. The implemented Claude Code path persists only a declared configuration-directory path and an app-owned snapshot containing two quota windows, a sanitized CLI version, an opaque producer marker, and routing/timing metadata; it does not read the directory's settings, credentials, transcripts, or project paths, reads the documented session identifier only in memory to derive the producer marker, and never persists it. The implemented Antigravity path reads only a bounded app-owned snapshot containing opaque bucket IDs, valid remaining fractions, valid absolute reset times, an optional plan label, a sanitized CLI version, an opaque producer marker, and routing/timing metadata; it holds the documented email transiently to compare a keyed marker, reads the conversation identifier only in memory to derive the producer marker, and never stores the raw email or conversation identifier. Both forwarding helpers emit no stdout or network request and do not read provider credentials or auth files. Startup registration stores only the current executable path in the documented current-user Run value; it contains no credential, account identifier, or provider data. Keys, digests, raw payloads, and provider responses must never appear in source, logs, crash reports, fixtures, or public evidence. Removing the local account does not revoke provider-side access; revoke or delete the key in OpenCode Console and then replace or remove the local account. Claude Code forwarding commands are removed manually from the user's own settings. The application never revokes keys remotely and does not claim protection against same-user malware, administrators, or copied profiles.

Report vulnerabilities privately as described in [SECURITY.md](SECURITY.md), not in a public issue.

## License

[MIT](LICENSE)
