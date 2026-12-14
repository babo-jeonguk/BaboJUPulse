# Antigravity manual CLI refresh

BaboJUPulse can read Antigravity subscription quota only when you explicitly refresh the selected **Account** and confirm the current CLI sign-in. The source runs the Windows-native Antigravity CLI once with fixed arguments. It does not poll, retry, run in the background, make a model request, read credentials or auth files, install, update, or sign in.

This is an **Unverified Current CLI Sign-in Context**, not a verified subscription identity. The alias is only a label. The response has no stable account, subscription, workspace, organization, email, or backend source time, so the displayed value time is the local acquisition time.

[ADR-0016](adr/0016-antigravity-manual-quota-refresh.md) decides the source. Legacy passive records remain documented in [Antigravity status line](antigravity-statusline.md); new enrollment uses the manual source.

## Before you start

- Use the official signed Windows x64 Antigravity CLI 1.5.27 release asset. The checked support target is the pinned official `antigravity.exe` SHA-256 recorded from the bounded release-asset verification, an AMD64 PE32+ image, and a trusted Google LLC Authenticode signer. The verified digest maps to the supported 1.5.27 release; the official asset has no Win32 version resource, so absence of that resource is not itself a rejection for this exact digest. A present but contradictory version resource, an unknown digest, or any untrusted or unreadable metadata is rejected. Other versions and binaries are rejected rather than probed, and a digest or version you supply is never the authority. The selected path is checked immediately before launch, but the metadata check and process creation are not one atomic operation; replacing the file between them is outside the proven boundary.
- Select the native executable explicitly. The release asset contains `antigravity.exe`; the installed shim name is not assumed. BaboJUPulse rejects `.cmd`, `.bat`, scripts, and shims without running them.
- Close every existing Antigravity session before each refresh. The preflight checks supported process names and rejects the attempt when an Antigravity process exists or the check is indeterminate. This is best effort, not an atomic exclusion against a process starting later, and concurrent-session safety is not claimed.
- Enroll only one Antigravity Account. Remove the existing Account before changing the CLI login or selecting a different executable.

## Enroll

1. Open the **Tray Popup** and choose **Add account**.
2. Select Antigravity and enter an alias.
3. Select the official 1.5.27 `antigravity.exe` through the file picker.
4. Confirm consent. Enrollment inspects the file without executing it. No provider read occurs during enrollment or activation.
5. A manual Account starts as **Not checked**, not as zero quota and not as an automatic read.

## Refresh

1. Select the Account in the compact account list.
2. Choose **Refresh**. A confirmation dialog names the current unverified CLI sign-in and the sessions-closed prerequisite.
3. Confirm that existing Antigravity sessions are closed. Consent is not stored or reused.
4. BaboJUPulse rechecks the executable metadata, checks for an Antigravity process, and starts exactly one process with `-p /usage --output-format json`.
5. The CLI process and any child it starts are owned by an application job object. Standard input is closed, standard output and standard error are drained concurrently with a 1 MiB per-stream bound, and the initial deadline is 18 seconds. A result is accepted only when the direct process exits with code 0, both streams reach end without overflow, read failure, or cancellation, and the owned tree naturally completes within that same deadline. Timeout, overflow, cancellation, disable, removal, re-enrollment, or shutdown terminates the owned tree and waits for actual completion; forced termination or an incomplete stream drain is an explicit failure, not a quota result.

One request admits at most one attempt. A second request while an attempt is in flight, or one inside the existing two-minute minimum manual age, is rejected rather than queued. There is no retry or fallback command.

## What the display means

- **Not checked** means this application session has not performed a manual read. Restart, disable/enable, removal, re-enrollment, and context replacement return to this state. A previous result is never restored as current.
- **Refreshing** means one confirmed attempt is running.
- **Current (unverified)** means the bounded structured response was accepted. The value time is the local read time; provider source time is unavailable.
- **Stale** means the retained value exceeded the shared stale age. Its original retrieval time and age remain visible.
- **No subscription quota** means the structured response contained no usable subscription bucket, or the CLI reported an API-key sign-in with no subscription quota. It is not zero.
- **Auth required** means the CLI sign-in needs attention. Sign in through the CLI, then remove and re-enroll the Account.
- **Unsupported**, **Malformed**, **Provider error**, and **Close sessions** are explicit sanitized failure states. A provider error is not zero quota. A failed read does not advance the previous value's retrieval time or fabricate freshness.
- **Expired** on a window means its explicit reset time has passed. It is never replaced by zero. A missing, invalid, or Unix-epoch reset time is unavailable.
- Bucket IDs are opaque. Labels are bounded display text. `remaining_fraction` between zero and one maps to a remaining percentage; amount-only, disabled, contradictory, duplicate, malformed, or oversized values are rejected or left unavailable. No model, duration, five-hour, weekly, monthly, entitlement, or credit meaning is inferred from a label or ID.

The manual source is excluded from **Quota Alerts** and recovery alerts because the identity is unverified. Display and counting are allowed, but a threshold or recovery notification is not produced. Other providers and legacy passive Antigravity records keep their existing notification behavior.

## Identity and lifecycle limits

- The response does not prove which subscription produced a value. A same-session silent CLI login switch is undetectable.
- To change the CLI login, remove the Account and enroll again. Do not reuse an old value.
- The result is held in memory for the current application session only. It is not persisted as a quota cache.
- Removal stops admission, suppresses a late result, clears the in-memory value, and removes the local record. A manual record owns no forwarding helper, passive generation, marker, or snapshot.
- Existing passive records keep their helper and snapshot behavior. There is no automatic migration, in-place conversion, or passive/manual merge.

## Rollback to passive capture

1. Remove the manual Account with the current build.
2. Use a legacy passive-capable build to enroll the passive source again.
3. Reinstall the forwarding helper and command described in [Antigravity status line](antigravity-statusline.md).

No manual value or passive snapshot is reused or merged. A source revert does not convert, delete, or repair an existing manual record; the record remains readable and removable by a supported older build.

## Limits

Windows-native execution is the only supported environment. WSL integration is out of scope. The CLI owns and may change its own state directory. The process preflight does not prove concurrent-session safety. Provider terms and support guidance can change. The supported session-closed native path was accepted once on the reviewed Windows build. That run does not establish concurrent-session safety, verified identity, zero model turns or tokens, parent-child linkage, or universal process containment.
