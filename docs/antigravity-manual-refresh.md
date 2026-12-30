# Antigravity manual CLI refresh

BaboJUPulse can read Antigravity subscription quota only when you explicitly refresh the selected **Account**. One click of **Refresh** starts at most one attempt, with no confirmation dialog and no repeated consent. Enrollment records your consent for the selected executable. The source runs the Windows-native Antigravity CLI once with fixed arguments. It does not poll, retry, run in the background, make a model request, read credentials or auth files, install, update, or sign in. The owned CLI child is told not to self-update; the app and user environments and the CLI installation are unchanged.

This is an **Unverified Current CLI Sign-in Context**, not a verified subscription identity. The alias is only a label. The response has no stable account, subscription, workspace, organization, email, or backend source time, so the displayed value time is the local acquisition time.

[ADR-0016](adr/0016-antigravity-manual-quota-refresh.md) decides the manual source, [ADR-0017](adr/0017-antigravity-per-selection-approval-and-enrollment-path-discovery.md) supersedes its fixed release restriction and adds bounded enrollment path discovery, [ADR-0021](adr/0021-single-action-antigravity-refresh.md) replaces the per-acquisition confirmation with single-action refresh and child-only update suppression, and [ADR-0024](adr/0024-antigravity-updated-executable.md) accepts an updated executable at the same path. [ADR-0029](adr/0029-remove-antigravity-passive-capture.md) removes the earlier status line source.

## Before you start

- Select an explicitly approved signed Windows x64 native Antigravity executable named `antigravity.exe` or `agy.exe`. Enrollment inspects an AMD64 PE32+ image and a trusted Google LLC Authenticode signer without running it. There is no fixed release catalog or required version metadata: unknown, absent, or arbitrary version metadata is descriptive only and a valid signature does not prove product identity or parser compatibility. Malformed images, wrong architecture, untrusted or invalid signatures, unreadable metadata, and missing files are rejected without a probe.
- The selected path, file name, image, and signature are rechecked immediately before each launch. An `agy` update at the same path keeps working. An untrusted file or another path fails closed. The metadata check and process creation are not one atomic operation; replacing the file between them is outside the proven boundary.
- Add account can offer bounded local `PATH` candidates named `antigravity.exe` or `agy.exe` for confirmation, or let you choose explicitly when multiple candidates exist. Missing, ambiguous, or failed discovery stays manual, and Browse is always available. Discovery reads local metadata only, excludes the current directory, network paths, wrappers, and reparse redirects, and never launches the CLI or reads credentials.
- Use Antigravity CLI 1.5.24 or later. Open sessions can stay open during a refresh. Before 1.5.24 a new CLI start could resume a conversation that another session was still running, and spend quota on it. BaboJUPulse does not check the version. See [ADR-0026](adr/0026-antigravity-refresh-with-open-sessions.md).
- Enroll only one Antigravity Account. Remove the existing Account before changing the CLI login or selecting a different executable.

## Enroll

1. Open the **Tray Popup** and choose **Add account**.
2. Choose the Antigravity tile in the one Add account window and enter an alias. If an Antigravity Account already exists, the tile remains visible, disabled, and labeled `Already added`; remove the existing Account before adding a replacement.
3. Review the visible notice: manual Refresh only, no background quota or recovery alerts, and the current CLI sign-in is not verified. Review a single offered local candidate, choose explicitly if multiple paths are offered, or select the signed `antigravity.exe` or `agy.exe` manually with Browse.
4. Confirm consent for the selected target. If the target field changes, consent is cleared and must be confirmed again. Enrollment inspects the file without executing it. No provider read occurs during enrollment or activation. Consent is not asked again for each Refresh.
5. A successful Antigravity enrollment closes the Add account window without a separate success message. A manual Account starts as **Not checked**, not as zero quota and not as an automatic read.

## Refresh

1. Select the Account in the compact account list.
2. Choose **Refresh** on the selected Account. One activation starts one attempt; there is no confirmation dialog.
3. BaboJUPulse rechecks the executable metadata and starts exactly one process with `-p /usage --output-format json`. The owned child receives `AGY_CLI_DISABLE_AUTO_UPDATE=true` in a child-only environment block so the CLI does not self-update.
4. The CLI process and any child it starts are owned by an application job object. Standard input is closed, standard output and standard error are drained concurrently with a 1 MiB per-stream bound, and the initial deadline is 18 seconds. A result is accepted only when the direct process exits with code 0, both streams reach end without overflow, read failure, or cancellation, and the owned tree naturally completes within that same deadline. Timeout, overflow, cancellation, disable, removal, re-enrollment, or shutdown terminates the owned tree and waits for actual completion; forced termination or an incomplete stream drain is an explicit failure, not a quota result.

One request admits at most one attempt. A second request while an attempt is in flight, or one inside the existing two-minute minimum manual age, is rejected rather than queued. There is no retry or fallback command.

The **Tray Popup** stays open while the manual read runs and while one of the app's own dialogs is open, and focus returns when the dialog closes, unless another program has the focus then. In that case the popup closes. Losing focus without a pointer press during a read holds the popup until the read ends; a pointer button down, Escape, or the close button hides it at once without cancelling the read. The popup uses no global input hook or foreground-window polling. The admitted attempt immediately projects `Refreshing`, and later display updates and freshness checks resolve the current runtime state by local account ID, so disabling or replacing the account never leaves an old attempt shown as running.

## What the display means

- **Not checked** means this application session has not performed a manual read. Restart, disable/enable, removal, re-enrollment, and context replacement return to this state. A previous result is never restored as current.
- **Refreshing** means one admitted attempt is running, even while retained values are stale; retained values stay stale until a new result arrives.
- **Current (unverified)** means the bounded structured response was accepted. The value time is the local read time; provider source time is unavailable.
- **Stale** means the retained value exceeded the shared stale age. Its original retrieval time and age remain visible.
- **No subscription quota** means the structured response contained no usable subscription bucket, or the CLI reported an API-key sign-in with no subscription quota. It is not zero.
- **Auth required** means the CLI sign-in needs attention. Sign in through the CLI, then remove and re-enroll the Account.
- **Unsupported**, **Malformed**, and **Provider error** are explicit sanitized failure states. A provider error is not zero quota. A failed read does not advance the previous value's retrieval time or fabricate freshness.
- **Expired** on a window means its explicit reset time has passed. It is never replaced by zero. A missing, invalid, or Unix-epoch reset time is unavailable.
- Bucket IDs are opaque. Labels are bounded display text, shortened as in Paseo, such as `Gemini · 5h`, and the shorter windows of a group come first. The explicit window values `5h` and `weekly` set the window length, so the Account row shows `5h` and `7d`. `remaining_fraction` between zero and one maps to a remaining percentage, which the product shows as used; amount-only, disabled, contradictory, duplicate, malformed, or oversized values are rejected or left unavailable. No model, duration, five-hour, weekly, monthly, entitlement, or credit meaning is inferred from a label or ID.

The manual source is excluded from **Quota Alerts** and recovery alerts because the identity is unverified. Display and counting are allowed, but a threshold or recovery notification is not produced. Other providers keep their existing notification behavior.

## Identity and lifecycle limits

- The response does not prove which subscription produced a value. A same-session silent CLI login switch is undetectable.
- To change the CLI login, remove the Account and enroll again. Do not reuse an old value.
- The result is held in memory for the current application session only. It is not persisted as a quota cache.
- Removal stops admission, suppresses a late result, clears the in-memory value, and removes the local record. A manual record owns no local files.

## Accounts from an earlier version

Earlier versions could receive the quota through a `statusLine` command in Antigravity's settings. That no longer exists.

1. An Account that used it shows `Re-add account` and is not read. It still occupies the single Antigravity Account. Remove it and add Antigravity again. Removing it also deletes its old capture files.
2. BaboJUPulse does not edit Antigravity's settings. In `%USERPROFILE%\.gemini\antigravity-cli\settings.json`, delete the `statusLine` entry whose command names `BaboJUPulse.Antigravity.StatusLine.exe`. If you had put that command in your own status line script, remove it there instead.
3. Then delete the helper file.

If removal reports incomplete cleanup, try it again. The Account keeps the reference to its capture until the cleanup succeeds.

A build from before [ADR-0024](adr/0024-antigravity-updated-executable.md) cannot read an Account that was added without a digest, but it can remove the record.

## Limits

Windows-native execution is the only supported environment. WSL integration is out of scope. The CLI owns and may change its own state directory. BaboJUPulse does not look for other Antigravity processes and never stops one that it did not start. Provider terms and support guidance can change. The supported session-closed native path was accepted once on the reviewed Windows build. That run does not establish concurrent-session safety, verified identity, zero model turns or tokens, parent-child linkage, or universal process containment.
