# ADR-0008: User-supplied key enrollment and OpenCode Go quota

- **Status:** Accepted
- **Date:** 2026-12-01
- **Deciders:** Maintainer
- **Superseded in part by:** [ADR-0025](0025-opencode-go-exact-usage.md): a read asks the OpenCode Console first.

## Context

[ADR-0007](0007-account-identity-and-credential-ownership.md) accepted delegated provider login plus a keyed local binding for the first Codex provider. [Issue #34](https://github.com/babo-jeonguk/BaboJUPulse/issues/34) established that OpenCode Go exposes a documented read-only usage endpoint but no stable subscription or workspace identity in that response. The endpoint also does not return a plan tier or banked resets. The least-privilege key scope that actually works for the Go usage endpoint was not established by an authorized live read.

[Issue #35](https://github.com/babo-jeonguk/BaboJUPulse/issues/35) implements OpenCode Go as the second production **Provider**. This decision extends the account and credential boundary for a **User-Supplied Key** without turning BaboJUPulse into a credential broker or a general provider framework. Canonical terms are in [GLOSSARY.md](../../GLOSSARY.md).

## Decision

### Key-bound local enrollment

OpenCode Go enrollment is bound to the key the user supplies, not to a verified workspace identity.

- The local account UUID remains the only local identity. It is opaque, randomly generated, and never derived from the key, key prefix, workspace label, or provider response.
- The **Account Alias** is a user-confirmed display label. The UI states that it is not verified workspace identity.
- Two keys, even for the same workspace, are separate enrollments. No cross-key identity, deduplication, plan tier, reset grant, or workspace ownership is inferred.
- The usage response has no source timestamp, so acquisition time is recorded as both the source and receipt time.

### Protected provider secret

- The key is stored in a Windows Credential Manager `CRED_TYPE_GENERIC` entry, current Windows user, `CRED_PERSIST_LOCAL_MACHINE`, under a namespaced target distinct from the binding HMAC key.
- Non-secret configuration stores only an optional opaque `ProviderSecretKeyId`. Configuration remains version 2; the field is additive so existing Codex records load unchanged. A `UserSuppliedKey` record without a valid provider-secret reference is rejected and needs explicit re-enrollment.
- A provider-owned masked local dialog collects the key with explicit consent naming the destination and purpose. The key is not requested in chat, copied from CLI credentials, read from the environment or command line, or placed in the clipboard by the application.
- The raw key and any digest stay out of shared settings, serialized enrollment data, UI state, logs, telemetry, and public evidence. Mutable byte buffers are zeroed after use. A managed `Authorization` header string and the WPF password string cannot be reliably zeroed; that lifetime is documented rather than claimed to be erased.
- The adapter does not retain the key for its activation lifetime. It reads the protected entry through a narrow per-request reader, recomputes the digest, verifies the binding, sends the GET, and zeroes the buffer afterward. A deletion or replacement while monitoring remains active is therefore detected on the next read without restarting the process.

### Binding material and change detection

OpenCode Go computes a provider-local, domain-separated SHA-256 digest of the key bytes. The digest is transient binding material for the existing per-account HMAC fingerprint. It is never persisted, logged, displayed, used as the account identifier, or used as a lookup key.

Before every usage GET, the adapter recomputes the digest and checks it with the existing keyed verifier. A missing protected key fails closed as binding unavailable; a changed key fails closed as account mismatch. Neither case sends the request. This detects local credential replacement when the saved account is loaded or activated. It does not prove provider-side workspace identity.

### Enrollment, replacement, and removal

- Enrollment first writes the non-secret configuration with opaque protected-entry references, then writes the binding key and provider secret, then activates. Configuration-first order means a partial protected-entry write always has a record that removal can retry; no raw secret is written before the non-secret record. A failed write or activation deletes the protected entries and clears or restores configuration; it never reports success while cleanup is incomplete.
- Protected-entry deletion and configuration rollback are not silent best-effort operations. A failed cleanup retains the account configuration and records any remaining opaque protected-entry targets so a later removal retries them; removal does not report success while a recorded entry remains. A cancellation whose cleanup also fails raises an explicit cleanup exception instead of being reported as a clean cancellation.
- Rebind with the same local account UUID is rejected for `UserSuppliedKey`. Key replacement is explicit removal followed by a new enrollment with a new local account UUID, new binding key, new provider secret reference, and no carried-over observations.
- A rebind records the previous binding target as pending cleanup before activation. A later removal retries every pending opaque target and does not report success while one remains.
- The shared account lifecycle treats the persisted configuration as authoritative for protected-entry references. After a failed enrollment or rebind, the runtime adopts the recoverable configuration instead of continuing with no account or an older binding. Enrollment, rebind, settings changes, and removal reconcile against that record first; re-enrollment cannot replace a readable recoverable record while it exists, and removal uses its current targets. An unreadable record cannot name its protected entries, so explicit re-enrollment may replace it, removal deletes the record from the best available state, and rebind fails closed. A process restart loads the same readable record.
- Removal first stops and invalidates the account, waits within a bounded grace for the owned read, deletes both protected entries, then removes configuration. A non-cooperative read defers removal and a failed partial cleanup is explicit and retryable rather than reported as success.
- A retired read is retained until its completion. Under the single-account scope, enrollment, rebind validation, and replacement activation wait for owned reads to finish. The Codex rebind validation read uses the same gate.

### Request contract

Only `GET https://opencode.ai/inference/go/v1/usage` is sent, with a per-request `Authorization: Bearer <key>`. The transport uses the BCL HTTP stack with normal certificate validation, no redirect following, no cookies, no proxy, no default credentials, no insecure TLS override, and no request logging. Connect, read, and response size are bounded; the initial response bound is 64 KiB. Cancellation and owned resource cleanup are explicit.

The adapter does not call an inference, model-list, export, local experimental, or permission-probing endpoint.

### Quota mapping and failures

The response has up to three consumed-percentage meters: `rolling`, `weekly`, and `monthly`.

- Percentages are whole numbers from 0 to 100. Zero is valid; missing meters are unavailable; a present malformed meter or no usable meter fails as malformed.
- Reset timestamps map when valid. An invalid reset time is omitted without discarding an otherwise valid meter.
- Durations are five hours for rolling, seven days for weekly, and unavailable for monthly because the paid period has no fixed documented duration.
- The meter status is ignored for arithmetic: `rate-limited` is quota exhaustion, not HTTP 429. No plan, banked reset, or reset grant is invented.
- `401` maps to auth required, `403` to permission/entitlement denied, `408`/`429`/`5xx`/network/timeout to transient, redirects and unusable endpoint responses to unsupported, and invalid JSON or schema to malformed. A valid `Retry-After` is honored; the adapter does not retry earlier than it allows. A delay longer than 24 hours is an explicit deferred/suspended state instead of a silently shortened retry or an out-of-range timer.

Existing refresh cadence, manual minimum age, stale retention, jitter, and capped transient backoff are reused. No scheduler or provider framework is introduced.

### Least privilege and limits

The user should use the narrowest key the Console permits, preferring a restricted key with `Usage: Read` where their role allows it. The application never grants, infers, probes, creates, rotates, or revokes permissions or keys. It does not claim that `Usage: Read` alone works for the Go endpoint until an authorized live read proves it. If the available key requires broader permission, that is a user and provider policy decision, and `403` remains an explicit failure rather than a reason to escalate.

To revoke access, the user must delete or revoke the key in OpenCode Console (personal keys under Account, service-account keys under Settings › Service accounts), then replace or remove the local account. Removing the local account does not revoke provider-side access, and the application says so in the local flow.

Credential Manager and the local configuration protect against another local user, offline disk access, ordinary backup inspection, and casual disclosure. They do not protect against same-user malware, debuggers, process injection, administrators, or copied profiles.

## Alternatives considered

### Verified subscription or workspace identity

Rejected for this slice. The permitted usage read has no stable identity field, and broader model-list or export scopes are not justified for monitoring. Inventing an identity or equating key possession with workspace identity was rejected.

### Same-UUID key rebind

Rejected. Without a provider identity, reusing the local UUID across a different key would transfer local history and observations to a credential that was never verified. Replacement is remove-plus-enrollment.

### Persisting the key digest

Rejected. The digest is binding material only. Persisting or displaying it adds no verified identity and increases credential-derived data at rest.

### Configuration version 3

Rejected. An optional additive field keeps version 2 Codex records compatible without a migration that could reject saved accounts.

### Broadening key permissions or probing endpoints

Rejected. The application maps `403` and stops. It does not call inference or another endpoint to discover scope.

## Consequences

### Positive

- A second provider exercises the existing provider port, composition seam, refresh coordinator, and shared presentation without provider branching.
- A changed or missing local key fails before a request, and removal/replacement cannot silently mix account observations.
- Existing Codex configuration, behavior, and delegated-login boundary remain intact.

### Negative

- The alias cannot be presented as verified workspace identity.
- The plan tier, banked resets, and source observation time are unavailable from this endpoint.
- The user must explicitly remove and re-enroll to replace a key.
- Key replacement while an owned read is non-cooperative is deferred rather than forced.

### Risks and limits

- A provider can change the usage schema or key permission behavior; the adapter fails closed instead of guessing.
- A key that is valid locally but revoked or uncovered remotely appears as `401` or `403`, not as a local binding failure.
- The exact least-privilege key scope and a live Windows read remain unverified until an authorized environment and key are available.
- The single-account scope means Codex and OpenCode Go cannot be monitored concurrently in this slice.

## References

- [Issue #35](https://github.com/babo-jeonguk/BaboJUPulse/issues/35) and [research handoff on Issue #34](https://github.com/babo-jeonguk/BaboJUPulse/issues/34#issuecomment-7309704169).
- [OpenCode Go usage](https://opencode.ai/docs/console/go/), [Console API keys and permissions](https://opencode.ai/docs/console/api/), and [usage export](https://opencode.ai/docs/console/api/usage-export/).
- [ADR-0006](0006-provider-quota-sources.md), [ADR-0007](0007-account-identity-and-credential-ownership.md), [GLOSSARY](../../GLOSSARY.md), and [Architecture](../architecture/architecture.md).
- Microsoft: [`CredWrite`](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-credwritew), [`CredRead`](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-credreadw), and [`CredDelete`](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-creddeletew).
