# ADR-0013: Independent Claude Code passive capture contexts

- **Status:** Accepted; superseded in part by [ADR-0023](0023-claude-code-direct-usage-read.md) for everything about capture. One Account per distinct configuration directory and the single Antigravity Account stay.
- **Date:** 2026-12-04
- **Deciders:** Maintainer
- **Amends:** [ADR-0009](0009-claude-code-passive-capture.md) single-context scope and [ADR-0012](0012-staged-same-provider-accounts.md) stage policy
- **Amended by:** [ADR-0020](0020-claude-code-setup-diagnosis.md) for the setup-only read of the user-level `statusLine` in the declared folder
- **Related:** [ADR-0006](0006-provider-quota-sources.md), [ADR-0007](0007-account-identity-and-credential-ownership.md), [ADR-0010](0010-antigravity-passive-capture.md), [ADR-0011](0011-concurrent-provider-accounts.md)

## Context

[Issue #57](https://github.com/babo-jeonguk/BaboJUPulse/issues/57) found that Anthropic documents multiple simultaneous Claude Code logins by giving each account its own `CLAUDE_CONFIG_DIR`. Each directory has its own settings, session history, and claude.ai login or API key, so a user can install a different status-line forwarding command in each directory. The status-line payload still contains no account, subscription, organization, workspace, or configuration-directory identity, and no backend quota timestamp.

The research also found that Antigravity documents one `statusLine` command in one fixed settings file and one unified local sign-in shared by the App, CLI, IDE, and SDK. It has no documented per-account profile or configuration-directory selector, and changing the Google Cloud project requires logout and login. Its documented email is an account email, not a verified subscription, workspace, organization, or project identity. [Issue #58](https://github.com/babo-jeonguk/BaboJUPulse/issues/58) therefore implements Claude Code multi-account support first and retains one Antigravity Account.

This decision extends the existing version-3 **Account Collection**, shared enrollment reservation, account-scoped runtime, and passive capture generation/marker/lock. It does not introduce a new provider framework or change provider authorization models.

## Decision

### Stage policy

- `claude-code` may have multiple **Accounts**, including disabled and cleanup-incomplete records.
- `antigravity` remains one **Account**.
- Codex and OpenCode Go behavior is unchanged.
- The 32 configured or recoverable Account total, four owned provider-operation bound, FIFO admission/commit transition, expected-state updates, exclusive application owner, and shutdown drain are unchanged.
- The version-3 envelope is unchanged. The new setting is a non-secret provider-local value in the existing per-account record.

The documented Antigravity local sign-in and settings model does not establish independent concurrent account contexts. That is the reason for retaining one Account, not a claim that multi-account Antigravity is universally impossible. A future documented per-account profile and stable workspace identity would need a new ADR.

### Declared local context

A Claude Code **Account** carries one non-secret `claudeConfigDir` setting: the existing absolute configuration directory the user intends that enrollment to receive commands from. The directory is a user declaration and collision guard, not verified subscription identity. Enrollment does not read the directory contents, settings, credentials, or authentication state, and does not edit or restore anything.

- A new enrollment must explicitly name an existing directory. The dialog may offer a default only as a value the user confirms.
- Additional Accounts must name distinct existing directories.
- A legacy record created before this stage has no directory setting. It remains usable as the sole Claude Code Account with its original generation and observations intact. Adding a second Claude Code Account requires explicit removal and re-enrollment of the legacy record; there is no inferred default directory, automatic migration, or remapping of existing observations.
- A missing directory never erases or recreates a record. The record stays recoverable and can be removed.

### Normalized identity

The directory identity reuses the Windows handle and final volume-GUID path primitive introduced for Codex. Case differences, trailing separators, junction or symbolic links, drive substitution, and supported short-name aliases that resolve to the same physical directory are the same context; an identity that cannot be resolved fails closed. Windows comparison is case-insensitive. Non-Windows development tests use the managed link-resolution fallback. Spelling alone never proves a distinct context.

Context checks run at admission, again inside the collection write lease for add/update and rollback recovery, and before restart or re-enable activation. A duplicate or unresolvable context is an account-local failure: the collection is not rewritten and the record is retained for named removal. This is distinct from **Read-Only Recovery**, which remains collection-wide for malformed, duplicate, or ambiguous persisted ownership such as duplicate account IDs or capture generations.

### Capture generations and commands

Each enrolled context keeps its own random **Capture Generation**, context marker, generation directory, marker, snapshot, lock, and binding. Each enrollment shows its own manual forwarding command. The helper still writes only its named generation and accepts only a matching marker. An old command is a no-op after removal or re-enrollment. The passive producer policy, freshness and value-content receipt semantics, source-time uncertainty, helper stdout silence, timeout behavior, independent account state, and late-publication protection are unchanged. There is no active polling, inference, login, settings edit, credential read, wrapper fan-out, or automatic routing by session or email. Passive rebind remains unsupported; a context change requires stopping old sessions, removal, and explicit new enrollment.

### Attribution limits

Distinct directories are local routing contexts, not proof of distinct subscriptions. The app cannot verify which directory produced a snapshot. A user can copy a valid command into another directory, broadcast one payload to several helpers, or use shared environment credentials or a keyless Console login that is stored outside the configuration directory. Project-local, shared-project, or managed `statusLine` settings can replace or suppress the user command. A same-directory login, organization, plan, or subscription change is not reliably detectable. The app shows waiting, stale, conflict, or account-local context failure instead of claiming attribution. This decision does not require undocumented inheritance of `CLAUDE_CONFIG_DIR` in the status-line child process.

### Named cleanup and recovery

Removal is Account-local. A valid named generation deletes only that generation's marker, snapshot, temporary files, and empty directory, and never scans, blocks on, modifies, or deletes a sibling. A previously removed named target is an idempotent success. An absent or unreadable generation, or a marker that does not match the named generation and context, retains the recoverable record and reports cleanup incomplete. The app no longer treats a root-wide generation query as proof of successful unnamed cleanup. The same ownership-confirmation rule applies to Antigravity cleanup, while Antigravity remains single-account. Deletion stays cancellation-safe and keeps durable cleanup references for retry.

## Alternatives considered

### Infer the default Claude directory for a legacy record

Rejected. BaboJUPulse never launched the Claude CLI and cannot know where the old command was installed. Treating `%USERPROFILE%\.claude` as the legacy context would silently relabel existing observations and could collide with a new enrollment.

### Require `CLAUDE_CONFIG_DIR` inheritance in the helper

Rejected for this stage. Child-environment inheritance is not documented for the status-line subprocess. Relying on it without evidence would add a stronger check that the app could not verify; it needs separate research and review.

### Allow Antigravity multiple Accounts through an email-routing wrapper

Rejected. All local instances share one signed-in auth context, a wrapper cannot create independent concurrent contexts, and a broadcast wrapper is exactly the false attribution the design avoids.

### Root-wide cleanup success when the saved generation is unreadable

Rejected. With sibling Accounts, the presence or absence of any generation directory does not prove the named Account's state. It could claim success while a target remains or infer ownership of another Account's state.

## Consequences

### Positive

- Multiple Claude Code contexts can coexist with multiple Codex and OpenCode Go Accounts and one Antigravity Account.
- Existing single-account Claude records keep working without re-enrollment or observation loss.
- Duplicate or unresolvable contexts fail closed without destroying recoverable records.
- Named cleanup cannot claim success by scanning unrelated state.
- The version-3 format and existing runtime, operation bound, and generation guarantees are preserved.

### Negative

- The user must create, authenticate, and select each Claude Code configuration directory manually.
- A legacy Claude record must be removed and re-enrolled before a sibling can be added.
- The compact UI gains a directory field and context feedback, but no broader settings surface.

### Risks and limits

- A same-user process can replace or repoint a directory after the identity check. The app does not pin the handle across the CLI launch or defend against a malicious same-user process.
- A copied forwarding command, broadcast wrapper, shared credential, or project/managed status line can defeat the intended routing.
- Distinct directories are not proof of distinct subscriptions.
- A downgrade to a build before this ADR treats a second Claude Code record as a single-account problem and can make the collection **Read-Only Recovery**. A build before [ADR-0012](0012-staged-same-provider-accounts.md) also rejects more than four Accounts. Remove extra Accounts with the current build before downgrading, or follow the recovery guide instead of expecting a transparent rollback.
- Windows-native path aliases, DPI, keyboard, and work-area behavior still require the separate runtime acceptance gate; synthetic tests do not prove live access-control or provider behavior.

## References

- [Issue #57 research handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/57#issuecomment-7402393095), [Issue #58](https://github.com/babo-jeonguk/BaboJUPulse/issues/58), and [PR #55](https://github.com/babo-jeonguk/BaboJUPulse/pull/55).
- [Claude Code status line](https://code.claude.com/docs/en/statusline), [authentication](https://code.claude.com/docs/en/authentication), and [settings](https://code.claude.com/docs/en/settings).
- [Antigravity install and authentication](https://antigravity.google/docs/install/), [status line](https://antigravity.google/docs/cli/statusline/), and [CLI reference](https://antigravity.google/docs/cli/reference/).
- [GLOSSARY.md](../../GLOSSARY.md) for **Account**, **Account Collection**, **Capture Generation**, **Passive Capture Context**, **Read-Only Recovery**, and **Enrollment Reservation**.
- [Architecture](../architecture/architecture.md), [Product scope](../product-scope.md), and [Account collection recovery](../account-recovery.md).
