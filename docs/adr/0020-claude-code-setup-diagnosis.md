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

While the Claude Code setup steps are visible, `ClaudeCodeSetupWatch` runs one non-overlapping loop about every two seconds, off the UI thread. Each tick numbers the iteration and reads the account's own setup receipt on the worker. It delivers that receipt through the owner dispatcher before admitting any settings read, so a slow file read cannot delay a known receipt. Only when the receipt is not `Received` does it request a settings start from the session on the worker immediately before inspecting the declared folder's `settings.json`; on `Received` it skips the file and ends. The watch holds no published facts, no last sample, and no pending failure: it only reads and delivers separate receipt and settings observations, and ends at the first `Received` receipt or on Stop. A receipt-read failure is not an observation and retries next tick with a tick gap; a settings-read failure is classified as `Unreadable` with that start; unexpected scheduler or delivery failures keep the last guide and are observed without showing exception text. The watch starts when the window is loaded on reopen. After Stop, cancellation and session closure are checked before the receipt read, before admitting the settings read, and inside a queued click worker before opening, so no new settings read may start; a read already admitted may finish.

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

One `ClaudeCodeSetupPastePlan` supplies the edit operation, exact text, and paste title together for each state or manual choice; the brace, command-key, and script hints derive only from the edit operation, and compatibility compares the edit destination and ordinal text rather than the title. `NoFile` copies a complete document. `EmptyObject` copies one entry without a trailing comma to paste between `{` and `}`. `NoStatusLine` copies one entry with a trailing comma to paste after the first `{`. `OldCommand` copies the forwarding command as one JSON string literal, shown after `"command":`, to replace the old value. `OtherStatusLine` copies the bare command for the user's own wrapper and keeps the existing script hint. `Invalid` offers nothing to copy and points at the file. `Unreadable` and an account without a declared folder have an unknown layout: the screen offers the choices `Empty or {}`, `Other settings`, and `Has statusLine`, with nothing preselected, no text to copy, and Copy disabled until a choice is made. `Empty or {}` replaces the whole file with a complete document under `Replace everything in the file and save`, which applies to a blank file and an existing empty object; `Other settings` inserts one entry with a trailing comma immediately after the first `{` under `Paste after the first { and save`; `Has statusLine` copies the bare command for the user's own wrapper and keeps the script hint. Changing the choice resets copy progress, a known file state clears the choice and wins, and a file update resets copied and opened progress only when the edit destination or text is incompatible. `CurrentCommand` shows the finished title `Saved in settings.json`, marks copy and paste done without a click, and makes use current with nothing to copy. The `Already have a statusLine` checkbox is removed. The last step says to run Claude Code in Windows, not WSL.

`ClaudeCodeSetupGuide` exposes one `Stage` and one `Guidance` row. The guidance row carries the next action and the three step badges; the view derives the single primary button only by comparing the next action with Copy or Open file. The ordered stages are: `Waiting` for an unavailable setup or a declared file still checking (no action, all pending); `Connected` regardless of retained state or choice (no action, all done, and the neutral paste title `Paste and save` when the file was not checked, invalid, or unreadable, because the first receipt ends the watch); `UseWindows` for `CurrentCommand` (use current, copy and paste done); `ChooseLayout` for no declared folder and no choice (copy step current, no primary button; the radio group is the action); `OpenFile` for `Invalid` or `Unreadable` with a folder and no selection (paste current, Open file primary); `Copy` for a copyable plan not yet copied (copy current, Copy primary); `OpenCopiedFile` for a copied settings edit with a declared folder not yet opened (paste current, Open file primary); `PasteInSettings` for a copied settings edit already opened or without a path (paste and use current, no primary button); and `PasteInScript` for a copied own-script plan, automatic or manual, whether a path exists or not (paste and use current, no primary button; the script hint names the destination). Connected and script paste have no primary button. Opening does not prove saving and copying does not prove pasting; only a received receipt completes setup. An explicit Open file remains available as a secondary action for a declared settings file, even when it is not primary, and never targets a script named in the file.

An explicit Copy or Open file remembers the guide shown at the gesture and inspects the file again off the UI thread. One `ClaudeCodeSetupSession` owns the guide, closed state, independent receipt order and committed settings order, and at most one pending watch failure for one screen; it never holds its state gate while calling a reader, the dispatcher, the clipboard, or the editor, and only workers wait for the separate read gate. Watch and click reads of one session run one at a time on workers, and each takes its increasing settings start number immediately before it reads. The number therefore gives the order in which the file was read, never the order of gestures, so a click that finds a newer file cannot lose to a watch read that ran before it. A read that is still waiting when the session closes does not run. Receipts have their own order: a newer `Waiting`, `Conflict`, or `Unavailable` receipt applies immediately, `Received` wins even when older than a nonterminal receipt and is sticky for the session, and receipt observations never advance the settings order. Settings observations commit only when their start is newer than the committed settings order, even when the value equals the displayed state. After a confirmed valid state, the first watch read of `NoFile`, `Invalid`, or `Unreadable` is held as pending without publishing a fact or moving the committed order; the next consecutive watch tick (tick adjacency, not wall time) commits its actual kind, and a valid read or a missed file tick breaks the streak. With no prior confirmed valid state, the first failure publishes immediately except that an existing `Conflict` or `Unavailable` receipt at startup holds the first failure until the next consecutive tick; a transition from an already-published failure also publishes immediately. A click is never debounced: a click read newer than the committed order commits its actual kind immediately, discards an older pending candidate when its start is newer than the pending start, and never rolls back a newer committed state. A click is resolved by a pure effect: closed or invalid token, or a wrong route, is `NoAction`; a changed settings state whose new plan has different text to copy shows `The file changed. Copy the new text.` without a side effect; a current plan without copy text, such as `Invalid`, `CurrentCommand`, `Unreadable` without a choice, or an unknown layout after `Received`, is only shown, because its stage already says what to do, so Copy does nothing and an explicit Open still opens the declared file; a receipt or a new layout choice alone is never reported as a changed file; a compatible Copy acts only when the current plan has copy text, and an explicit Open targets only the declared settings file and is never gated on being primary. An older click still resolves against its click-time plan and the current guide. A late result after Clear, a new Render, or an account switch is dropped by session identity and the closed state; MarkCopied, MarkOpened, and ChooseLayout are no-ops on a closed session. A closed or reopened screen uses a new session, so an old result or click token cannot affect the same or another account shown again.

The watch task is observed. A receipt-read exception keeps the last guide without inventing receipt or file facts; a settings-read exception is classified at the file-read boundary as `Unreadable` with that start and follows normal watch debounce or immediate click rules; both retry next tick. Lifetime cancellation is silent. Unexpected scheduler, delivery, or loop failure keeps the last guide, ends and observes the failure without exception text, and never fabricates diagnosis.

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
