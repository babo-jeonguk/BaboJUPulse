# Claude Code status line forwarding

BaboJUPulse can show the two subscription quota windows that Claude Code reports through its documented status line. The source is passive: BaboJUPulse reads a bounded local snapshot produced by a helper that the user installs manually. It does not start Claude Code, make a model request, read credentials or transcripts, or edit Claude settings.

This is an **unverified local capture context**, not a verified subscription identity. The status-line payload has no stable account identifier and no backend source timestamp. A value received again is not necessarily a new backend sample.

## Before you start

- Use a Windows-native Claude Code installation.
- Enroll the Claude Code account in the BaboJUPulse **Tray Popup** and consent to the local capture setup.
- Copy the capture generation and context marker shown after enrollment. The forwarding command must name that generation.
- Keep one local context and one active forwarding producer. The first Claude Code session observed after enrollment is selected for local ordering. A new session, a second concurrent session, or `/clear` is a different producer. If it reports different values, BaboJUPulse shows the account as conflicted instead of choosing one session's cached value. Use one ordinary session at a time, or remove and re-enroll before switching sessions.
- Stop old Claude Code sessions, remove and re-enroll the account, and update the forwarding command before switching accounts, organizations, or configuration directories. A same-context change is not detectable.
- Only forward from the subscription you intend to monitor. Never forward a colleague's or another account's session into this enrollment.

## Install the helper

Build or obtain `BaboJUPulse.ClaudeCode.StatusLine.exe` from the repository's self-contained Windows publish. Place it in a directory you control. The helper:

- reads at most 64 KiB of status-line JSON from stdin;
- stores only `rate_limits.five_hour` and `rate_limits.seven_day` `used_percentage`, optional `resets_at`, a sanitized Claude Code version, the capture generation/context marker, an opaque local producer marker derived from the documented session ID, and local timing metadata;
- never stores the raw session ID, payload, path, prompt, transcript, or other private field;
- writes no stdout and performs no network, credential, authentication, or inference operation.

### No existing status line

Add one `statusLine` command in your own Claude settings. Replace the placeholders with the helper path and the values shown after enrollment. Use forward slashes in the command string.

```json
{
  "statusLine": {
    "type": "command",
    "command": "\"<forwarder-path>\" --capture <generation> --context <context>"
  }
}
```

### Existing status line: user-authored wrapper

Claude Code has one effective `statusLine` object. BaboJUPulse does not compose, replace, or restore it. If you already use a status line, write your own wrapper that forwards the same stdin to both commands and preserves your existing stdout and options. This PowerShell-shaped example is illustrative, not a claim that every existing command can be wrapped unchanged:

```powershell
$payload = [Console]::In.ReadToEnd()
$payload | & '<forwarder-path>' --capture '<generation>' --context '<context>'
$payload | & '<existing-status-line-script>'
```

Point the Claude `statusLine` command at your wrapper. Verify that your existing status line still renders as before and that BaboJUPulse moves from waiting to a received state. Do not replace a project, user, or managed status line automatically.

### PowerShell and Git Bash routing

Claude Code documents that status-line commands run through Git Bash when it is installed, otherwise through PowerShell. The documentation states that `powershell -NoProfile -File <forward-slash-path>` works under either router, so a PowerShell wrapper is the conservative choice. Direct executable paths need forward slashes and careful quoting.

Git Bash routing and backslash quoting were not verified on the maintainer host used for the passive-source research. Treat the direct-command form as untested until you confirm it in your own installation. A project or managed status line can override or suppress the command; BaboJUPulse then shows waiting or stale data rather than claiming a capture.

## What the display means

- **Waiting for status line data** means the account is enrolled but no valid snapshot has arrived. Run Claude Code normally with the forwarding command.
- **Status line data received; backend source time is unknown** means values were accepted. The shown value time is the local receipt of that value content, not a provider sample time.
- **Stale** means the value-content age exceeded the starting 30-minute bound. The original value time is retained.
- **Expired** on a window means its reported reset time has passed. The old percentage is not shown as current and is never replaced by zero.
- **No subscription quota windows were reported** is a valid receipt, not an authentication failure and not zero.
- **Conflicting passive values** means a different Claude Code session reported a different cached value than the selected session. BaboJUPulse keeps the selected value unavailable and does not advance its value-content time. It recovers only when the retained value is reported again, or after you remove and re-enroll. A quiet period does not clear the conflict, and a delayed writer cannot overwrite a later receipt.
- **Does not match this unverified capture context** means the snapshot or marker is not from the enrolled generation. Remove and re-enroll; do not copy snapshots between accounts.

## Disable, remove, and switch

- Disabling the account stops refresh and keeps the last observation paused. The helper is independent of BaboJUPulse, so it keeps writing while the app is closed or the account is disabled. Re-enabling or restarting reads the latest snapshot and preserves its original value-content and last-receipt times; time spent disabled is not treated as fresh evidence.
- Removing the account stops refresh, invalidates the capture generation, deletes the owned marker and snapshot, and then removes the local account. A running old helper cannot recreate a removed snapshot because its marker is gone.
- If enrollment or removal reports incomplete cleanup, retry removal before enrolling again. The configuration keeps the capture reference until owned cleanup succeeds, and a later enrollment cannot overwrite that reference.
- A configuration-save failure during enrollment does not create a capture marker, so it cannot leave an unreferenced capture directory behind.
- Removing the account does **not** edit Claude settings. Remove the forwarding command from your own `statusLine` configuration and delete the helper file if you no longer need them.
- To switch accounts or contexts, stop old sessions, remove the BaboJUPulse account, configure the new context, enroll again, and install the new forwarding command. Never reuse an old generation.

## Limits

The marker, producer marker, and snapshot rely on the current Windows user's local-profile access controls. They are not secrets or authentication proofs and do not protect against same-user malware, debuggers, process injection, administrators, or copied profiles. Local generation isolation prevents accidental old-command and removal races, and the opaque producer marker distinguishes local session writers for ordering. Neither proves which subscription produced a value, and a same-context account switch remains undetectable.
