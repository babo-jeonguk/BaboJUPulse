# Architecture

> **Status:** implemented tray-first walking skeleton. CPU utilization, physical RAM usage, GPU utilization, dedicated GPU memory, and shared GPU memory are sampled by the application and shown in a WPF **Tray Popup** opened from a **Tray Icon**. The same popup can opt in to one explicitly configured Codex, OpenCode Go, or Claude Code **Account** and render its provider-defined **Quota Windows**, **Banked Resets** where supplied, last receipt or synchronization, and explicit failure, unavailable, expired, conflict, or stale state. The taskbar technique remains deferred by [ADR-0003](adr/0003-taskbar-integration-strategy.md); temperature, concurrent accounts, other providers, notifications, and broader settings work are not implemented. [ADR-0004](adr/0004-system-metric-sources.md) decides the initial CPU and RAM sources. [ADR-0005](adr/0005-gpu-and-vram-metric-sources.md) accepts a conditional PDH and DXGI source for GPU metrics on one hardware adapter and one physical node. [ADR-0006](adr/0006-provider-quota-sources.md) accepts Codex through an owned app-server child as the first provider, [ADR-0007](adr/0007-account-identity-and-credential-ownership.md) accepts delegated login plus a keyed local binding, [ADR-0008](adr/0008-user-supplied-key-enrollment.md) accepts key-bound enrollment and the protected user-supplied key boundary for OpenCode Go, and [ADR-0009](adr/0009-claude-code-passive-capture.md) accepts the explicitly unverified Claude Code local capture context and manual forwarding helper. Product-specific vocabulary is in [GLOSSARY.md](../GLOSSARY.md); this document uses those terms.

## Current shape

The repository contains:

- `src/BaboJUPulse/` — the WPF executable. It hosts the **Tray Icon**, the compact **Tray Popup**, the Windows CPU, memory, and GPU adapters, the Windows Credential Manager key-store adapter, the provider chooser and account consent dialogs, and composition of the continuous sampling and quota-refresh application.
- `src/BaboJUPulse.ClaudeCode.StatusLine/` — the silent manual forwarding helper. It reads bounded status-line stdin through the Core parsing contract, writes only the app-owned local snapshot, emits no stdout, and performs no network, credential, authentication, or inference operation.
- `src/BaboJUPulse.Core/` — portable metric, sampling, quota, account, and presentation-state modules: CPU delta and baseline logic, physical-RAM validation, GPU identity and counter parsing, busiest-engine aggregation, dedicated/shared memory validation, the **Metric Sample** availability/freshness contract, independent metric sampling loops with an owned start/stop lifetime, the shared quota account/snapshot contract, honest observation-time provenance and passive freshness, per-account quota refresh policy, the Codex app-server adapter, the OpenCode Go HTTPS usage adapter, the Claude Code passive capture adapter and bounded snapshot contract, keyed binding and local account lifecycle with a testable key-store seam and provider-local cleanup seam, bounded latest-value publication, and Tray Popup view state.
- `tests/BaboJUPulse.Core.Tests/` — pure tests for CPU, RAM, and GPU calculation, invalid and failure paths, stale retention and time-based expiry, sampling independence, non-overlap, bounded publication, cancellation, bounded shutdown, GPU resource ownership, quota window and banked-reset semantics, explicit source/content/acquisition time bases, no-data and conflict outcomes, window expiry, account binding fingerprints and protected provider secrets, refresh backoff/suspension, the in-memory fake provider, Codex protocol fixtures through a controlled child process, controlled OpenCode Go HTTP fixtures for meters, status mapping, redirects, bounds, timeout, and binding failure, Claude Code synthetic status-line parsing, bounded atomic snapshot ordering/concurrency/conflict/cleanup, real shared-lifecycle enrollment/restart/removal, deterministic retired-read/removal/rebind gating, and popup placement.
- `tests/BaboJUPulse.ArchitectureTests/` — repository and configuration invariants plus ArchUnitNET dependency boundaries for the pure Core assembly, including separation of shared presentation and shared account lifecycle from the Claude Code, Codex, and OpenCode Go adapters.

The tray process uses `OnExplicitShutdown` and no `StartupUri`. It creates one **Tray Icon**, keeps CPU and RAM sampling independent of **Tray Popup** visibility, and exits only through the **Tray Icon**'s Exit command or session ending. Explorer recreation re-registers the icon through the notification-area mechanism.

[ADR-0002](adr/0002-static-analysis-and-architecture-enforcement.md)'s ArchUnitNET trigger applies now that the walking skeleton has a second production assembly. `DependencyBoundaryTests` enforces that Core does not depend on Windows UI or interop and that its namespaces remain cycle-free. Windows hosts and native adapters remain in the app assembly.

## Sampling lifetime, delivery, and freshness

CPU, RAM, and GPU loops start on independent long-running tasks, so the synchronous part of a native read blocks only its own metric. Each loop allows one acquisition in flight, reports documented read failures as unavailable outcomes, and publishes an explicit failed reading before faulting on an unexpected exception. CPU and RAM use approximately one-second intervals; GPU uses approximately two seconds.

Sampling callbacks never touch WPF directly. They store the latest reading for each metric in a bounded buffer and ask for at most one dispatcher drain. A delayed drain delivers the latest value for each collector without queueing one callback per sample, and a stopped buffer makes a queued drain a no-op so a late result cannot reach released UI resources.

**Freshness** is evaluated when state is rendered, using the sample's original observation time and an injectable clock. The initial local defaults are three nominal sampling intervals: three seconds for the one-second CPU/RAM cadence and six seconds for the two-second GPU cadence. These are starting values, not architectural invariants. A reading at or beyond its age is shown as stale in both the **Tray Popup** and **Tray Icon** tooltip; it is not rewritten as a failed acquisition. A reading observed in the future because the wall clock moved backward is treated as current rather than stale. Delayed dispatch is measured from the original observation time, so it cannot make old data look new. GPU utilization, dedicated memory, and shared memory keep independent availability and freshness even when one acquisition produces them together.

Shutdown stops UI delivery first, requests cancellation, observes completion and faults, and waits at most two seconds for the loops. If a synchronous native read outlives that grace period, the result is a timeout, the process does not claim completion, and the cancellation source and the owned GPU source stay with the still-running work until it finishes. Cancellation cannot interrupt arbitrary synchronous P/Invoke; a deferred cleanup or process exit releases it. A repeated Exit or session ending reuses the same shutdown operation.

## Quota refresh and account lifecycle

The shared quota port returns an account-scoped quota observation or an explicit failure. The application-owned coordinator allows one read in flight per account, schedules about every ten minutes with jitter, marks a retained observation stale after thirty minutes, permits a manual or popup-open refresh only when the last read is at least two minutes old, applies capped transient backoff and `Retry-After`, and suspends automatic and manual polling after auth-required, unsupported, or account-mismatch states. Provider failures stay independent of CPU, RAM, and GPU sampling. A stopped or replaced account generation cannot publish a late result. Replacement activation stops the previous coordinator and waits for a timed-out outstanding read to finish within a bounded, cancellable grace; if it cannot, activation is deferred with an explicit state instead of starting an overlapping read.

The Codex adapter owns a short-lived owned child per read, the documented `initialize`/`initialized` handshake, allowlisted `account/read` and `account/rateLimits/read` calls, response matching, bounded line sizes, identity checks before and after the read, account-change notification rejection, mapping, and process-tree cleanup. It never logs raw provider output or account identifiers.

The OpenCode Go adapter owns the fixed `GET https://opencode.ai/inference/go/v1/usage` destination, the per-request bearer header, default TLS validation, no redirects, cookies, proxy or default credentials, a bounded response and timeout, the three consumed-percentage meters, reset-time handling, `Retry-After`, and status-to-failure mapping. A `Retry-After` longer than 24 hours suspends with an explicit deferred state instead of shortening the delay or scheduling an out-of-range timer. It ignores the meter status for arithmetic, treats quota exhaustion as data rather than HTTP 429, and never invents a plan, banked reset, source timestamp, or workspace identity. Its response has no stable identity, so enrollment is **Key-Bound Enrollment** under [ADR-0008](adr/0008-user-supplied-key-enrollment.md).

The Claude Code adapter owns the passive local capture binding, generation marker verification, bounded snapshot reader, strict status-line parser, conflict policy, window mapping, and cleanup capability. It is **Passive Capture Context** enrollment under [ADR-0009](adr/0009-claude-code-passive-capture.md), not a verified subscription identity. A manually installed helper reads bounded status-line stdin, verifies the active generation and context marker under the same cross-process coordination lock used by removal, and atomically writes only the two documented windows, a sanitized CLI version, and local timing/routing metadata. The adapter never starts Claude Code, reads credentials or transcripts, edits settings, executes the user's existing status line, or requests inference. Repeated identical content preserves its original value-content time; changed content is bounded by local receipt rather than a claimed backend sample; conflicting same-context values become unavailable; a passed reset is expired even without a new event. The helper emits no stdout and shares one tested parser/snapshot contract with the adapter.

All three providers are opt-in and disabled by default. The user selects a provider, then either a trusted Windows-native Codex executable, optional Codex home, and alias, or an OpenCode Go key and alias in a masked local dialog, or a Claude Code alias and explicit unverified-local-context consent, and explicitly consents. Minimal versioned non-secret configuration lives under the current user's local application data. Configuration version 2 is additive for OpenCode Go: a `UserSuppliedKey` record stores only an opaque provider-secret reference and is invalid without it; existing Codex records load unchanged. Claude Code records add a local-capture authorization kind and opaque generation/context settings; existing Codex and OpenCode Go records also load unchanged. A per-account HMAC key and an optional provider secret live in separate provider-scoped Windows Credential Manager entries. The OpenCode Go adapter reads the protected provider secret through a narrow per-request seam, checks a provider-local domain-separated key digest through the existing keyed verifier before each request, and zeroes the mutable buffer afterward; it does not retain the key for its activation lifetime. A credential deletion or replacement while monitoring remains active is detected on the next read. Missing or changed protected material fails closed. Raw provider identifiers, keys, digests, tokens, cookies, and responses are not persisted. Missing or corrupt local state requires explicit re-confirmation. [ADR-0006](adr/0006-provider-quota-sources.md), [ADR-0007](adr/0007-account-identity-and-credential-ownership.md), [ADR-0008](adr/0008-user-supplied-key-enrollment.md), and [ADR-0009](adr/0009-claude-code-passive-capture.md) own the source, identity, and credential decisions.

Provider-specific settings and adapter construction stay in a provider composition module. Shared account activation, refresh, persistence, and quota presentation see only an opaque enrollment request/settings dictionary, transient protected-secret input, an optional provider-local cleanup capability, and the provider composition seam; adding another provider must not require edits to those shared modules. A small application-owned resolver selects among the three known compositions for a saved provider identifier. The Codex composition owns its executable/home keys, consent-to-enrollment validation, and `CodexQuotaProvider` construction. The OpenCode Go composition owns its consent gate, key enrollment capability, and `OpenCodeGoProvider` construction. The Claude Code composition owns its unverified-local-context consent gate, generation marker, snapshot reader, and `ClaudeCodeQuotaProvider` construction.

Account key replacement is explicit removal followed by a new enrollment with a new local account UUID; the same-UUID Codex-style rebind is rejected for provider-owned secrets and for unverified local capture. Removal stops and invalidates the account before provider-local capture files and protected entries are deleted. For Claude Code, removal deletes the generation marker first under the same coordination lock as the helper, then the snapshot and owned temporary files, then protected binding entries and configuration; a running old helper therefore cannot recreate removed state, and unrelated files are never deleted. Protected-entry, provider-local, or configuration cleanup failures are explicit cleanup-incomplete outcomes that retain the configuration and its generation reference for a removal retry; removal does not report success while a recorded target or owned capture target remains. The shared lifecycle reconciles the running account with that persisted configuration before enrollment, rebind, settings changes, or removal, so a readable recoverable record left by a failed transaction is adopted instead of being overwritten; removal deletes the persisted account's targets, and re-enrollment remains blocked until cleanup succeeds. An unreadable record cannot name its protected entries, so explicit re-enrollment may replace it, removal deletes the record from the best available state, and rebind fails closed. Cancellation with failed cleanup raises an explicit cleanup exception. A coordinator whose stop times out remains owned until its read actually completes, and enrollment, rebind validation, and replacement activation wait a bounded, cancellable grace instead of overlapping an owned read.

## Target boundaries

```text
┌─────────────────────────────────────────────────────────┐
│ Windows hosts                                            │
│ taskbar readout · tray icon · tray popup · notifications │
└──────────────────────────┬──────────────────────────────┘
                           │ view state / user intent
┌──────────────────────────▼──────────────────────────────┐
│ Application                                              │
│ refresh scheduling · metric ordering · sync orchestration│
│ notification rules · settings application                │
└───────────────┬──────────────────────────┬──────────────┘
                │                          │
┌───────────────▼──────────────┐  ┌────────▼──────────────┐
│ Domain                       │  │ Provider adapters      │
│ metric samples · accounts    │  │ Claude Code · Codex    │
│ quota windows · reset state  │  │ Antigravity · OpenCode │
└───────────────▲──────────────┘  └────────┬──────────────┘
                │                          │
┌───────────────┴──────────────────────────▼──────────────┐
│ Infrastructure                                           │
│ Windows performance APIs · GPU/vendor APIs · credentials │
│ HTTP clients · local persistence                         │
└─────────────────────────────────────────────────────────┘
```

The diagram is a dependency direction, not a file layout. Do not create all of these layers in advance. The initial host path is the **Tray Icon** and **Tray Popup**. The **Taskbar Readout** remains in the target boundary but is not a dependency of application scheduling, and domain and application state must remain usable while the popup is closed.

## Rules

- Domain types are pure. They do not reference WPF, Windows interop, HTTP, or provider SDKs.
- Hosts render and forward intent. They do not collect metrics, parse provider payloads, or decide quota semantics.
- Host visibility is not application lifetime. Closing the **Tray Popup** must not stop **Metric** sampling, and the taskbar host remains optional until its technique is selected.
- Provider-specific capabilities stay in adapters. A missing capability is represented explicitly, not as a zero value.
- Infrastructure is replaceable at its boundary. A hardware sensor, HTTP client, clock, or credential store must have a testable seam.
- The application owns scheduling and failure isolation. A failed provider refresh must not stop system metrics, and a failed GPU probe must not stop CPU readings.
- Windows interop is isolated and documented. Native handles use `SafeHandle`; ownership is explicit.
- One process, no elevation by default, no background service until a documented requirement demands one.

## Module design

The boundaries above are only useful if the code inside them is shaped well. Use the following vocabulary when designing or reviewing a module. The enforceable code rules are in [Coding standards](../CODING_STANDARDS.md).

- **Module** means anything with an interface and an implementation: a function, type, package, or a slice spanning several collaborators. **Interface** means everything a caller must know to use it correctly, including invariants, ordering, failure modes, and configuration. It is broader than a method signature.
- **Depth** is leverage at the interface: how much useful behavior a caller or test can exercise per unit of interface it must learn. A module is deep when substantial behavior sits behind a small, clear contract. Depth is a property of the interface, not a count of lines or classes.
- **Seam** is the place where a module's interface lives and behavior can be replaced without editing that place. **Adapter** is the role a concrete implementation plays at a seam. Put a seam where something genuinely varies or must be tested in isolation, not on every class.
- **Leverage** is what callers gain from depth. **Locality** is what maintainers gain: one place to change, verify, and understand a behavior.

A provider adapter is a good example of a deep module. Its interface should let the application refresh an account and receive a quota result or an explicit failure. Authentication, request construction, provider-specific parsing, retry rules, and error translation belong behind that interface. The taskbar host, tray host, and notification rules must not learn provider payload shapes.

Depth does not require a large class. A deep module may be composed of small internal types, helpers, and internal seams that its own tests use. Only the external contract is part of the interface.

Apply these tests when adding or changing a module:

- **The deletion test.** If deleting the module would move its complexity into several callers, it earns its keep. If the complexity simply disappears, it was a pass-through.
- **The seam test.** One concrete adapter means a hypothetical seam; two real variations or a required test boundary justify the seam. Do not add an interface for a single implementation without a boundary or test reason.
- **The interface test.** Callers and tests should cross the same contract. If a test must reach past the interface into internal details, the module is the wrong shape or the test is at the wrong level.
- **The dependency test.** Dependencies point inward. Domain and application code do not learn about WPF, Windows handles, HTTP clients, provider SDKs, or credential storage.
- **The locality test.** A new provider or sensor should add behavior behind an existing contract, not scatter conditionals through hosts and notification rules.

Avoid shallow pass-through abstractions: a wrapper that only forwards every call, a view model that only exposes a service, or a layer that exists to demonstrate a pattern. Name the concrete concept first; extract a shared abstraction after the third real use or a genuine boundary.

Do not create speculative interfaces, assemblies, dependency-injection containers, or domain layers for these principles. The smallest concrete design that keeps the dependency direction and test surface sound is the preferred one.

## Decisions and open questions

The accepted decisions are recorded in the ADRs. Unresolved items require a decision before implementation:

- **Taskbar integration technique (deferred).** [ADR-0003](adr/0003-taskbar-integration-strategy.md) accepts a tray-first initial surface and defers taskbar hosting. The final **Taskbar Readout** remains required, but no technique is selected. Technical selection reopens only with a bounded, evidence-backed hypothesis that demonstrates visible persistence, non-activation, layout safety, normal-user execution, lifecycle recovery, and target-environment verification. Adoption requires a superseding ADR.
- **System metric sources (CPU, RAM, GPU utilization, and GPU memory implemented; temperatures deferred).** [ADR-0004](adr/0004-system-metric-sources.md) decides CPU utilization through `GetSystemTimes` and RAM usage through `GlobalMemoryStatusEx`, including **Availability** and **Freshness** semantics. [ADR-0005](adr/0005-gpu-and-vram-metric-sources.md) accepts a conditional continuation for GPU utilization and dedicated/shared GPU memory through PDH and DXGI for one non-software adapter and one physical node, with explicit unsupported and failure outcomes. The tray-first walking skeleton implements all of these metrics. CPU and GPU temperatures remain deferred candidates; licensing, normal-user access, runtime support, and precise **Metric** semantics must be established before implementation. The deferral from Issue #30 remains current and does not rewrite the historical ADRs.
- **Provider sources (three providers decided).** [ADR-0006](adr/0006-provider-quota-sources.md) accepts Codex through an owned app-server stdio child as the first provider. [ADR-0008](adr/0008-user-supplied-key-enrollment.md) accepts OpenCode Go's documented key-based HTTPS usage endpoint as the second provider. [ADR-0009](adr/0009-claude-code-passive-capture.md) accepts Claude Code's documented passive status-line quota through an explicitly unverified local capture context and manual forwarding helper as the third provider. Antigravity status-line delivery remains a future candidate, not an approved implementation. Provider-owned login and refresh remain with the CLI. Windows-native execution is the only supported provider environment; WSL integration is out of scope.
- **Credential storage and account identity (three authorization contexts decided).** [ADR-0007](adr/0007-account-identity-and-credential-ownership.md) accepts delegated provider-managed login, a local opaque account ID plus an alias that is only a label, a per-account HMAC binding fingerprint, and Windows Credential Manager for explicitly owned secrets. [ADR-0008](adr/0008-user-supplied-key-enrollment.md) accepts key-bound local enrollment for OpenCode Go with a separate protected provider secret, a transient domain-separated key digest as binding material, and remove-plus-enrollment key replacement. [ADR-0009](adr/0009-claude-code-passive-capture.md) accepts unverified local capture enrollment with a random capture generation and context marker, no provider identity claim, and manual remove-and-re-enroll before switching contexts. Raw provider identities, CLI credential files, cookies, tokens, key digests, and machine-scope DPAPI are not accepted. Verified workspace identity, live Claude Code account attribution, and least-privilege live key scope remain unverified until an authorized environment exists.
- **Packaging and updates.** Installer, portable build, startup registration, and update channel.

Do not implement a speculative abstraction for these decisions. Record the decision, then build the smallest concrete implementation that satisfies it.

## Foundation constraints

- Target framework: `net10.0-windows10.0.19041.0`.
- Minimum OS: Windows 10 version 2004 (build 19041).
- UI framework: WPF, per [ADR-0001](adr/0001-windows-desktop-stack.md).
- No runtime dependency on Node.js, Python, or a browser engine.
- The app must remain runnable without administrator rights.
