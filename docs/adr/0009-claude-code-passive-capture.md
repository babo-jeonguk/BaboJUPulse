# ADR-0009: Claude Code passive quota capture and unverified local context

- **Status:** Superseded by [ADR-0023](0023-claude-code-direct-usage-read.md)
- **Date:** 2026-12-02
- **Deciders:** Maintainer
- **Amended by:** [ADR-0013](0013-claude-code-independent-capture-contexts.md) for the single-context scope, [ADR-0018](0018-bundled-claude-code-helper-and-setup-receipt.md) for helper distribution and setup, and [ADR-0020](0020-claude-code-setup-diagnosis.md) for the setup-only read of the user-level `statusLine`

## Context

[ADR-0006](0006-provider-quota-sources.md) names Claude Code as a future passive provider. [Issue #37](https://github.com/babo-jeonguk/BaboJUPulse/issues/37) verified the documented Claude Code status line and found that it can report the 5-hour and weekly subscription quota windows without inference or token extraction. The same research found no documented stable account identity in the payload and no documented source timestamp for the quota values.

This decision implements the explicitly unverified, opt-in, single-local-context approach approved for [Issue #38](https://github.com/babo-jeonguk/BaboJUPulse/issues/38). It is not evidence of verified subscription identity, a live Windows capture, or a backend observation time. Canonical terms are in [GLOSSARY.md](../../GLOSSARY.md).

## Decision

### Passive source, single context

Claude Code is an optional **Provider** whose data arrives passively from the documented `statusLine` command. BaboJUPulse reads only a bounded local handoff produced by a manually installed forwarding helper. It does not start Claude Code, request inference, read credentials or transcripts, inspect or edit Claude settings, execute the user's existing status-line command, or contact a provider endpoint for monitoring.

One **Account** and one local capture context are supported in this slice. The **Account Alias** and the local capture marker are labels and routing metadata. Neither is a verified subscription identity.

### Unverified local-context enrollment

Enrollment creates:

- a new random local account UUID, as with every other **Account**;
- a random per-enrollment **Capture Generation**;
- an opaque random context marker that the forwarding command must present;
- a fixed app-owned capture directory containing a generation marker and a bounded snapshot.

The binding fingerprint is derived from the capture generation and context marker through the existing per-account protected HMAC boundary. The marker is not a secret or an authentication proof. It only routes a helper to the intended enrollment and rejects an old command after removal or re-enrollment.

Enrollment allocates the generation and context marker without touching the filesystem. Shared account binding saves the durable configuration reference first, then asks the provider to create the marker and capture directory. A configuration-save failure therefore cannot orphan an unreferenced marker. A failure or cancellation after the configuration is saved leaves a recoverable reference that removal or restart can retry, and re-enrollment stays blocked until that reference is resolved. Cleanup only deletes the owned generation directory targets and retains unrelated files.

No effective non-secret Claude configuration context is verified. Reading settings or `claude auth status` would inspect another program's live configuration and still would not prove which subscription produced a value, so the manually configured context marker is the only routing check. The marker is independent of the BaboJUPulse process.

Same-context login, organization, plan, or subscription changes are not detectable. The user must stop old Claude Code sessions, remove and re-enroll the account, and then use a new forwarding command before switching accounts or contexts. The app must never adopt a snapshot from a different generation, alias, path, session ID, or current `claude auth status`. Because the selected producer is a local session, ending a session, starting another session, or running `/clear` changes the producer; a changed value from that new producer is ambiguous rather than silently adopted.

### Bounded local handoff

The helper is a small non-WPF console program that shares its parser and snapshot contract with the adapter.

- It reads at most 64 KiB of status-line JSON from stdin.
- It extracts only `rate_limits.five_hour` and `rate_limits.seven_day` `used_percentage` and optional `resets_at`, plus a sanitized bounded CLI version. It also reads the documented `session_id` in memory solely to derive an opaque per-enrollment producer marker. It never stores the raw payload, session identifier, session name, transcript, project path, prompt, credential, token, spend limit, plan, or unknown fields.
- It writes a fixed current-user snapshot with a version, generation, context marker, opaque producer marker, local sequence, last receipt time, value-content receipt time, conflict state, and the two optional windows.
- It captures the local receipt time before waiting for coordination and writes BOM-less UTF-8 through a unique same-directory temporary file and an atomic replace, while holding a bounded cross-process coordination lock shared with removal and the adapter.
- It verifies the generation marker and configured context marker under that lock. A missing, removed, or mismatched marker writes nothing.
- It emits no stdout and performs no network, credential, authentication, or inference operation.
- The opaque producer marker is local routing evidence only. It is not a secret, an authentication proof, verified account identity, or a claim that two sessions share a subscription.

A value of zero is valid. A missing window is unavailable, not zero. An absent `rate_limits` object or two absent windows is a valid receipt that reports no current windows. Malformed percentages, duplicate keys, oversized input, unsupported snapshot versions, and invalid generations fail closed.

### Honest freshness

The status line provides no backend sample timestamp for quota. The adapter therefore records a **Local Receipt** as the conservative value-content time and never presents it as a backend observation time. The observation carries:

- a provider source time only when the provider actually supplied one;
- a local value-content receipt time for a passive source;
- the last successful receipt time separately from the value-content time;
- an explicit time-basis value that presentation uses for wording.

Identical allowlisted content preserves its original value-content time across repeated helper calls, file reads, popup refresh, and app restart. It may advance only the last-receipt time. Changed content advances the value-content time only when local ordering and the conflict policy allow it; it does not claim a newer backend sample.

The existing 30-minute stale age remains a starting value based on value-content age. A missing or malformed snapshot is not a fresh observation and does not erase a retained historical observation. A non-suspending no-data or conflict outcome keeps the retained observation's original age and reports that waiting state honestly.

Disabling the account stops the adapter's refresh but does not stop a helper that the user already installed. The helper continues to write while BaboJUPulse is closed or the account is disabled because the marker is independent of the app process. On re-enable or restart, the adapter reads the latest snapshot and keeps its original value-content and last-receipt times; it does not treat time spent disabled as fresh evidence. Removal deletes the marker, so a still-installed helper becomes a no-op until the user removes the command.

Two sessions in one context can report different cached values. The local receipt time is captured before coordination, so a delayed writer cannot appear newer than a receipt that was already published; stale, equal-time conflicting, and clock-rollback writes are rejected. The opaque producer marker selects the first local producer observed after enrollment. A different producer reporting different content marks the snapshot conflicted and cannot advance the value-content time or replace the selected values, regardless of how much local time has passed. Once conflicted, only a receipt that matches the retained value content clears the conflict; a changed value, a quiet interval, or a repeated different-producer value does not. This avoids both a last-writer-wins freshness claim and an unbounded time window. A selected producer that legitimately changes value while the snapshot is conflicted remains unavailable until it repeats the retained value or the user removes and re-enrolls. The policy does not prove backend order and does not select between two genuinely different subscriptions.

A reported window whose `resets_at` has passed is expired even without a new helper event. It is shown as expired rather than current, and is never replaced by zero. Windows keep independent availability.

### Coexistence and removal

The user installs the forwarding command manually. BaboJUPulse never edits user, project, or managed settings and never restores them automatically. Because Claude Code has one effective `statusLine` object, the user must compose their own wrapper that forwards the same stdin to the helper while preserving their existing stdout and options. A project, managed, or disabled-hook configuration can replace or suppress the command; the app then simply shows waiting or stale data. Git Bash routing is documented where available; it is not claimed as universally verified.

Removal stops refresh, invalidates the generation under the same coordination lock, deletes the owned marker, snapshot, and temporary files, and only then removes protected binding entries and configuration. A helper that still runs cannot recreate a removed snapshot because its marker is gone and its generation never returns. Cleanup failure is explicit and retryable; the configuration keeps the generation reference until cleanup succeeds. Unrelated files are never deleted; a non-empty directory is retained. The user must remove the forwarding command from their own status-line settings.

### Threat model and limits

The snapshot and marker rely on the current Windows user's local profile access controls. They are not a secret, not an authentication proof, and do not protect against same-user malware, debuggers, process injection, administrators, or copied profiles. Local generation isolation prevents accidental old-command and removal races, and the opaque producer marker distinguishes local session writers for ordering. Neither proves which subscription produced a value, and a same-context account switch remains undetectable.

## Alternatives considered

### Automatic settings composition

Rejected. Editing and restoring `statusLine` across user, project, managed, PowerShell, and Git Bash contexts is not proven safe, can destroy the user's existing command, and would bypass the explicit consent boundary.

### Verified account identity from `claude auth status`, config directory, session ID, or alias

Rejected. Those values describe a current local context or label, not the subscription that produced a retained observation. Treating them as identity would silently relabel old data.

### Last-writer-wins passive freshness

Rejected. Two sessions can repeat different cached values; choosing the newest local write and calling it fresh would manufacture confidence. A conflict/unavailable outcome is more honest.

### Named pipe or network listener

Rejected. A one-way bounded file handoff has simpler lifetime, cleanup, and failure behavior. A listener adds ACL, port, concurrency, and discovery surface without improving attribution.

### Documented read-only alternative

None was found. `claude auth status` reports authentication context, not quota. `/usage` and `/status` are interactive surfaces, not a documented scriptable passive read.

## Consequences

### Positive

- The first passive provider reuses the shared provider port, composition seam, refresh coordinator, account lifecycle, and presentation.
- Old helper commands and late writers cannot silently write into a removed or different enrollment.
- Presentation can distinguish a provider source time, a local content receipt, an acquisition fallback, waiting, no windows, expiry, and conflict.
- Existing Codex and OpenCode Go value and cadence behavior is preserved while their unknown source age is labeled honestly.

### Negative

- The local context is explicitly unverified; switching accounts in the same directory remains undetectable.
- Only one local producer is selected per enrollment. A new Claude Code session, a second concurrent session, or a `/clear` that starts a new session is a different producer. If it reports different values, the account becomes unavailable until the retained value is observed again or the user removes and re-enrolls.
- The helper is a separate manually installed executable.
- A management policy or project status line can suppress capture without warning.
- Live Windows status-line invocation remains a separate acceptance gate.

### Risks and limits

- The documented status-line schema can change; the adapter fails closed on unsupported versions and malformed data.
- The helper's local ordering cannot prove backend ordering.
- Same-user access can inspect or tamper with the snapshot.
- The app cannot remove the forwarding command from Claude settings.

## References

- [Issue #37 research handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/37#issuecomment-7337071697), [Issue #38](https://github.com/babo-jeonguk/BaboJUPulse/issues/38), [PR #33](https://github.com/babo-jeonguk/BaboJUPulse/pull/33), and [PR #36](https://github.com/babo-jeonguk/BaboJUPulse/pull/36).
- [Claude Code status line](https://code.claude.com/docs/en/statusline) and [authentication](https://code.claude.com/docs/en/authentication).
- [ADR-0006](0006-provider-quota-sources.md), [ADR-0007](0007-account-identity-and-credential-ownership.md), [ADR-0008](0008-user-supplied-key-enrollment.md), [GLOSSARY](../../GLOSSARY.md), and [Architecture](../architecture/architecture.md).
