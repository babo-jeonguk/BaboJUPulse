# Antigravity status line forwarding

BaboJUPulse can show the subscription quota buckets that Antigravity CLI reports through its documented status line. The source is passive: BaboJUPulse reads a bounded local snapshot produced by a helper that the user installs manually. It does not start Antigravity, make a model request, read credentials or transcripts, inspect auth files, or edit Antigravity settings.

This is an **unverified local capture context**, not a verified subscription identity. The status-line payload includes the signed-in account email and an optional plan tier, but no stable subscription, workspace, or organization identifier and no backend source timestamp. A value received again is not necessarily a new backend sample. A same-email organization, project, license, or plan change is not reliably detectable.

[ADR-0016](adr/0016-antigravity-manual-quota-refresh.md) replaces this passive source for new enrollment with an explicit manual CLI refresh. This guide documents the legacy passive source that existing records keep using. New enrollment uses [Antigravity manual refresh](antigravity-manual-refresh.md).

## Before you start

- Use a Windows-native Antigravity CLI installation.
- Antigravity supports one BaboJUPulse Account across manual and legacy passive modes in this release because the documented CLI uses one shared local sign-in and one settings file. Independent concurrent account contexts are not available under that documented model. This guide covers existing passive records; new enrollment uses the manual CLI source. Switch accounts with logout/login, then remove and re-enroll the single Account.
- This enrollment path requires a legacy passive-capable build. The current build enrolls new Antigravity Accounts through [Antigravity manual refresh](antigravity-manual-refresh.md); it does not offer new passive enrollment.
- In a legacy passive-capable build, enroll the Antigravity account in the BaboJUPulse **Tray Popup**, confirm the email of the intended account, and consent to the local capture setup.
- Enroll only the account you intend to monitor. Enrollment creates a keyed comparison marker from the confirmed email; a receipt from a different email is rejected instead of silently binding to it.
- Copy the capture generation and context marker shown after enrollment. The forwarding command must name that generation.
- Run one ordinary Antigravity conversation at a time when you need a stable value. Concurrent conversations for the same account can report different cached values; BaboJUPulse keeps the retained value and shows the account as ambiguous rather than choosing a newest local write.
- A normal conversation rollover is not an account change. When the new conversation first reports the same retained value, BaboJUPulse hands producer selection to it without re-enrollment. If it reports a different value, the account stays ambiguous until the retained value is observed again or you remove and re-enroll. A receipt without a conversation identifier is an unknown producer: a first value is accepted, but a later changed value is ambiguous rather than assumed current. A valid empty receipt is retained as no-window content, not zero; a later nonempty value from a different or unknown producer stays ambiguous, while the selected producer can legitimately move from no windows to windows. A delayed, equal-time, or clock-rollback changed write is rejected.
- Stop old sessions, remove and re-enroll the account, and install a new forwarding command before switching account emails. Never reuse an old capture generation.

## Install the helper

Build or obtain `BaboJUPulse.Antigravity.StatusLine.exe` from the repository's self-contained Windows publish. Place it in a directory you control. The helper:

- reads at most 64 KiB of status-line JSON from stdin;
- reads the documented email only transiently and compares it with the enrollment-scoped keyed marker;
- stores only the opaque quota bucket IDs, valid `remaining_fraction` values, valid absolute `reset_time` values, an optional bounded plan tier, a sanitized Antigravity version, the capture generation/context marker, an opaque producer marker derived from the documented conversation ID, and local timing metadata;
- never stores the raw email, raw conversation ID, payload, path, prompt, transcript, amount-only bucket, countdown, or other private field;
- writes no stdout and performs no network, credential, authentication, inference, settings, or arbitrary-command operation.

Antigravity documents that the status-line command runs through `cmd /c` on Windows and is run at most once every 300 ms, stopped after five seconds, and disabled for the session after 30 consecutive failures. `/statusline enable` retries it. The helper's own work is bounded well below the deadline, but Windows process startup and `cmd /c` quoting remain environment-specific; verify them in your own installation.

### No existing status line

Add one `statusLine` command in your own Antigravity settings at `%USERPROFILE%\.gemini\antigravity-cli\settings.json`. Replace the placeholders with the helper path and the values shown after enrollment. The forward-slash form below is illustrative and unverified under `cmd /c`; prefer a short wrapper script in a path without spaces, or a quoted absolute path you have verified on the target, as described under Windows command quoting.

```json
{
  "statusLine": {
    "type": "command",
    "command": "\"<forwarder-path>\" --capture <generation> --context <context>",
    "stack_with_default": true
  }
}
```

`stack_with_default: true` keeps Antigravity's built-in status line and adds the configured command below it. The helper emits no stdout, so the built-in line remains the visible output. The exact blank-line and padding result has not been verified on Windows.

### Existing status line: user-authored wrapper

Antigravity has one effective `statusLine` command. BaboJUPulse does not compose, replace, or restore it. If you already use a custom status line, write your own wrapper that forwards the same stdin to both commands and preserves your existing stdout and options. This PowerShell-shaped example is illustrative, not a claim that every existing command can be wrapped unchanged:

```powershell
$payload = [Console]::In.ReadToEnd()
$payload | & '<forwarder-path>' --capture '<generation>' --context '<context>'
$payload | & '<existing-status-line-script>'
```

Point the Antigravity `statusLine` command at your wrapper. Verify that your existing status line still renders and that BaboJUPulse moves from waiting to a received state. Do not replace a project, user, or managed status line automatically.

### Windows command quoting

The documented Windows router is `cmd /c`. A quoted absolute executable path with spaces, JSON backslash escaping, and the `cmd /c ""...""` form are not verified by this repository. A short wrapper script in a path without spaces, or a quoted absolute helper path verified on the target, is the conservative installation. Forward slashes are not claimed to be universally safe under `cmd`.

## What the display means

- **Waiting for status line data** means the account is enrolled but no valid snapshot has arrived. Run Antigravity normally with the forwarding command.
- **Status line data received; backend source time is unknown** means values were accepted. The shown value time is the local receipt of that value content, not a provider sample time.
- **Stale** means the value-content age exceeded the starting 30-minute bound. The original value time is retained.
- **Expired** on a window means its reported absolute reset time has passed. The old percentage is not shown as current and is never replaced by zero.
- **No subscription quota windows were reported** is a valid receipt, not an authentication failure and not zero. Disabled and amount-only buckets are unavailable, not zero.
- **The status line snapshot version is not supported** means the local snapshot cannot be interpreted safely. If this appears for an older snapshot after updating BaboJUPulse, remove and re-enroll the account and reinstall the forwarding command; the ambiguous old record is never guessed or overwritten.
- **The status line did not include the account email** means identity is unavailable. No quota is adopted; BaboJUPulse waits for a receipt from the intended account.
- **The status line snapshot does not match this unverified capture context** means the email comparison marker, generation, or context does not match. BaboJUPulse does not publish or rebind another account. Remove and re-enroll with the intended email.
- **Conflicting passive values** means a different conversation reported a different cached value. BaboJUPulse keeps the retained value unavailable and does not advance its value-content time. A matching receipt clears the ambiguity; a quiet period does not.
- **Plan** is the optional documented plan tier as a label. It is not identity, and a change does not imply an account change.

## Disable, remove, and switch

- Disabling the account stops refresh and keeps the last observation paused. The helper is independent of BaboJUPulse, so it keeps writing while the app is closed or the account is disabled. Re-enabling or restarting reads the latest snapshot and preserves its original value-content and last-receipt times; time spent disabled is not treated as fresh evidence.
- Removing the account stops refresh, invalidates the capture generation, deletes the owned marker and snapshot, and then removes the local account. A running old helper cannot recreate a removed snapshot because its marker is gone.
- If enrollment or removal reports incomplete cleanup, retry removal before enrolling again. The configuration keeps the capture reference until owned cleanup succeeds, and a later enrollment cannot overwrite that reference. If the saved capture reference itself is unreadable or does not match the named generation and context, removal reports incomplete cleanup instead of scanning the capture root or claiming success. Repeated retries cannot succeed until the named target is resolved or the offending state is handled. The app-owned capture root is `%LOCALAPPDATA%\BaboJUPulse\antigravity`; if you choose manual recovery, remove only the GUID-named generation directory for the account you are removing, never the whole tree when another account or unrelated file is present. Under the current one-account scope, every GUID-named directory under that root is app-owned capture state, so removing all of them is safe when no other BaboJUPulse account is configured; non-GUID files and directories are unrelated and must be retained. This does not involve Antigravity settings, provider credentials, or auth files.
- Removing the account does **not** edit Antigravity settings. Remove the forwarding command from your own `statusLine` configuration and delete the helper file if you no longer need them.
- If Antigravity disables the status line after 30 consecutive failures, BaboJUPulse shows waiting or stale data. Run `/statusline enable` to retry.
- To switch account emails, stop old sessions, remove the BaboJUPulse account, enroll again with the intended email, and install the new forwarding command. A different email never rebinds automatically.

## Limits

The marker, keyed comparison material, producer marker, and snapshot rely on the current Windows user's local-profile access controls. They are not credentials or authentication proofs and do not protect against same-user malware, debuggers, process injection, administrators, or copied profiles. The keyed email comparison is a local equality check; it does not expand helper access to provider credentials, auth files, tokens, or the existing protected binding key.

The status-line payload has no backend sample timestamp. Local receipt and value-content receipt are the only conservative value ages. Concurrent conversations for the same account can report different cached values and backend order is not proven. `remaining_amount` has no documented unit and is not shown. Bucket IDs are opaque; no model group or window duration is inferred. AI credits and reset credits are not part of this quota payload. The active `agy usage` command is not used for automatic polling.
