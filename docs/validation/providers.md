# Live provider checks on Windows

Get separate explicit authorization for the exact provider and context before each live check. Use [synthetic enrollment checks](enrollment.md) for UI behavior. Keep account details, paths, credentials, quota values and raw output out of evidence.

Do not claim a live Codex subscription read, an OpenCode Go read or key scope, a live Claude Code read, app-server compatibility, WSL support, or another provider's coverage without an actual authorized run on that environment. Synthetic, fake-child, and controlled-HTTP tests prove controlled behavior, not live provider behavior.

## Codex

- [ ] Verify Codex quota only with explicit maintainer authorization for the exact Windows-native Codex executable and account context.
- [ ] Confirm the disabled-by-default state, the consent text, that no app-server starts before consent, add/confirm, alias, disable, rebind, and remove, the remembered account on restart, a real `account/read` plus `account/rateLimits/read` binding, popup quota windows, last sync and stale display, manual refresh minimum age, and that Exit terminates the owned child.
- [ ] Confirm that replacement activation does not start a replacement read while the previous read is still outstanding.
- [ ] If the bounded grace expires, the popup shows the deferred state instead of overlapping reads.
- [ ] Record only sanitized status, version, latency, and observed field presence.
- [ ] Do not publish private quota values, emails, user/workspace identifiers, or raw protocol output.

## OpenCode Go

- [ ] Verify OpenCode Go only with separate explicit authorization and a suitable key entered through the local masked dialog.
- [ ] Confirm the disabled-by-default state, consent text and destination, alias labeling as unverified identity, one real read (`https://opencode.ai/console/api/go/status`, then `https://opencode.ai/inference/go/v1/usage` when that fails), rolling/weekly/monthly field presence, reset times where supplied, missing plan/banked-reset/source-time behavior, manual refresh gating, disable/enable, restart, remove, Credential Manager cleanup, changed/missing key failure without a request, and safe retry after a non-cooperative read.
- [ ] Record only sanitized status, latency, and field presence.
- [ ] Do not publish quota values, key prefixes, workspace identifiers, raw responses, or the actual key scope.
- [ ] Never request a key in chat and never use environment variables, command arguments, clipboard automation, or saved CLI credentials.

## Claude Code

See [Claude Code limits](../claude-code.md).

- [ ] Verify the Claude Code read only with separate explicit authorization for the exact sign-ins.
- [ ] With two Accounts in different folders, one of them the default folder, confirm that each shows its own limits while both are used in turn, after a new session and `/clear`, with Claude Code closed, and after disable/enable and restart.
- [ ] Confirm that a read opens no window, leaves no `claude.exe` process or temporary folder, adds no session file, and does not change `settings.json`.
- [ ] Confirm a signed-out folder reports that state.
- [ ] Confirm the same folder is rejected through observable path aliases.
- [ ] Confirm a legacy account shows `Re-add account`, receives no reads and is removed with its capture.
- [ ] Record only sanitized field presence, CLI version, status, timing, and verified cleanup.
- [ ] Do not publish quota values, identifiers, raw answers, or local paths.

## Antigravity legacy forwarding

See [installation and coexistence](../antigravity-statusline.md).

- [ ] Verify Antigravity passive capture only with separate explicit authorization for the exact account context and an ordinary user-initiated Antigravity CLI session.
- [ ] Do not edit Antigravity settings automatically, read credentials or auth files, or trigger inference to create a quota event.
- [ ] Confirm the intended-email confirmation, unverified-context warning, manual forwarding-command installation, no stdout disturbance, a received snapshot after a normal status-line update, waiting before the first data, unknown source age, zero and fractional fractions, disabled and amount-only buckets, no-window receipts, reset expiry, stale retention, repeated identical receipts, a different email shown as account mismatch without rebinding, missing email shown as identity unavailable, one selected conversation, a different conversation's conflicting cached content shown as ambiguous without advancing value age, ordinary conversation rollover handoff, delay/equal-write rejection, disable/enable, restart, rename, remove, old-command no-op after removal, cleanup recovery, and `cmd /c` quoting/startup timing against the documented five-second deadline and 300 ms invocation floor.
- [ ] Record only sanitized field presence, CLI version, status, timing, and verified cleanup.
- [ ] Do not publish quota values, emails, conversation identifiers, raw payloads, or local paths.

## Antigravity manual refresh

See [manual refresh](../antigravity-manual-refresh.md).

- [ ] Verify the Antigravity manual CLI source only with separate explicit authorization for one user-clicked Refresh on an explicitly approved trusted Google-signed Windows x64 executable named `antigravity.exe` or `agy.exe`, including unknown or absent version metadata and an updated binary at the same path that is read without re-enrollment.
- [ ] Confirm no read on startup, enrollment, activation, restart, popup open, schedule, freshness or reset expiry, or notification evaluation.
- [ ] Confirm each admitted Refresh starts one read and queues no second attempt.
- [ ] The executable gate rejects `.cmd`, `.bat`, shim, script, wrong architecture, wrong or unexpected filename, invalid or untrusted signature, missing file, unreadable required metadata, and malformed image without a probe or version catalog.
- [ ] Keep an authorized session open with CLI 1.5.24 or later. Confirm it continues undisturbed during the read.
- [ ] Verify fixed arguments, no shell, hidden window, closed stdin, bounded concurrent streams, strict UTF-8 and an 18-second deadline. Check owned-tree termination on timeout, overflow, cancellation, disable, removal, re-enrollment and shutdown.
- [ ] Check for orphaned child processes and raw output in logs. Failures must display a sanitized reason instead of zero quota.
- [ ] Confirm Not checked after start, restart, disable/enable, removal, and re-enrollment.
- [ ] A failed refresh retains the previous reading as historical.
- [ ] The manual read produces no quota or recovery alert.
- [ ] Verify unchanged behavior for the other providers and legacy passive capture using authorized contexts or synthetic tests.
- [ ] Record only sanitized version/signature state, elapsed time, exit and termination evidence, field presence, zero model turns or tokens, and absence of an owned orphan.
- [ ] Do not publish quota values, account data, paths, raw output, or private identifiers.
- [ ] Record the tested CLI version and session outcome separately.
