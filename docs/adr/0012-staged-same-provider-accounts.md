# ADR-0012: Staged same-provider account enrollment

- **Status:** Accepted
- **Date:** 2026-12-04
- **Deciders:** Maintainer
- **Supersedes:** none
- **Amends:** [ADR-0011](0011-concurrent-provider-accounts.md) stage policy
- **Related:** [ADR-0006](0006-provider-quota-sources.md), [ADR-0007](0007-account-identity-and-credential-ownership.md), [ADR-0008](0008-user-supplied-key-enrollment.md), [ADR-0009](0009-claude-code-passive-capture.md), [ADR-0010](0010-antigravity-passive-capture.md)

## Context

[Issue #54](https://github.com/babo-jeonguk/BaboJUPulse/issues/54) is the first same-provider implementation stage after the version-3 **Account Collection** and account-scoped runtime in [ADR-0011](0011-concurrent-provider-accounts.md). Codex and OpenCode Go have independently selectable local contexts: an existing Windows-native Codex home or a separately supplied OpenCode Go key. Claude Code and Antigravity rely on passive local capture, where separate forwarding contexts and attribution are not yet specified.

The collection schema already accepts repeated Provider identifiers. The remaining singular boundary is policy: the shared enrollment reservation, collection validation, and host provider chooser assume one Account per Provider, and a Codex enrollment could select the same effective home under a different executable or path spelling.

## Decision

### Provider-local enrollment policy

One small shared policy names the Providers that may have multiple Accounts in this stage:

- Codex and OpenCode Go permit multiple local records.
- Claude Code and Antigravity permit one record each, including disabled and cleanup-incomplete records.
- An unknown Provider fails closed as single-account.

The policy applies consistently to the in-process **Enrollment Reservation**, persisted collection validation, add, rebind, restart, and the provider chooser. The version-3 envelope does not encode the stage limit.

The supported total is 32 configured or recoverable Accounts, including pending reservations, disabled records, and cleanup-incomplete records. It is an implementation guard, not a provider entitlement. The existing four-simultaneous-provider-operation bound, per-account cadence, backoff, and manual-refresh limits remain unchanged. The parse bound is larger than 32 so an over-capacity hand-edited file is reported as a read-only collection problem instead of being partially loaded or truncated.

### Exact local identity

Provider enrollment reserves the new local **QuotaAccountId** before the provider read and carries it through binding, activation, failed-enrollment adoption, installation guidance, and recovery. A failure may adopt or clean up only that exact record. It never selects the first or last Account of a Provider, an alias, or a list index.

### Codex contexts

The first Codex Account may use the documented default home when none is selected. Each additional Codex Account requires an explicitly selected existing home; a blank home is rejected once a Codex Account exists. The executable is independent and is not an identity or a way to bypass duplicate-home detection. The effective home is the explicit setting or, for the first Account only, the documented default resolved from the same user-profile inputs present in the sanitized child environment, never the ambient `CODEX_HOME` of the tray process.

Comparison resolves an existing directory through a Windows file handle and its final volume-GUID path with long component names. Symlinks, junctions, drive substitutions, and short-name aliases therefore resolve to the same physical directory or fail closed; spelling alone never proves a distinct context. Windows comparison is case-insensitive. A path whose identity cannot be read fails closed rather than being claimed as distinct from another Account. Existence is required for explicit homes; the default path is normalized even when it does not exist yet so an existing default-home record still participates in collision detection. Synthetic tests exercise the handle path on Windows but do not prove live access-control behavior.

Distinct homes are not proof of distinct subscriptions. The per-account binding remains authoritative, and raw provider identity is never correlated across Accounts. A same-UUID rebind may keep its own context but must not collide with a sibling.

A failed rebind normally restores the previous record and keeps the abandoned protected target for removal to retry. If a sibling acquired the old home after the rebind commit, rollback cannot restore it. The existing Account then stays on the proposed home with the old binding target in its pending cleanup list, and BaboJUPulse attempts to persist it disabled. When that write succeeds a restart does not activate it. When the write also fails, the operation reports incomplete cleanup and the record remains recoverable at the proposed home for the user to rebind or remove. Removal still cleans that Account without changing the sibling.

The directory identity is checked when the Account is enrolled or rebound. A same-user process can replace or repoint a directory after that check and before the Codex child starts; BaboJUPulse does not pin the directory handle across the child launch or defend against a malicious same-user process. Distinct homes are a routing and collision boundary, not a security boundary between Windows users or processes.

### OpenCode Go contexts

Each enrollment receives its own separately supplied key, local UUID, protected secret reference, and binding key. Two keys are never compared, deduplicated, or treated as proof of distinct workspaces. Replacement remains removal of the selected Account followed by explicit new enrollment. A missing or rejected key suspends only its Account.

### Presentation

The existing compact **Tray Popup** and provider chooser are extended, not replaced. Codex and OpenCode Go remain selectable while capacity permits; passive Providers stay listed only until their one Account exists. Duplicate aliases remain legal, and a short local-ID suffix disambiguates rows without exposing provider identity. Every action uses the captured Account identity.

## Alternatives considered

### Enabling every Provider for multiple Accounts at once

Rejected. Passive capture needs independently configured forwarding contexts, safe attribution, and removal semantics before it can claim multiple Accounts.

### Treating a different executable or path spelling as a distinct Codex context

Rejected. The executable is not an identity, and spelling does not prove separate authentication or quota.

### Correlating Codex or OpenCode identity across Accounts

Rejected. It would infer subscriptions and workspace ownership that the provider data does not establish.

## Consequences

### Positive

- Codex and OpenCode Go can monitor more than one Account without another envelope migration.
- Provider-local limits stay explicit and consistent across admission, persistence, restart, and the chooser.
- Exact local identity prevents a failed enrollment from adopting or removing a sibling.

### Negative

- Claude Code and Antigravity remain limited to one Account each.
- The provider chooser and list gain limit text and a duplicate-alias disambiguator.
- A sequence of Codex Accounts still depends on the user selecting genuinely distinct existing homes.

### Risks and limits

- Windows path identity depends on opening the selected directory and reading its final path. A path the OS cannot open or resolve is rejected rather than treated as distinct.
- Live two-home Codex and two-key OpenCode Go reads require separate authorization and are not implied by synthetic tests.
- Multiple Keys may observe the same workspace; BaboJUPulse does not aggregate quotas or claim verified distinct subscriptions.
- A downgrade to a build before this ADR is not transparent: that build rejects repeated Codex or OpenCode Go records and collections above its four-Account limit as Read-Only Recovery. Remove extra Accounts with the current build before downgrading, or follow the recovery guide instead of expecting an automatic rollback.

## References

- [Issue #54](https://github.com/babo-jeonguk/BaboJUPulse/issues/54) and the [Issue #48 research handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/48#issuecomment-7350368111).
- [GLOSSARY.md](../../GLOSSARY.md) for **Account**, **Account Collection**, **QuotaAccountId**, and **Enrollment Reservation**.
- [Architecture](../architecture/architecture.md), [Product scope](../product-scope.md), and [Account collection recovery](../account-recovery.md).
