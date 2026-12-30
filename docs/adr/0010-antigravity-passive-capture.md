# ADR-0010: Antigravity passive capture and account-scoped local context

- **Status:** Superseded by [ADR-0029](0029-remove-antigravity-passive-capture.md)
- **Date:** 2026-12-02
- **Deciders:** Maintainer
- **Superseded in part by:** [ADR-0016](0016-antigravity-manual-quota-refresh.md) for the active-source deferral and the new-enrollment default only.

## Context

[ADR-0006](0006-provider-quota-sources.md) names Antigravity as a future provider. [Issue #42](https://github.com/babo-jeonguk/BaboJUPulse/issues/42) verified the official Antigravity CLI status-line surface and found that it reports dynamic quota buckets, a documented account email, an optional plan tier, and absolute reset times, but no backend sample timestamp and no documented stable subscription, workspace, or organization identity. It also found no supported automatic polling surface: the active `agy usage` command exists, but each run refreshes from the backend and its automatic polling is not supported.

This decision implements the explicitly unverified, opt-in local context requested by [Issue #44](https://github.com/babo-jeonguk/BaboJUPulse/issues/44). It is not evidence of verified subscription identity, a live Windows capture, or a backend observation time. Canonical terms are in [GLOSSARY.md](../../GLOSSARY.md).

## Decision

### Passive source, one local context

Antigravity is an optional **Provider** whose data arrives passively from the documented status-line command. BaboJUPulse reads only a bounded local handoff produced by a manually installed forwarding helper. It does not start Antigravity, request inference, read credentials or transcripts, inspect or edit Antigravity settings, execute an existing status-line command, or contact a provider endpoint for monitoring. The active `agy usage`/`agy -p "/usage"` source is deferred because it has no documented stable schema, no documented account identity, and no supported automatic polling policy.

One **Account** and one **Passive Capture Context** are supported in this slice. The **Account Alias** is a label. The documented email is used only to derive an enrollment-scoped **Local Identity Comparison Marker**; it is not a verified subscription identity.

### Enrollment and explicit identity confirmation

Enrollment requires an explicit account alias, informed consent, and a local confirmation of the intended account email. The email is transient input. BaboJUPulse normalizes it in memory, derives a keyed comparison marker, and never persists or logs the raw value.

Enrollment creates:

- a new random local account UUID, as with every other **Account**;
- a random per-enrollment **Capture Generation**;
- an opaque random context marker that the forwarding command must present;
- a random per-enrollment comparison salt and the expected **Local Identity Comparison Marker** derived from the confirmed email;
- a fixed app-owned capture directory containing a generation marker and a bounded snapshot.

The marker is a keyed comparison value, not a credential, a verified identity, or an authentication proof. Only the salt and opaque marker reach non-secret configuration and the app-owned marker file. The helper uses them to compare the documented email locally. It does not read Windows Credential Manager, the existing per-account binding key, provider credentials, auth files, or tokens, so helper credential scope is not expanded.

The first accepted receipt must match the confirmed marker. A different marker fails closed as `AccountMismatch` and must not publish, replace, or rebind the account. A missing email fails closed as `IdentityUnavailable`. A same-email organization, project, subscription, or plan change cannot be reliably detected; the optional plan tier is a display label, not identity.

The binding fingerprint is derived from the capture generation and context marker through the existing per-account protected HMAC boundary. The email comparison marker does not change the binding fingerprint and is never treated as a reason to rebind. To switch accounts, the user stops old sessions, removes the account, and enrolls again with the intended email and a new forwarding command.

### Bounded local handoff

The helper is a small non-WPF console program that shares its parser and snapshot contract with the adapter.

- It reads at most 64 KiB of status-line JSON from stdin and accepts only UTF-8.
- It extracts only the documented `email` transiently, the opaque `quota` bucket map, the optional `plan_tier`, a sanitized bounded CLI version, and the documented `conversation_id`/`session_id` in memory solely to derive an opaque **Local Producer Marker**. It never stores the raw email, raw conversation identifier, path, prompt, transcript, credential, token, cost, context window, or unknown fields.
- It writes a fixed current-user snapshot with a version, generation, context marker, identity state, opaque producer marker, local sequence, last receipt time, value-content receipt time, conflict state, optional plan label, and zero or more opaque bucket windows.
- It captures the local receipt time before waiting for coordination and writes BOM-less UTF-8 through a unique same-directory temporary file and an atomic replace, while holding a bounded cross-process coordination lock shared with removal and the adapter.
- It verifies the generation marker and configured context marker, and compares the documented email with the stored expected marker, under that lock. A missing, removed, or mismatched marker writes nothing that could be adopted as another context.
- It emits no stdout and performs no network, credential, authentication, inference, settings, or arbitrary-command operation.

### Quota mapping and validation

The `quota` field is an object keyed by opaque, provider-defined bucket IDs. The bucket ID is displayed as the label; no model group, duration, five-hour, weekly, Gemini, Claude, or GPT meaning is inferred.

- `remaining_fraction` must be a number in `[0, 1]` and maps to a remaining-percentage window. Zero is valid.
- `remaining_amount` has no documented unit. An amount-only bucket is unavailable and is not converted to a percentage or treated as credits. A bucket that supplies both fields is contradictory and malformed.
- `reset_time` is used only when it is a valid absolute timestamp. Invalid or missing reset time stays unavailable. `reset_in_seconds` is ignored; it never synthesizes or extends a reset.
- `disabled: true` makes the bucket unavailable. A non-boolean `disabled` is malformed.
- A missing, `null`, or empty `quota` object is a valid receipt with no current windows, not zero.
- A bucket with neither fraction nor amount is unavailable, not zero.
- A bounded optional `plan_tier` is displayed as a label when valid; it is not identity.
- Duplicate properties, oversized input, invalid encoding, non-object roots, too many buckets, invalid bucket IDs, out-of-range fractions, and contradictory amount/fraction fields fail closed.

### Producer identity and ambiguity

The documented email marker is account-scoped and is always required for adoption. The documented conversation/session identifier is optional and is hashed into an enrollment-scoped **Local Producer Marker** only to distinguish local conversation writers for ordering and ambiguity. It is not an account identity and is never persisted raw. Ordinary conversation rollover is not an account change.

The snapshot policy reuses the passive ordering rules proven by the Claude Code implementation, with an account-scoped identity guard:

- The **Local Receipt** is captured before coordination so a delayed writer cannot appear newer than a receipt that was already published.
- Identical allowlisted quota content preserves its original **Value-Content Receipt** time across repeated helper calls, file reads, popup refresh, app restart, and time spent disabled. It may advance only the **Local Receipt** time.
- Changed content advances the value-content time only when the receipt is strictly newer and comes from the currently selected producer. A delayed or equal-time conflicting write is rejected.
- Changed content from a different producer, or from an unknown producer while one is already selected, is recorded as an explicit ambiguity. It cannot advance the value-content time or replace the selected value.
- A receipt whose content matches the retained value clears the ambiguity and may hand producer selection to the writer that reported the matching value. A changed value does not clear ambiguity.
- A first valid value is adopted even when no producer is known. A subsequent changed value with no producer identity is ambiguous because concurrent local writers cannot be distinguished.
- A valid empty receipt is accepted value content, not a never-adopted observation. A later nonempty receipt from a different or unknown producer is ambiguous and cannot advance the value-content time or replace the retained empty value. Empty-to-nonempty from the selected producer remains a legitimate changed value.
- A matching empty receipt may hand producer selection to another writer before that writer reports changed content. This is the documented matching-content handoff, but an empty retained value proves no backend observation, so the handoff remains a conservative local-source limitation rather than freshness evidence.
- A missing, malformed, or unsupported snapshot is not a fresh observation and does not erase a retained historical observation.
- A reported reset whose absolute time has passed is expired even without a new helper event. It is shown as expired, never replaced by zero. Windows keep independent availability.

Alternating cached content A/B/A from concurrent sessions therefore does not repeatedly advance value age or silently become current: B is ambiguous while A is retained, and a later A clears the ambiguity without creating a new value time. A legitimate change from the selected producer remains representable. A normal conversation rollover can safely hand off when the new producer first reports the same retained value.

The snapshot version 2 record makes content acceptance explicit, so a previously accepted empty value is distinct from an identity-failure placeholder that never adopted content. A version-1 record is migrated only when adoption is provable from nonempty windows, a matched identity state, or a retained producer marker. A version-1 identity-failure record with no windows and no producer marker is ambiguous: it could be a placeholder or an accepted empty value followed by an identity failure. It is reported as unsupported and is not overwritten or guessed; the user removes and re-enrolls. The policy does not prove backend sample order, does not assume monotonic remaining quota, and does not use a quiet window or last-writer-wins freshness.

### Honest freshness

The status line provides no backend sample timestamp. The adapter records the **Local Receipt** and **Value-Content Receipt** and never presents either as a backend observation time. The observation carries an explicit local-content-receipt time basis. The existing 30-minute stale age remains a starting value based on value-content age.

A different email is `AccountMismatch` and suspends the account without rebinding. A missing email is `IdentityUnavailable`, which is distinct from `NotAvailable` (absent quota) and `AccountMismatch`, and does not erase retained values. A conflict is explicit and does not become current merely because time passed.

### Coexistence and removal

The user installs the forwarding command manually. BaboJUPulse never edits user, project, or managed settings and never restores them automatically. The documented configuration is one `statusLine` command run through `cmd /c` on Windows. `stack_with_default: true` keeps the built-in line; the helper emits no stdout so user-authored composition can preserve existing output. The app never reads, executes, composes, or restores the user's existing command.

Removal stops refresh, invalidates the generation under the same coordination lock, deletes the owned marker, snapshot, and temporary files, and only then removes protected binding entries and configuration. A helper that still runs cannot recreate removed state because its marker is gone and its generation never returns. Cleanup failure is explicit and retryable; the configuration keeps the generation reference until owned cleanup succeeds. If no usable generation remains in the configuration, removal reports cleanup incomplete when an app-owned generation directory may still exist rather than deleting an unrelated directory or claiming success. Unrelated files are never deleted. The user removes the forwarding command from their own settings.

### Threat model and limits

The snapshot, marker, salt, and comparison marker rely on the current Windows user's local profile access controls. They are not credentials, not authentication proofs, and do not protect against same-user malware, debuggers, process injection, administrators, or copied profiles. Local generation isolation prevents accidental old-command and removal races, and the opaque producer marker distinguishes local conversation writers. Neither proves which subscription produced a value. A same-email organization, project, license, or plan switch remains undetectable. The keyed comparison material is only a local equality check and does not expand helper access to provider credentials or the existing protected binding key.

## Alternatives considered

### Silently binding to the first receipt

Rejected. The documented email is available before quota, but a first arbitrary receipt could come from an unintended account. Explicit intended-email confirmation and a keyed comparison fail closed instead of silently creating an account context.

### Verified subscription identity from the email or plan tier

Rejected. Email is account email, not subscription, workspace, organization, or project identity. The plan tier is an optional label. Treating either as verified identity would claim evidence the provider does not supply.

### Conversation-scoped single-producer lock

Rejected as the account rule. A conversation is not an account, and normal rollover must not require re-enrollment. The conversation identifier is used only as an opaque local producer marker for ordering and ambiguity; matching content allows a safe handoff.

### Last-writer-wins freshness

Rejected. Concurrent sessions can repeat different cached values. Choosing the newest local write and calling it fresh would manufacture confidence.

### Active `agy usage` polling

Deferred. The command exists, but its structured schema is not documented, it has no documented account identity, each run refreshes from the backend, and automatic polling is not supported. It is not part of this passive slice. [ADR-0016](0016-antigravity-manual-quota-refresh.md) later supersedes this deferral only for a bounded manual-only source; automatic polling remains deferred, and this ADR remains the legacy passive record.

### Automatic settings composition

Rejected. Editing and restoring `statusLine` across user, project, managed, and shell contexts is not proven safe, can destroy the user's existing command, and would bypass the explicit consent boundary.

## Consequences

### Positive

- The fourth provider reuses the shared provider port, composition seam, refresh coordinator, account lifecycle, and presentation.
- The helper compares a keyed email marker instead of storing raw email or conversation identifiers.
- Missing identity, absent quota, wrong identity, conflict, and expiry are distinguishable.
- Old helper commands and late writers cannot write into a removed or different enrollment.
- Ordinary conversation rollover does not require account re-enrollment.

### Negative

- The local context is explicitly unverified; a same-email subscription, organization, or project switch remains undetectable.
- The user must confirm the intended email and install a separate manually published helper.
- A different email suspends the account until the user removes and re-enrolls.
- Concurrent same-email sessions with genuinely different cached values remain ambiguous until a matching value is observed.
- A management policy or session override can suppress capture without warning.
- Live Windows status-line invocation remains a separate acceptance gate.

### Risks and limits

- The documented status-line schema can change; the adapter fails closed on unsupported versions and malformed data.
- Local ordering cannot prove backend ordering.
- Same-user access can inspect or tamper with the snapshot and comparison material.
- The app cannot remove the forwarding command from Antigravity settings.

## References

- [Issue #42 research handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/42#issuecomment-7343945865), [Issue #44](https://github.com/babo-jeonguk/BaboJUPulse/issues/44), and [PR #41](https://github.com/babo-jeonguk/BaboJUPulse/pull/41).
- [Antigravity status line customization](https://antigravity.google/docs/cli/statusline/), [/usage](https://antigravity.google/docs/cli/commands/usage), and [CLI AI credits](https://antigravity.google/docs/cli/credits/).
- [ADR-0006](0006-provider-quota-sources.md), [ADR-0007](0007-account-identity-and-credential-ownership.md), [ADR-0009](0009-claude-code-passive-capture.md), [GLOSSARY](../../GLOSSARY.md), and [Architecture](../architecture/architecture.md).
