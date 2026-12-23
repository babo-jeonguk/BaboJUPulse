# ADR-0020: Claude Code setup diagnosis

- **Status:** Accepted
- **Date:** 2026-12-23
- **Deciders:** Maintainer
- **Amends:** [ADR-0018](0018-bundled-claude-code-helper-and-setup-receipt.md) in part: the app may read the user-level `statusLine` while setup is open.
- **Related:** [ADR-0009](0009-claude-code-passive-capture.md), [ADR-0013](0013-claude-code-independent-capture-contexts.md)

## Context

[ADR-0018](0018-bundled-claude-code-helper-and-setup-receipt.md) shows setup steps and a receipt check, but the screen can stay at `Waiting` without saying why. A saved command from an earlier enrollment is ignored by the helper. A saved command that Windows Claude Code has not run yet looks the same. Claude Code inside WSL uses another configuration folder. These cases need different next steps.

The maintainer decided to show the exact current situation, for the user's convenience, without adding explanatory prose. The screen keeps teaching through placement, size, and color. An exact answer needs one change to ADR-0018: while the setup screen is open, the app reads the user-level `statusLine` of the declared configuration folder. It never writes the file.

## Decision

### Setup diagnosis

While the Claude Code setup steps are visible, `ClaudeCodeSetupWatch` runs one non-overlapping loop about every two seconds, off the UI thread. Each tick reads the account's own setup receipt. Only when the receipt is not `Received` does it inspect the declared folder's `settings.json`. It reports one immutable sample for every confirmed tick and ends at the first receipt or on Stop. The view skips `Show` when the guide is unchanged, so equal samples are not announced twice. The watch starts when the window is loaded on reopen. After Stop, the cancellation token is checked before and between the receipt read and the settings read, so no new settings read may start.

The inspector reads only the top-level `statusLine` member. It refuses a settings path that is itself a directory or a reparse point. A linked parent folder is allowed, because the user declared that folder. It opens one handle with read access and read/write/delete sharing, checks the path attributes again before reading any content, reads at most 256 KiB plus one byte, accepts one UTF-8 byte order mark, and rejects invalid UTF-8, other encodings, comments, trailing commas, trailing data, a root that is not an object, nesting deeper than 64, duplicate `statusLine` names including escaped spellings, duplicate or non-string `command`, a `command` with no `type`, and a `type` other than `"command"`. Claude Code documents `statusLine` as an object with `type` set to `"command"` and a `command` string; the other fields are called optional. Unrelated duplicate names are ignored. Unrelated values are skipped and never materialized as strings.

The result is one closed state: `NoFile`, `NoStatusLine`, `EmptyObject`, `CurrentCommand`, `OldCommand`, `OtherStatusLine`, `Invalid`, or `Unreadable`. Only that state leaves the inspector. A missing file in an existing folder or an empty or whitespace-only file is `NoFile`. A missing folder, a settings file that is itself a link, a directory, an oversized file, and I/O, sharing, or access failures are `Unreadable`.

A separate pure matcher classifies the decoded command. `CurrentCommand` means the decoded command equals the setup command, or names the same helper path (case-insensitive) and the same two GUIDs in a form the app itself generates: the plain path form, whose path token must itself use forward slashes because an unquoted backslash path is altered by Git Bash, or the `powershell -NoProfile -Command "& '...' ..."` form, whose single-quoted literal has real separators so backslashes are folded for comparison. `OldCommand` means the whole command is a literal single invocation of a file named exactly `BaboJUPulse.ClaudeCode.StatusLine.exe` with `--capture` and `--context` GUIDs, but another enrollment, path, or quoting/backslash spelling. An unquoted path is a literal drive-letter path of only plain helper-command characters plus the backslash; everything else, such as `*`, `?`, `[`, `{`, `~`, `%`, `!`, `#`, or `=`, is `OtherStatusLine`. In the quoted and PowerShell forms, only text literal in both Git Bash and PowerShell is `OldCommand`: a double-quoted path that either shell expands or that ends its string, such as `$`, `!`, or a backtick, or a backslash that one shell consumes, and the outer double-quoted PowerShell wrapper with the same expansion, are `OtherStatusLine`, not a literal invocation. Wrappers, pipelines, operators, extra tokens, and scripts are `OtherStatusLine`. The matcher never opens or stats a path found in the file.

A tick that turns a previously valid state into `Invalid`, `NoFile`, or `Unreadable` waits for a second consecutive failure tick before showing the file state, because editors can write a file in two steps; two consecutive failure ticks confirm the latest one even when they alternate. A `Conflict` or `Unavailable` receipt is reported at once with the last confirmed settings state, or with null when none exists, while the file transition is still confirmed. A received receipt always wins over the file state. The setup screen shows these pill labels and tones:

| State | Label | Tone |
| --- | --- | --- |
| Before the first check | `Checking` | Neutral |
| No file, no `statusLine`, or empty object | `Not saved yet` | Neutral |
| Old command or another helper path | `Old command` | Caution |
| Another `statusLine` | `Other status line in use` | Caution |
| Not a JSON object or ambiguous `statusLine` | `Fix settings.json` | Critical |
| File cannot be read | `Can't read settings.json` | Caution |
| This enrollment's command | `Saved. Run Claude Code` | Accent |
| First data received | `Connected` | Healthy |
| Existing conflict or unreadable capture | Unchanged | Unchanged |

An account without a declared configuration folder keeps the manual setup path with `Waiting`.

The copy text and paste title follow the state. `NoFile` copies a complete document. `EmptyObject` copies one entry without a trailing comma to paste between `{` and `}`. `NoStatusLine` copies one entry with a trailing comma to paste after the first `{`. `OldCommand` copies the forwarding command as one JSON string literal, shown after `"command":`, to replace the old value. `OtherStatusLine` copies the bare command for the user's own wrapper and keeps the existing script hint. `Invalid` offers nothing to copy and points at the file. `Unreadable` and an account without a declared folder have an unknown layout: the screen offers the choices `Empty file`, `Has settings`, and `Has statusLine`, with nothing preselected, no text to copy, and Copy disabled until a choice is made. `Empty file` copies a complete document under `Replace everything in the file and save`; `Has settings` copies one entry with a trailing comma to paste after the first `{`; `Has statusLine` copies the bare command for the user's own wrapper and keeps the script hint. Changing the choice resets copy progress, and a known file state clears the choice and wins. `CurrentCommand` shows the finished title `Saved in settings.json`, marks copy and paste done without a click, and makes use current with nothing to copy. The `Already have a statusLine` checkbox is removed. The last step says to run Claude Code in Windows, not WSL. Only one primary button is shown and it matches the current step: for `Invalid`, and for `Unreadable` with a declared folder, step 2 is current with Open file primary; for `Unreadable` a choice makes step 1 current with Copy primary until copied and then returns to step 2; for an account without a declared folder, step 1 is current from the start.

An explicit Copy or Open file inspects the file again off the UI thread first. A small core `ClaudeCodeSetupSession` owns the guide for one screen and gives every watch tick and click inspection an increasing start number. Only the settings state is ordered against that number: an older result never changes `SettingsState`, while a newer state already known stays. A watch sample advances the settings order only when it contains a settings state; a receipt-only sample such as `Received` or one for an account without a folder does not. Receipts have their own order among watch samples, so a click cannot cause a receipt sample to be dropped; `Received` is final and always applies while the session is open, so `Connected` cannot be lost for good. For `Conflict`, `Unavailable`, and `Waiting`, the newer watch receipt wins. A click whose own inspection is older than an applied watch tick does not change state, but it is still classified against the click-time guide and the current guide. `Proceed` acts on the current guide's text, `TextChanged` shows the message, and `ShowUpdatedState` behaves as before. Only a closed or replaced session ignores the click. The click decision compares the re-inspected text with the text at click time, not the guide after an intervening watch report, so a state already painted by the watch still allows a copy or open when the text matches, and stops it when the text differs. If the text to paste changed, the screen shows the new text and does not copy or open, and says `The file changed. Copy the new text.` `Invalid` and `CurrentCommand` still only show the new state and allow Open file. Open file remains allowed for the other states. A late result after Clear, a new Render, or an account switch is dropped by the session token and closed state. A closed or reopened screen uses a new session, so an old result cannot affect the same account shown again.

The watch task is observed. An unexpected receipt-read exception keeps the last shown state; an unexpected settings-read exception reports `Can't read settings.json`; both retry on the next tick. Exception text is never shown or logged.

### Reopening setup

An enabled Claude Code **Account** whose completed read returned `NotAvailable` with no retained observation shows `Not connected` in the **Tray Popup** and offers `Finish setup`. Before the first read, and for disabled, stale, conflict, context, binding, and other failure states, the existing row status and actions stay. A receipt without quota windows counts as received.

`Finish setup` shares the Add account gate and opens the same window shell in a setup-only mode for the clicked **Account**, with the same command and GUIDs from its committed record. It skips provider selection, availability, and submission. It does not enroll again, generate an identifier, roll back, activate, refresh quota, change configuration, or change settings. If the record is gone or is no longer a Claude Code account, it opens nothing. On reopen, the shell heading names the task and shows the account alias instead of `Account added`; if setup is unavailable for the record, it shows the alias and `Setup command unavailable.`, while the Add flow keeps `Account added; setup command unavailable.`. Done, Escape, the close button, and shutdown close it as in the Add flow and stop the watcher.

## Privacy contract

Only the closed state leaves the inspector. File content, the found command, its identifiers, and its path are never shown, stored, logged, or put into an exception message. Exception text from a reader is never shown or logged. A path found in the file is never opened or stat-ed. The file is read only while the setup screen is open and visible, and Stop prevents a new settings read from starting. Enrollment and the regular quota refresh do not read it. The app does not write settings, create files or directories, run the helper, run a script named in the file, contact a provider, or read a settings file that is itself a link when checked. A project, managed, or WSL configuration is not scanned. Copy and Open file remain explicit clicks, and copying is not proof that the user saved anything.

## Alternatives considered

- **Keep `Waiting` and add more help text.** Rejected. It still does not distinguish an old command, an unsaved command, another status line, and a broken file.
- **Have the helper report setup telemetry.** Rejected. The helper runs only after Claude Code invokes the status line, so it cannot explain why the command is missing, old, or replaced. It also adds state and crosses the privacy boundary for a setup-only question.
- **Watch every Claude folder.** Rejected. The account declares one folder. Reading other folders would widen the privacy scope and guess another account's configuration.
- **Write `settings.json` for the user.** Rejected, for the reasons in ADR-0009. The user keeps control of the file and can review the paste.
- **Scan WSL configuration folders.** Rejected. WSL is out of scope. The screen instead tells the user to run Claude Code in Windows.

## Consequences

### Positive

- The screen names the exact situation and the next action in a few words.
- Copy and paste text fits the file, including replacing an old command with one JSON string literal.
- Received data still wins, and the setup view never writes or executes anything.

### Negative

- While setup is open, the app reads a bounded part of one file it previously did not read.
- A two-step editor write can delay a failure label by one check interval.
- The state can change again after the last check; the screen still describes only what the file said at that check.

### Risks and limits

- A project or managed status line can still suppress the user command. Setup does not inspect those layers.
- An unreadable or partly written file can stay unknown for one tick because of the two-step confirmation.
- A file larger than 256 KiB is treated as `Unreadable` rather than parsed partially.
- The link check covers only `settings.json` itself. When a parent folder is a link, the screen reports on the file that the link leads to.
- The inspector checks the path attributes before opening and again before reading, but does not hold a native no-follow handle across the checks. A swap exactly between those checks is not excluded. That is accepted because only a process with the same user rights could perform it, such a process could read the target itself, and only the closed state leaves the inspector anyway.
- A missing, removed, or unusable capture marker is `Malformed`, so a capture row shows `Malformed` and the setup receipt is `Can't read this account's capture.` instead of showing `Not connected` or waiting for a first receipt. Only a completed read of a valid marker that confirms the snapshot is absent is `NotAvailable`. A file lock that cannot be acquired is `Transient`, so a capture row shows `Retrying` instead of `Not connected`; the setup receipt waits without a pill error.
- Windows runtime behavior, including Notepad save timing, real file sharing, and screen-reader announcements, needs manual acceptance.

## References

- [Issue #113](https://github.com/babo-jeonguk/BaboJUPulse/issues/113)
- [ADR-0009](0009-claude-code-passive-capture.md), [ADR-0013](0013-claude-code-independent-capture-contexts.md), and [ADR-0018](0018-bundled-claude-code-helper-and-setup-receipt.md)
- [Claude Code status line](../claude-code-statusline.md) and [Architecture](../architecture.md)
