# Claude Code status line forwarding

BaboJUPulse can show the two subscription quota windows that Claude Code reports through its documented status line. The source is passive: BaboJUPulse reads a bounded local snapshot produced by a helper that ships with the app and that Claude Code runs. It does not start Claude Code, make a model request, read credentials or transcripts, or edit Claude settings. While the setup screen is open, it checks only the user-level `statusLine` in the declared folder's `settings.json` and never writes the file ([ADR-0020](adr/0020-claude-code-setup-diagnosis.md)).

This is an **unverified local capture context**, not a verified subscription identity. The status-line payload has no stable account identifier and no backend source timestamp. A value received again is not necessarily a new backend sample.

Each BaboJUPulse Claude Code Account declares one existing configuration directory that you use as `CLAUDE_CONFIG_DIR`. The directory is a routing and collision guard only. Enrollment and refresh do not read its settings, credentials, or contents. While setup is open, the setup screen reads only the top-level `statusLine` in that folder's `settings.json`, read-only and bounded, and never writes it. Distinct directories are local contexts, not proof of distinct subscriptions. A copied command, a wrapper that broadcasts one payload to several helpers, a shared environment credential or keyless Console login, a project or managed status line, or a same-directory login change can defeat the intended routing.

## Before you start

- Use a Windows-native Claude Code installation.
- For each Account, create or choose a separate existing configuration directory and launch Claude Code with `CLAUDE_CONFIG_DIR` set to that directory. Sign in to the intended local context there. Do not create, copy, or edit credentials automatically.
- Enroll the Claude Code account in the BaboJUPulse **Tray Popup**, select that existing configuration directory, and consent to the local capture setup. Additional Accounts must select a different existing directory. Reusing the same effective directory is rejected even through case, trailing separators, junctions, symbolic links, drive substitution, or supported short-name aliases.
- After enrollment succeeds, the same Add account window shows `Finish Claude Code setup` with that Account's exact forwarding command. Copy writes exactly the text shown. The forwarding command must name that Account's generation and context. Missing setup metadata shows that no command is available instead of the steps; Done closes the setup without changing the enrolled Account.
- An enabled Claude Code Account that has never received status line data shows `Not connected` in the **Tray Popup** after a completed read returns no data and there is no retained receipt. Its row offers `Finish setup`, which opens the same setup screen in the same window shell for that Account with the same command and GUIDs. The heading is `Finish setup` with the account alias; it never says `Account added`. If setup is unavailable for that record, it shows the alias and `Setup command unavailable.`. It skips provider selection and does not add, remove, activate, refresh, or change the Account or its settings. Before the first read after start, the row keeps its existing status, and disabled, stale, conflict, context, binding, and other failure states keep priority. A receipt without quota windows counts as received, a held capture lock is transient (`Retrying`) rather than `Not connected`, and a missing or unusable capture marker is `Malformed` rather than `Not connected` or `Finish setup`. Done, Escape, the close button, and shutdown close the reopened screen and stop its watch.
- Keep one active forwarding producer per local context. The first Claude Code session observed after enrollment is selected for local ordering. A new session, a second concurrent session, or `/clear` is a different producer. If it reports different values, BaboJUPulse shows the account as conflicted instead of choosing one session's cached value. Use one ordinary session at a time, or remove and re-enroll before switching sessions.
- Stop old Claude Code sessions, remove and re-enroll the account, and install the new forwarding command before switching accounts, organizations, or configuration directories. A same-directory change is not detectable.
- Only forward from the context you intend to monitor. Never forward a colleague's or another account's session into this enrollment.
- An older Claude Code Account enrolled before configuration directories were supported has no declared context. It remains usable alone. Remove and re-enroll it before adding a second Claude Code Account; BaboJUPulse does not infer a default directory.

## The helper

`BaboJUPulse.ClaudeCode.StatusLine.exe` ships in `helpers/claude-code/` beside the app. You do not start it: Claude Code runs it each time it updates the status line. Put the app in its final folder before setup, because the command contains the helper's full path. After moving the app, change that path in `settings.json`. Stop Claude Code sessions before replacing the app folder, because the helper file is in use while they run. A command that names a helper you placed yourself keeps working.

The helper:

- reads at most 64 KiB of status-line JSON from stdin;
- stores only `rate_limits.five_hour` and `rate_limits.seven_day` `used_percentage`, optional `resets_at`, a sanitized Claude Code version, the capture generation/context marker, an opaque local producer marker derived from the documented session ID, and local timing metadata;
- never stores the raw session ID, payload, path, prompt, transcript, or other private field;
- writes no stdout and performs no network, credential, authentication, or inference operation.

## Install it in your Claude Code user settings

Open the Claude Code user settings for the configuration folder you selected for this Account (`CLAUDE_CONFIG_DIR`). Change only the user `statusLine` setting for that folder, not project or managed settings.

The setup screen builds the text for you and names the saved `statusLine` state:

- `Not saved yet`: the file is missing, the object is empty, or it has no `statusLine`. `NoFile` copies the complete document. `EmptyObject` copies one entry without a trailing comma to paste between `{` and `}`. `NoStatusLine` copies one entry with a trailing comma to paste after the first `{`. If the layout is unknown (`Unreadable` or no declared folder), choose `Empty or {}`, `Other settings`, or `Has statusLine` before Copy is enabled, as below.
- `Old command`: the file holds an old helper command or another enrollment's command. Copy gives the forwarding command as one JSON string literal, to replace the value after `"command":`.
- `Other status line in use`: another `statusLine` is configured. Copy gives only the bare command, to run from your own wrapper as described below. After Copy, the paste step points at your script and no setup button is primary; Open file remains a secondary action for the declared settings file only.
- `Fix settings.json`: the file is not an object, has an ambiguous `statusLine`, or has a conflicting shape such as a `command` without `type`. Nothing is copied; open the file and fix it.
- `Can't read settings.json`: the file is a link, a directory, too large, locked, or unreadable. Paste is current with Open file primary before a choice. The screen offers `Empty or {}`, `Other settings`, and `Has statusLine` choices with nothing preselected, no text to copy, and Copy disabled until a choice: `Empty or {}` replaces the whole file with the complete document under `Replace everything in the file and save`, which applies to a blank file and an existing empty object; `Other settings` inserts one entry with a trailing comma under `Paste after the first { and save`; `Has statusLine` copies the bare command under `Add to your status line script`. A settings choice makes Copy current and primary until copied, then returns to Open file primary until opened and finally to the manual paste step with no primary button; a `Has statusLine` choice makes Copy primary until copied and then shows the script paste step with no primary button. Changing the choice resets copy progress. A known file state clears the choice. The same choices are offered for an Account without a declared folder, where Copy is not primary until a layout is chosen.
- `Saved. Run Claude Code`: this enrollment's command is saved. Copy and paste show done without a click, the paste title is `Saved in settings.json`, and there is nothing to copy.
- `Connected`: status line data reached this Account. This is not verified subscription identity. All steps show done and no setup button is primary, regardless of the retained file state or choice.
- `Checking` before the first check, or `Waiting` for an Account without a declared folder.

1. **Copy** the text shown. The app reads only the top-level `statusLine` in that folder's `settings.json`, at most 256 KiB, while setup is open and visible. It refuses a `settings.json` that is itself a link or a directory, and rechecks that after opening. A linked configuration folder is allowed. It ignores the file's other values. It checks again when you copy and when you open the file; an older result does not change the saved state, and the action follows the newer state instead. If the text changed since the click, it shows the new text and asks you to copy again; it does not copy or open for you.
2. **Open file** opens that `settings.json` in Notepad. If the file does not exist, let Notepad create it. Paste and save. The app does not write the file or create a directory.
3. Run Claude Code in Windows, not WSL, with that configuration folder. The screen changes to **Connected** when the first status line data arrives. It does not verify the subscription.

If the app folder is on a network path without a drive letter, or its path contains `$`, a backtick, or curly double quotes, the screen asks you to move the app, because the status line shell interprets those characters. If the helper is missing, restore the complete app folder.

Example only. Use the path and the two values from your own command. If you already have other settings, add the entry rather than replacing the file.

Raw command:

```text
C:/Example/BaboJUPulse.ClaudeCode.StatusLine.exe --capture generation-1 --context context-1
```

The same value as a user `statusLine` setting:

```json
{
  "statusLine": {
    "type": "command",
    "command": "C:/Example/BaboJUPulse.ClaudeCode.StatusLine.exe --capture generation-1 --context context-1"
  }
}
```

Claude Code runs the command in Git Bash or PowerShell. PowerShell treats a quoted path as text rather than a program, so leave a plain path unquoted. If the path contains a space or any character other than ASCII letters, digits, `/`, `:`, `.`, `_`, and `-`, the setup screen wraps the command instead, doubling any apostrophe in the path:

```text
powershell -NoProfile -Command "& 'C:/My Tools/BaboJUPulse.ClaudeCode.StatusLine.exe' --capture generation-1 --context context-1"
```

Use forward slashes in the command string. Replace only the helper path with the full path to your `.exe`; leave the `--capture` and `--context` values from your Account unchanged.

### No existing status line

Add one `statusLine` command in the user settings for the configuration directory you selected for this Account. Replace `<forwarder-path>` in the example with the full path of the helper, and replace `<generation>` and `<context>` with the two values from this Account's displayed command. Keep your other settings. Do not install this command in another context's settings.

```json
{
  "statusLine": {
    "type": "command",
    "command": "<forwarder-path> --capture <generation> --context <context>"
  }
}
```

### Already have a status line: user-authored wrapper

Claude Code has one effective `statusLine` object. BaboJUPulse does not compose, replace, or restore it. If you already use a status line, do not replace it with the helper alone.

The status-line JSON arrives on stdin, and the command's stdout is what Claude Code renders as your status line. Write your own wrapper that reads that same status-line JSON input once, passes the same input to both the helper and your existing command, and keeps the existing command's stdout and options. Set `statusLine` to run the wrapper. The helper is silent and writes no stdout.

This PowerShell-shaped example is illustrative, not a claim that every existing command can be wrapped unchanged or that one wrapper works for every shell:

```powershell
$payload = [Console]::In.ReadToEnd()
$payload | & '<forwarder-path>' --capture '<generation>' --context '<context>'
$payload | & '<existing-status-line-script>'
```

Point the Claude `statusLine` command at your wrapper. Verify that your existing status line still renders as before and that BaboJUPulse moves from waiting to a received state. Do not replace a project, user, or managed status line automatically.

## Check that it is working and what the display means

Use Claude Code normally with `CLAUDE_CONFIG_DIR` set to the same folder. In the BaboJUPulse **Tray Popup**, look at this Account.

- **Waiting for status line data** means the account is enrolled but no valid snapshot has arrived. Run Claude Code normally with the forwarding command.
- **Status line data received; backend source time is unknown** means values were accepted. The shown value time is the local receipt of that value content, not a provider sample time. It does not tell you when the provider measured the value.
- **Stale** means the value-content age exceeded the starting 30-minute bound. The original value time is retained.
- **Expired** on a window means its reported reset time has passed. The old percentage is not shown as current and is never replaced by zero.
- **No subscription quota windows were reported** is a valid receipt, not an authentication failure and not zero.
- **Conflicting passive values** means a different Claude Code session reported a different cached value than the selected session. BaboJUPulse keeps the selected value unavailable and does not advance its value-content time. It recovers only when the retained value is reported again, or after you remove and re-enroll. A quiet period does not clear the conflict, and a delayed writer cannot overwrite a later receipt.
- **Does not match this unverified capture context** means the snapshot or marker is not from the enrolled generation. Remove and re-enroll; do not copy snapshots between accounts.
- **Context unavailable** means the declared configuration directory is missing, cannot be resolved, or conflicts with another Account. The record and its capture generation are retained. Restore the directory, or remove the Account and enroll again with an existing context. This is Account-local and does not pause the rest of the collection.

## PowerShell and Git Bash routing

Claude Code documents that status-line commands run through Git Bash when it is installed, otherwise through PowerShell. The documentation states that `powershell -NoProfile -File <forward-slash-path>` works under either router, so a PowerShell wrapper is the conservative choice. Direct executable paths need forward slashes and careful quoting.

Git Bash routing and backslash quoting were not verified on the maintainer host used for the passive-source research. Treat the direct-command form as untested until you confirm it in your own installation. A project or managed status line can override or suppress the command; BaboJUPulse then shows waiting or stale data rather than claiming a capture.

## Multiple contexts

Use one BaboJUPulse Account per configuration directory and one forwarding command per directory. Each command names a different capture generation. The app rejects a second enrollment that resolves to the same physical directory, including a junction, symbolic link, drive substitution, or supported short-name alias.

A command that names generation A cannot write generation B's state; the marker mismatch is a silent no-op for the helper. Removing Account A deletes only A's named generation state and does not block on or modify B. A copied command placed in two directories, or a wrapper that sends the same stdin to several helpers, is not independent routing and can be mistaken for separate subscriptions. BaboJUPulse cannot detect that placement.

## Disable, remove, and switch

- Disabling the account stops refresh and keeps the last observation paused. The helper is independent of BaboJUPulse, so it keeps writing while the app is closed or the account is disabled. Re-enabling or restarting reads the latest snapshot and preserves its original value-content and last-receipt times; time spent disabled is not treated as fresh evidence.
- Removing the account stops refresh, invalidates the named capture generation, deletes the owned marker and snapshot, and then removes the local account. A running old helper cannot recreate a removed snapshot because its marker is gone. Another Account's generation and snapshot are not scanned or changed.
- If enrollment or removal reports incomplete cleanup, retry removal before enrolling again. The configuration keeps the capture reference until owned cleanup succeeds, and a later enrollment cannot overwrite that reference. If the saved generation or marker is unreadable or does not match the named Account, removal reports incomplete cleanup instead of scanning the capture root or deleting unrelated state.
- A configuration-save failure during enrollment does not create a capture marker, so it cannot leave an unreferenced capture directory behind.
- Removing the account does **not** edit Claude settings. Remove the forwarding command from that context's own `statusLine` configuration. Keep the helper that ships with the app, because other Accounts use the same file. Delete only a helper you placed yourself, once no other command names it.
- To switch accounts or contexts, stop old sessions, remove the BaboJUPulse account, remove its command from the old user settings, configure the new context, enroll again, and install the new forwarding command. Never reuse an old generation. A login change in the same folder can go undetected.

## Limits

The marker, producer marker, and snapshot rely on the current Windows user's local-profile access controls. They are not secrets or authentication proofs and do not protect against same-user malware, debuggers, process injection, administrators, or copied profiles. Local generation isolation prevents accidental old-command and removal races, and the opaque producer marker distinguishes local session writers for ordering. Neither proves which subscription produced a value, and a same-context account switch remains undetectable.

A same-user process can replace or repoint a declared configuration directory after the collision check and before Claude Code starts. BaboJUPulse does not pin the directory handle across the launch and does not defend against a malicious same-user process. Distinct directories are a routing and collision boundary, not a security boundary between users or processes. Shared environment credentials, keyless Console sign-ins stored outside the directory, and copied files can also unify contexts that the directory check treats as distinct.
