# ADR-0016: Antigravity explicit manual CLI quota refresh

- **Status:** Accepted
- **Date:** 2026-12-10
- **Deciders:** Maintainer
- **Supersedes:** [ADR-0010](0010-antigravity-passive-capture.md) in part: only the active-source deferral and the new-enrollment default. ADR-0010 remains the record for legacy passive Accounts.
- **Related:** [Issue #79](https://github.com/babo-jeonguk/BaboJUPulse/issues/79), [Issue #78](https://github.com/babo-jeonguk/BaboJUPulse/issues/78), [Issue #46](https://github.com/babo-jeonguk/BaboJUPulse/issues/46), [Issue #42](https://github.com/babo-jeonguk/BaboJUPulse/issues/42), [ADR-0006](0006-provider-quota-sources.md), [ADR-0007](0007-account-identity-and-credential-ownership.md), [ADR-0009](0009-claude-code-passive-capture.md), [ADR-0010](0010-antigravity-passive-capture.md), [ADR-0011](0011-concurrent-provider-accounts.md), [ADR-0012](0012-staged-same-provider-accounts.md), [ADR-0013](0013-claude-code-independent-capture-contexts.md), [ADR-0015](0015-tray-icon-notifications.md)

## Context

[ADR-0010](0010-antigravity-passive-capture.md) implemented Antigravity as a passive provider. A manually installed forwarding helper reads the documented status line and writes a bounded local snapshot. That source requires the user to install and maintain a helper, depends on an active Antigravity session, and cannot answer an explicit "refresh now" action. ADR-0010 deferred the active `agy usage`/`agy -p "/usage"` source because its structured schema, account identity, automatic-polling policy, and Windows behavior were not established.

[Issue #78](https://github.com/babo-jeonguk/BaboJUPulse/issues/78) re-examined that decision. The maintainer rejected manual JSON export and import as the primary replacement because it does not meet the one-click refresh goal. The maintainer then authorized one bounded current-user Windows test of the official signed CLI. The test succeeded with existing sessions closed, and the maintainer directed [Issue #79](https://github.com/babo-jeonguk/BaboJUPulse/issues/79) to finalize this ADR before implementation.

This decision accepts a narrow, explicit, user-admitted manual read for new Antigravity enrollment. It does not accept automatic polling, a background request, a second acquisition source, a verified identity claim, or concurrent-session safety.

### Evidence

- **Paseo reference.** Pinned revision `1f441b732db6ab489814054748b1317786050291`; `plugins/antigravity-provider/server/usage.ts` and `usage.test.ts`. Paseo registers a manual source, starts the resolved CLI with fixed `-p /usage --output-format json` arguments, applies an 18-second timeout and a 1 MiB output bound, and validates `status`, `command`, groups, and bucket fields. It never refreshes on daemon start, Usage open, or a schedule. Its home-directory account key is a local CLI-home discriminator, not subscription identity.
- **Official surface.** [Antigravity CLI `/usage`](https://antigravity.google/docs/cli/commands/usage/) documents `agy usage` and equivalent print-mode output. The [CLI changelog](https://github.com/google-antigravity/antigravity-cli/blob/main/CHANGELOG.md) adds the `agy usage` subcommand at 1.5.22 and fixes unrelated conversation auto-resume for interactive and print mode at 1.5.24. [Upstream #1884](https://github.com/google-antigravity/antigravity-cli/issues/1884) remains open, and a headless `agy acp` reproduction remains reported after 1.5.24.
- **Guidance.** A [Google CLI support reply](https://github.com/google-antigravity/antigravity-cli/issues/2053#issuecomment-7276575602) describes an explicit user refresh as reasonable, makes no model turn, spends no model quota, and discourages unattended periodic polling, while stating that the reply is not a legal waiver. Earlier [forum guidance](https://discuss.ai.google.dev/t/policy-clarification-using-agy-p-usage-output-format-json-for-a-personal-local-dashboard-google-ai-pro/203369) called app-driven refresh unsupported for consumer plans and manual terminal export acceptable. The [Antigravity terms](https://antigravity.google/terms/) and [FAQ](https://antigravity.google/docs/faq/) permit running the unmodified harness through supported interfaces, including headless CLI use, but do not authorize automatic polling. Manual-only is the conservative common position; this ADR does not claim a legal waiver or universal authorization.
- **Windows-native result.** One maintainer-authorized request used the official Windows x64 1.5.27 release asset, staged outside the installed 1.4.12 CLI, with fixed arguments, no shell, redirected streams, strict UTF-8, a 1 MiB per-stream bound, an 18-second deadline, and process-tree termination available on overrun. The request exited 0 in 9.318 seconds with 2 groups and 4 buckets, zero model turns, zero tokens, empty conversation id, and no remaining Antigravity process. A separate synthetic probe verified the timeout and tree-termination path. The CLI spawned one additional CLI process and updated metadata in its own state directory. The run did not establish conversation content integrity or concurrent-session safety.
- **Pinned asset metadata.** The official Windows x64 1.5.27 release ZIP has SHA-256 `594a332fc9cc3925c0f4ef2fde72e1a2f7503522cf79ae0afc135273353f2bd4`, matching the public release metadata. The extracted `antigravity.exe` has SHA-256 `d9ed57ca40f41b2df6b063c47691c0bad0957f95b1cd8c633be6e463e90f6cd4`, a valid Google LLC Authenticode signature, and an AMD64 PE32+ image. It has no Win32 `VS_VERSIONINFO`; the pinned digest is therefore the version authority for this tested target, while the signature, architecture, and digest checks remain mandatory.

### What the evidence does not establish

- No Windows-native test used an active Antigravity session. Whether `-p "/usage"` can disturb an unrelated live conversation remains unverified.
- No stable account, subscription, workspace, organization, or email identity is present in the print-mode result. A same-session silent CLI login switch is undetectable.
- No repeated, long-run, crash-recovery, or version-to-version behavior was tested.
- One current-user run is not a universal provider-safety proof and does not make the operation side-effect-free. The CLI owns and changes its state directory.
- The installed 1.4.12 CLI is below the documented surface and is not supported.
- Public changelog evidence is not a Windows runtime result. The 1.5.24 fix is positive evidence, not proof for every future version.

## Decision

### Source and scope

Antigravity gains a new **Manual Quota Acquisition** source for new enrollment. The user selects the provider, an alias, and an explicitly chosen existing Windows-native executable, then consents. The source obtains quota only when the user invokes the selected **Account**'s existing Refresh control and confirms the current CLI context.

- Only Antigravity uses this source. Codex, OpenCode Go, Claude Code, and legacy passive Antigravity retain their existing behavior.
- There is no automatic read on startup, enrollment, activation, enable, restart, Tray Popup open, schedule, notification evaluation, freshness or reset expiry, backoff, or another provider's action.
- There is no retry, fallback command, queue, background timer, global hotkey, or multi-Antigravity expansion.
- One explicit Refresh admits at most one attempt. A second request while an attempt is in flight is rejected or coalesced, not queued. The existing per-Account manual minimum age and shared operation limiter still apply; a request rejected by those rules is not an attempt.
- The result is an observation of the current CLI sign-in, not a verified **Quota Snapshot** for the enrolled alias. The **Account Alias** remains only a label.
- One Antigravity **Account** is supported across manual and legacy modes, including disabled and cleanup-incomplete records. This is not multi-account support.

### Executable and version gate

The initial support target is the tested signed official Windows x64 1.5.27 native executable.

- The user selects the executable explicitly. The official release asset contains `antigravity.exe`; the installed shim name is not assumed to be `agy.exe`.
- The implementation resolves the selected path without a shell and rejects `.cmd`, `.bat`, script, shim, or other non-native targets.
- A conservative non-executing gate must establish that the target is a Windows x64 native executable, has the expected trusted publisher signature, and its SHA-256 matches the compiled-in official digest-to-supported-release mapping. The supported release version is the value returned by that verified mapping. If any check is unavailable, ambiguous, or fails, the source fails closed.
- The exact official 1.5.27 asset has no Win32 `VS_VERSIONINFO`. That is a correction to the evidence for the same pinned target, not a broader compatibility or security exception. An absent version resource is accepted only when the native architecture, trusted publisher signature, and exact mapped digest all pass. A version resource that is present and contradictory fails closed. A missing version resource does not make an unmapped digest acceptable, and a user-supplied digest or version is never authoritative.
- The implementation never executes `--version`, `--help`, a probe invocation, an install, or an update to establish compatibility. It does not scrape arbitrary version text. A future compatibility check that starts the CLI is not part of this decision.
- A 1.5.24 changelog lower bound is not a tested supported version. Every later version needs separately evidenced compatibility; this ADR does not declare every 1.5.24-or-later version safe.
- The source does not accept arbitrary arguments, shell composition, direct endpoints, ACP, login, logout, credential or auth-file reads, environment secret injection, or model inference.

### Process and acquisition contract

An admitted attempt starts exactly one process with the fixed argument list `-p`, `/usage`, `--output-format`, `json`.

- Start with shell execution disabled, no created window, and redirected stdin, stdout, and stderr.
- Apply a 1 MiB bound to each stream, strict UTF-8 without a BOM or replacement characters, and an 18-second initial deadline.
- Own the actual process tree, not only the directly created child. The observed CLI can spawn another CLI process. On timeout, overflow, cancellation, disable, removal, re-enrollment, context replacement, or shutdown, terminate the owned tree and await actual completion before reporting the attempt finished. Do not leave an orphaned owned process.
- Do not terminate unrelated Antigravity or user processes. If an owned descendant escapes the ownership boundary, report the limitation and the observed state rather than claiming complete containment.
- Do not publish stdout, stderr, a raw error message, a path, process details, a raw quota response, or private identifiers. Logs and telemetry contain only bounded state, timing, and sanitized classification.
- The result is held in memory for the current application session only. It is not persisted as a quota values cache.

### Preflight and per-acquisition confirmation

Current evidence covers only execution with existing sessions closed. The implementation must make that condition part of admission.

- Before each attempt, check for an existing Antigravity process by supported process-name inspection. Do not read private command lines, inspect conversation storage, or terminate an unrelated process.
- Reject the attempt when an Antigravity process is detected or the check is indeterminate. Explain that the user must close existing Antigravity sessions and retry.
- Run the check immediately before admission and start. Describe it as best effort, not an atomic exclusion against another process starting later.
- Require an explicit per-acquisition confirmation that identifies the current unverified CLI context and the sessions-closed condition. Consent is not remembered or reused across attempts.
- This requirement does not establish concurrent-session safety. Expanding scope to active sessions needs separate evidence and a new decision.

### Identity and lifecycle

The only defensible identity model is an **Unverified Current CLI Sign-in Context**.

- Enrollment asks for an alias and explicit consent. It does not claim the account email, subscription, workspace, or organization. A path, home directory, executable signature, or opaque local binding does not prove which subscription produced a value.
- Every value is labeled as the current Windows CLI sign-in with unverified identity.
- The state after application start, restart, disable/enable, remove, re-enroll, or context replacement is **Not checked**. A previous result is never restored as current.
- A manual attempt can be in **Refreshing**, **Ready**, **Stale**, **Provider error**, **Auth required**, **No subscription quota**, **Malformed or unsupported CLI**, or a binding/context failure. A provider error is not zero quota.
- A failed attempt may retain the previous result only as explicitly historical with its original retrieval time and age. It must not fabricate freshness, advance the value-content time, or turn a failed read into a new observation.
- The retrieval time is the local acquisition time. The response has no backend sample time. The UI distinguishes retrieval time from any provider source time and shows source time as unavailable.
- A passed reset time is expired. It is never replaced by zero. A missing or epoch reset time is unavailable.
- A same-session silent login switch is undetectable. The user must remove and re-enroll after changing the CLI login. The implementation never reuses an old value across that explicit action.

### Response parsing and mapping

The parser accepts only the bounded observed and documented structured response and fails closed on anything else.

- Require strict UTF-8, a JSON object root, duplicate-property rejection, bounded nesting, and bounded group and bucket counts. Reject oversized input, invalid encoding, control characters, duplicate bucket IDs, and malformed shapes.
- Require `status`. A successful result requires `command.name` to identify `usage` and `command.data.groups` to be an array. A missing or unsupported shape is malformed or unsupported, not an empty quota.
- Treat each bucket ID as opaque and unique across the response. Group and window labels are bounded display text. Do not infer a model, duration, five-hour, weekly, monthly, entitlement, or credit meaning from a label or ID.
- Accept `remaining_fraction` only as a number in `[0, 1]`, including integer `1` and zero. Map it to a remaining-percentage window.
- Treat `remaining_amount` as having no established unit. An amount-only bucket is unavailable, not zero. A bucket with both fraction and amount is contradictory and malformed.
- `disabled: true` makes a bucket unavailable. A non-boolean value is malformed.
- Use `reset_time` only when it is a valid absolute timestamp with an explicit offset. Absent, invalid, or Unix-epoch reset values are unavailable. Never synthesize a reset from elapsed time.
- An empty group list means no subscription quota or unavailable, not zero. API-key text classifies as **No subscription quota**. Authentication text classifies as **Auth required**. Another provider error classifies as an explicit provider error or unsupported state.
- A human-readable `response` table or `description` is not authoritative, is not required semantics, and is never logged or published. A bounded transient inspection may classify an error; the structured `status` and command result take precedence.
- The parser is shared with any future approved source where its contract applies. It contains no credential, path, raw payload, email, or conversation identifier.

### Notification exclusion

- The manual Antigravity source is excluded from **Quota Alerts** and recovery alerts while its identity is unverified. Display and counting are allowed; a threshold or recovery notification is not.
- A failed, stale, malformed, unverified, or historically retained value cannot trigger an alert.
- Other providers and legacy passive Antigravity records retain their existing notification behavior.

### Legacy coexistence, persistence, and rollback

- Existing passive Antigravity records and their helper behavior remain legacy until the user explicitly removes and re-enrolls. ADR-0010 remains valid for those records.
- There is no automatic migration, in-place conversion, startup rewrite of the **Account Collection**, provider-settings edit, or orphan capture, marker, snapshot, or credential deletion.
- A new manual enrollment is a new **Account** with a new local account identifier. It does not read, merge, or replace a passive snapshot. A passive **Account** does not read manual values.
- The implementation must choose a representation that remains readable by a supported older build without making the collection unreadable or unremovable. The expected approach is the existing delegated-login authorization kind plus a provider-specific acquisition-mode setting, not a new enum value that an older reader would treat as an invalid collection. This is provisional: the implementation must inspect the actual collection schema and old-reader behavior and prove compatible read, removal, and downgrade behavior, or seek separate approval for a one-way change.
- Removal of a manual **Account** stops admission, suppresses a late result, clears the in-memory value, and removes the local record. A manual record owns no passive generation, marker, snapshot, or helper cleanup target. An absent capture target is success, not an error.
- Rollback from manual to passive is explicit: remove the manual **Account** with the current build, re-enroll passive mode, and reinstall the forwarding helper. No manual value or passive snapshot is reused or merged.
- A Git revert of the implementation restores the previous passive-only behavior for new enrollment. It does not convert, delete, or repair an existing manual record; downgrade safety must still be proven by the implementation.
- [Issue #46](https://github.com/babo-jeonguk/BaboJUPulse/issues/46) remains the record for legacy passive live acceptance and is distinct from this source's acceptance.

## Implementation acceptance criteria

The follow-up implementation is accepted only when it proves all of the following. Fake-child and fake-input tests are required; live provider execution is a separate authorization.

1. **Admission at the coordinator boundary.** A per-Account provider capability or policy makes automatic refresh false for the manual source. Start publishes **Not checked** and performs no read. Only `QuotaRefreshTrigger.Manual` is admitted; startup, scheduled, and popup-open triggers return false before any read. Enrollment, activation, enable, restart, freshness expiry, reset expiry, notification evaluation, backoff, and sibling-provider actions produce zero Antigravity executions and zero reads.
2. **Exactly one deliberate action.** One admitted Refresh starts exactly one child and produces at most one observation. A second request while in flight is rejected or coalesced and is not queued. A request inside the manual minimum age is rejected. A later eligible request is admitted. There is no retry, fallback, or automatic follow-up.
3. **Process ownership.** A fake child verifies the fixed argument list, no shell, disabled shell execution, no window, strict UTF-8, the 1 MiB per-stream bound, the 18-second deadline, actual tree termination, and awaited completion on timeout, overflow, cancellation, disable, removal, re-enrollment, and shutdown. A nested fake child is owned and terminated. No owned process remains and no stream content is logged.
4. **Preflight refusal.** A detected existing Antigravity process or an indeterminate process check rejects admission before start. No unrelated process is terminated. A test covers the best-effort race by changing process state between the check and start without claiming atomic exclusion.
5. **Executable gate.** An explicitly selected native x64 executable with the expected trusted signature and the exact pinned digest is accepted and maps to the supported 1.5.27 release, including when the official asset has no Win32 version resource. This corrects the evidence for the same pinned target; it does not widen supported versions or relax signature, architecture, or digest checks. A `.cmd`, `.bat`, shim, script, wrong architecture, unmapped or different digest, invalid or untrusted signature, missing file, unreadable digest or required metadata, or a present contradictory version resource is rejected without executing any probe. A missing version resource for an unmapped digest is rejected, and a user-supplied digest or version is not authoritative. `--version`, `--help`, install, and update are never invoked.
6. **Parser matrix.** Tests cover valid groups and buckets; integer, fractional, and zero `remaining_fraction`; values outside `[0, 1]`; disabled; amount-only; both fraction and amount; duplicate bucket IDs; absent, invalid, explicit-offset, and epoch reset times; empty groups; API-key sign-in; auth error; generic provider error; malformed or unsupported status; a non-object JSON root; excessive nesting; missing or wrong `command.name`; duplicate properties; invalid UTF-8 and BOM; oversized input; too many groups; too many buckets; and control characters. Human-readable text never overrides structured state and is never persisted or published.
7. **Lifecycle and generation fences.** A late result after disable, removal, re-enrollment, or context replacement cannot publish or resurrect state. A replacement runtime starts **Not checked**. A failed refresh retains the previous result only as historical with its original age. No passive value is merged with a manual value.
8. **Identity and alerts.** The unverified label and per-acquisition confirmation are present. The alias is not treated as identity. The manual source cannot produce a quota or recovery alert. Other providers and legacy passive alert behavior are unchanged.
9. **Legacy preservation and downgrade.** Existing passive records load and behave as before with no startup rewrite. Explicit removal still invalidates the passive generation and cleans up only its named target. A manual record round-trips and is removable. A supported older build opens the collection, recognizes the record, and removes it without entering **Read-Only Recovery**; otherwise the change is not accepted as written.
10. **Sibling regression.** Codex, OpenCode Go, and Claude Code automatic refresh, popup behavior, notifications, sampling, and failure isolation are unchanged. A failed Antigravity attempt does not block them or the shared operation limiter indefinitely.
11. **Native final acceptance.** After the implementation passes synthetic tests, a separately authorized session-closed Windows run on the exact supported binary records the version, signature state, elapsed time, exit and termination evidence, field presence, zero model turns or tokens, and absence of an owned orphan. It uses sanitized reporting and does not publish quota values, account data, paths, raw output, or private identifiers. Concurrent-session safety remains unverified and is not claimed.
12. **Documentation accuracy.** The guide and product text describe the manual source as accepted and, until it ships, as not implemented. No automatic polling, verified identity, alert eligibility, or concurrency safety is claimed.

## Alternatives considered

### Keep passive capture only

Rejected for new enrollment. It preserves the existing helper dependency and cannot perform an on-demand refresh. Passive remains the legacy mode for existing records and for users who have not removed and re-enrolled.

### Manual JSON export and explicit import

Rejected. The maintainer determined that exporting a file and opening a picker does not meet the one-click refresh goal and would add a competing acquisition source. It also adds user file handling without solving the identity gap.

### Automatic polling or scheduled refresh

Rejected. The provider guidance does not authorize unattended polling, the source has no verified identity for alerting, and the current evidence covers only a session-closed manual run. It would also add a background provider request to a tray-first utility that does not otherwise need one.

### Refresh on daemon start, popup open, or enrollment

Rejected. Those are implicit reads, not deliberate refresh actions. The user must invoke Refresh and confirm the current unverified context every time.

### `agy usage` or `agy acp`

Rejected for this slice. `agy usage` is a separate startup surface whose conversation-recovery behavior is not established. `agy acp` remains a headless server mode with a reported #1884 reproduction after 1.5.24 and is excluded.

### Probe `--version` or run an update/install

Rejected. Every probe is another CLI start and another chance to trigger the unresolved session-recovery behavior. Compatibility is established from the selected executable's metadata and fails closed.

### Verify account identity from the home directory, executable, or email marker

Rejected. A home directory is a local routing convenience, an executable is not an account, and the print-mode result carries no email. The passive keyed email marker cannot authenticate an active result. The source stays explicitly unverified.

### Merge passive and active values

Rejected. They have different provenance and identity limits. A manual **Account** never reads a passive snapshot, and a passive **Account** never reads manual values.

## Consequences

### Positive

- New Antigravity enrollment gains an explicit, on-demand quota read without a forwarding helper.
- The decision reuses the existing Refresh control, account lifecycle, operation limiter, generation fences, and in-memory publication boundary.
- No automatic provider request, retry queue, background timer, or global hotkey is added.
- Existing passive records, other providers, and the product's tray-first shape remain intact.
- The identity, policy, and concurrency limits are recorded rather than hidden behind an unverified claim.

### Negative

- The source is Windows-only, version-specific, and initially limited to the tested 1.5.27 binary.
- The user must close existing Antigravity sessions and confirm the unverified context before every attempt.
- The result cannot support quota alerts or a verified account attribution.
- The operation starts a provider CLI, may spawn a nested process, and changes the CLI's own state directory.
- Concurrent-session safety remains unverified, and the preflight is not an atomic exclusion.
- Implementation and native acceptance are separate, explicitly authorized work.

### Risks and limits

- #1884 remains open. The 1.5.24 changelog fix and one session-closed run do not prove that an active conversation is safe.
- A same-session login switch can make the next result belong to a different subscription without detection.
- The CLI can change its state directory or spawn a descendant outside the owned boundary.
- A future CLI version can change the response shape or behavior. The source fails closed instead of guessing.
- Provider terms and support guidance can change. This ADR records a conservative manual-only position, not a legal waiver or universal authorization.
- The installed 1.4.12 binary is unsupported, and an automatic update is explicitly out of scope.
- The implementation has not been written. This ADR is a decision record, not evidence that manual refresh ships today.

## Evidence and references

- [Issue #78 research decision](https://github.com/babo-jeonguk/BaboJUPulse/issues/78#issuecomment-7548399092), [Windows-native verification](https://github.com/babo-jeonguk/BaboJUPulse/issues/78#issuecomment-7549374600), and [Issue #79](https://github.com/babo-jeonguk/BaboJUPulse/issues/79).
- Paseo: [supported-provider documentation](https://paseo.sh/docs/supported-providers/antigravity), [`usage.ts`](https://github.com/getpaseo/paseo/blob/1f441b732db6ab489814054748b1317786050291/plugins/antigravity-provider/server/usage.ts), and [`usage.test.ts`](https://github.com/getpaseo/paseo/blob/1f441b732db6ab489814054748b1317786050291/plugins/antigravity-provider/server/usage.test.ts).
- Antigravity: [`/usage`](https://antigravity.google/docs/cli/commands/usage/), [CLI reference](https://antigravity.google/docs/cli/reference), [changelog](https://github.com/google-antigravity/antigravity-cli/blob/main/CHANGELOG.md), [terms](https://antigravity.google/terms/), [FAQ](https://antigravity.google/docs/faq/), [support reply](https://github.com/google-antigravity/antigravity-cli/issues/2053#issuecomment-7276575602), [earlier forum guidance](https://discuss.ai.google.dev/t/policy-clarification-using-agy-p-usage-output-format-json-for-a-personal-local-dashboard-google-ai-pro/203369), and [upstream #1884](https://github.com/google-antigravity/antigravity-cli/issues/1884).
- [ADR-0006](0006-provider-quota-sources.md), [ADR-0007](0007-account-identity-and-credential-ownership.md), [ADR-0010](0010-antigravity-passive-capture.md), [ADR-0015](0015-tray-icon-notifications.md), [GLOSSARY](../../GLOSSARY.md), [Product scope](../product-scope.md), [Architecture](../architecture.md), and [Antigravity status line](../antigravity-statusline.md).
