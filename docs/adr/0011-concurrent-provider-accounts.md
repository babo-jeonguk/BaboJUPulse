# ADR-0011: Concurrent provider accounts and version-3 account collection

- **Status:** Accepted
- **Date:** 2026-12-03
- **Deciders:** Maintainer
- **Supersedes:** none
- **Amended by:** [ADR-0012](0012-staged-same-provider-accounts.md) for the same-provider stage policy
- **Related:** [ADR-0006](0006-provider-quota-sources.md), [ADR-0007](0007-account-identity-and-credential-ownership.md), [ADR-0008](0008-user-supplied-key-enrollment.md), [ADR-0009](0009-claude-code-passive-capture.md), [ADR-0010](0010-antigravity-passive-capture.md)

## Context

[Issue #48](https://github.com/babo-jeonguk/BaboJUPulse/issues/48) established that the four implemented providers and their account-scoped refresh units do not need provider-local changes to support more than one **Account**. The singular boundary is shared: one persisted record, one refresh/publication/retired-read scope, one presentation slot, and one host-level operation gate.

[Issue #50](https://github.com/babo-jeonguk/BaboJUPulse/issues/50) is the first implementation stage. It must support up to one **Account** for each of the four providers concurrently while preserving every existing provider contract, credential target, passive capture generation, and account binding. Same-provider multiple accounts remain a later, separately specified stage. The collection format must not require another envelope migration for that later stage.

## Decision

### Version-3 account collection

Non-secret configuration becomes one versioned **Account Collection**:

```text
version 3
accounts: [ <existing per-account record fields, unchanged> ]
```

The per-account record keeps its local UUID, **Account Alias**, enabled flag, provider settings, binding key identifier, binding fingerprint, protected provider-secret reference, pending cleanup targets, authorization kind, and last verification time. The envelope version owns the format; there is no second per-record version in this stage.

Reading is lazy:

- A missing file is an empty collection.
- A version-3 file is parsed as a collection.
- A version-2 file is read as a one-element collection without regenerating the local UUID, rebinding, re-enrolling, copying credentials, or regenerating passive capture generations.
- The first successful mutation writes version 3. A failed write leaves the previous version intact.
- A version-1 or unsupported version is not silently migrated.

Envelope corruption (invalid JSON, non-object root, unsupported version, non-array `accounts`, duplicate JSON property names, oversized input) fails closed without mutation. Record-level problems are isolated and reported.

### Ownership, corruption, and read-only recovery

A record may be unusable because it is malformed or because its ownership is ambiguous. Duplicate local **QuotaAccountId** values and duplicate provider-local **Capture Generation** values are quarantined together. A quarantined record cannot authorize a provider read, credential cleanup, or capture cleanup.

For this stage, any invalid, duplicate, conflicting, or unidentifiable record makes the whole collection **Read-Only Recovery**. Valid records may be displayed only as unavailable recovery items; the collection is not rewritten, raw unknown fields are not exposed or repaired, and no unnamed target is deleted. Recovery is non-destructive: the user follows [Account collection recovery](../account-recovery.md) to preserve the file and correct only the offending record. A later stage may isolate valid records from an invalid sibling; this stage does not claim that safety.

Bounds are implementation guards, not provider or product entitlements: at most four configured or reserved provider slots in this release, with a larger parse bound so an unexpected legacy or hand-edited file fails read-only rather than partially loading. Input size is bounded before parsing.

### Account-scoped mutation

Every lifecycle command names an explicit **QuotaAccountId**. The collection store serializes read-modify-write in-process and uses a narrow cross-process file lease on the configuration path. Mutations check the expected account identity and provider reservation under that lease. A provider enrollment or identity read is never performed while the collection write gate is held.

Writes use a same-directory temporary file, flush, re-read validation, and an atomic replace. A precommit failure keeps the old committed file. A commit that succeeds but cannot set optional file attributes is still reported from the durable content, not as a failed write. Only temporary files with the store's own filename prefix are removed.

A failed new enrollment removes only its own reserved record and protected entries. A failed removal keeps its own record and pending cleanup references. Whole-collection rollback is not a substitute for account-local rollback.

### Per-account runtime

One `AccountRuntime` exists per **QuotaAccountId**, reusing the existing account-scoped coordinator, state store, publication gate, retired-read ownership, and provider composition seam. Each runtime owns its lifecycle gate, refresh policy, availability/freshness, backoff, suspension, cancellation, and publication generation. One slow or non-cooperative account cannot block another account or system metric sampling.

The aggregate bound of owned provider operations is four simultaneous operations, including enrollment validation, regular reads, and retired reads that have not actually completed. An operation releases its slot only on actual completion. This release needs no general scheduler or provider framework.

### Application ownership, shutdown, and recovery

The application takes one exclusive owner for the current user's **Account Collection** before it reads or activates any Account or permits a protected-state mutation. The owner is a same-directory file handle opened without sharing, held for the application lifetime and scoped by the user's local application data boundary, so it also covers separate Windows sessions for the same user. A second instance fails closed with an explicit message and does not start a second Account runtime. The short collection write lease remains separate and is never held across provider I/O.

The operating system closes the owner handle on normal or abnormal process termination. A leftover owner file is a path, not a lock, so it does not create a stale permanent lockout. Ownership assumes a local filesystem that honors OS file-sharing semantics; a network or otherwise non-cooperating filesystem is unsupported.

Collection updates and rollbacks carry the expected protected ownership of the record the caller inspected. A stale update, rename, removal, or rollback returns a conflict instead of overwriting a newer binding or deleting another Account's record. Removal verifies the named provider-local generation and every owned protected target before it deletes the durable record. Local and protected cleanup is deliberately non-cancelable so an interrupted operation cannot leave half-cleaned references without a recovery path. If cleanup fails or is interrupted before verification, the recoverable, non-active record and its retry references are retained. A cancellation observed only at the final durable commit after verified cleanup is reconciled without the canceled token, but it is not reported as success. Repeated removal is idempotent.

Shutdown closes admission for new Account operations before teardown, stops active runtimes within the bounded grace, and keeps ownership of a non-cooperative read, its operation lease, and collection ownership until the work actually completes or the process terminates. Late lease and lifecycle-gate releases are safe after a timed-out stop; they are not evidence that the read completed.

### Stage policy

This release enforces one **Account** per **Provider**, including disabled and cleanup-incomplete records, through a shared enrollment reservation. A same-provider add is rejected rather than merged. The schema accepts more records, so the later same-provider stage does not need another envelope migration. There is no 32-account product promise in this stage.

The Tray Popup presents an **Account Collection** list with provider, alias, and independent state. Selection uses the local **QuotaAccountId**, never the alias or list index. The existing detail view renders the selected account. Add, rename, enable/disable, manual refresh, supported rebind, and removal target that identity. Replacement-key and passive re-enrollment remain remove-plus-new-enrollment. There is no main window, dashboard, taskbar quota, or broader settings surface.

## Alternatives considered

### Provider-specific collection files

Rejected. It would multiply migration and ownership boundaries and violate the provider-neutral shared account lifecycle.

### Rewriting the version-2 file on startup

Rejected. Lazy migration keeps the recoverable old file until a real mutation and avoids a startup write that can fail or destroy a healthy record.

### Silently repairing or dropping invalid records

Rejected. Without proven ownership, repair can delete another account's credential or capture state. This stage fails closed for the affected scope.

### One global operation gate for every account

Rejected. It lets one slow provider block unrelated account mutations, which the issue explicitly forbids.

### Same-provider enrollment in the first stage

Rejected for this change. Provider context collision and separate-login semantics need their own specification. The collection and UI are designed for the later stage.

## Consequences

### Positive

- Four providers can monitor concurrently without changing provider adapters.
- Existing version-2 accounts migrate without re-enrollment.
- Corrupt or ambiguous ownership is explicit and non-destructive.
- Account mutations and late publications are isolated by `QuotaAccountId`.
- The collection format supports the later same-provider stage without another migration.

### Negative

- The first release permits only one account per provider.
- A collection with one unreadable record is read-only until the user recovers it.
- The UI gains a compact account list, but not broader account ordering or settings.

### Risks and limits

- Cross-process exclusion relies on same-directory owner and write-lease files plus OS file-sharing behavior; a filesystem that does not honor those semantics is unsupported. Process-level acceptance on Windows remains unverified until it is run on a suitable Windows environment.
- A non-cooperative synchronous read can outlive the bounded shutdown grace. The process then retains the read, its lease, and collection ownership until completion, or the operating system releases them on process termination. The timeout is not a completion claim.
- Windows runtime acceptance remains a separate, explicit gate. Synthetic tests do not prove live provider, DPI, accessibility, or cross-process owner behavior.
- Same-provider context collision, separate login semantics, and duplicate subscription attribution remain deferred.

## References

- [Issue #48 research handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/48#issuecomment-7350368111) and [Issue #50](https://github.com/babo-jeonguk/BaboJUPulse/issues/50).
- [GLOSSARY.md](../../GLOSSARY.md) for **Account Collection**, **QuotaAccountId**, **Enrollment Reservation**, and **Read-Only Recovery**.
- [Architecture](../architecture/architecture.md) and [Product scope](../product-scope.md).
