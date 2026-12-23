# ADR-0018: Bundled Claude Code helper and setup receipt

- **Status:** Superseded by [ADR-0023](0023-claude-code-direct-usage-read.md)
- **Date:** 2026-12-22
- **Deciders:** Maintainer
- **Amends:** [ADR-0009](0009-claude-code-passive-capture.md) in part: how the helper is distributed, and what setup shows. The user still installs the forwarding command.
- **Amended by:** [ADR-0020](0020-claude-code-setup-diagnosis.md) for setup diagnosis: the app may read the user-level `statusLine` while setup is open, and setup can be reopened.
- **Related:** [ADR-0013](0013-claude-code-independent-capture-contexts.md)

## Context

[ADR-0009](0009-claude-code-passive-capture.md) makes the user obtain, place, and choose a separate helper executable. In practice the setup screen did not make clear what the helper is, who runs it, where to paste the command, or whether it worked. The regular quota refresh runs about every ten minutes, so it cannot answer the last question while the user is still looking at the screen.

## Decision

### Bundled helper

The app build and publish place the existing self-contained Windows x64 helper at `helpers/claude-code/` beside the app. Setup names that file in the command. There is no helper picker. A missing helper, or an app folder whose path cannot be written safely for both status line shells, shows its own recovery text and no command.

The helper stays a separate silent console program. Claude Code runs it; the app never does. Commands that name an older, manually placed helper keep working, because the capture format and arguments are unchanged.

### Setup steps

The screen shows one text to paste: an entry to add, or a complete file when `settings.json` is missing or too short to hold any setting. The app decides this from whether the file exists and its length, and never reads the file. A link, or a file it cannot inspect, counts as holding settings. The app looks again when the user copies and when they first open the file; if the answer changed, the text must be copied again. A change after that is outside the app's view, so the step says to paste over an *empty* file. Only the user knows whether a `statusLine` already exists, so one checkbox switches the text to the bare command for their own script.

An explicit click opens the declared directory's `settings.json` in Windows Notepad, started by its full system path. The `.json` association is not used, because it can be missing or can run another program. The app does not create the file or a directory. Copying and opening are recorded only as clicks, never as proof that the user saved anything.

### Setup receipt

While the setup screen is open, the app reads that account's own capture about every two seconds, under the existing lock and validation. The first accepted payload shows `Connected` and ends the check. Closing the screen also ends it.

`Connected` means only that status line data reached this enrollment. It is not a verified subscription, a current quota, or proof of which command sent it. A payload without quota windows counts, because Claude Code reports none before its first response. The check contacts no provider, and does not publish an observation, change the refresh schedule, or raise a notification.

## Alternatives considered

- **Copy the helper to a per-user folder.** Rejected. It would survive moving the app, but adds an install step, version ownership, replacement of a file that is in use, and leftovers after removal.
- **Let the app executable act as the helper.** Rejected. Every status line update would start the WPF app and depend on its single-instance and output behavior.
- **Ask the user what the file holds.** Rejected. A choice between settings, empty, and existing status line asked for facts the app can mostly infer from the file length.
- **Edit `settings.json` for the user.** Rejected, for the reasons in ADR-0009.
- **Embed a digest of the helper in the app.** Rejected for now. It would detect a helper that was replaced or mixed on its own, but not a replaced app folder or a later change, and it couples the two builds. The app checks only that the file exists, so the user must keep the app folder complete and protected from other writers.
- **Keep a manual helper picker as a fallback.** Rejected. An incomplete app folder should be restored, not worked around with an unknown executable.
- **Reuse the regular refresh for setup.** Rejected. Its interval is too long, and shortening it would change quota behavior for every account.

## Consequences

### Positive

- Setup needs no executable hunt, and shows when it has worked.
- Settings stay entirely under the user's control.

### Negative

- Each app build and publish carries a helper of about 75 MB, and the first build also publishes it.
- Moving the app folder breaks the installed command. Setup cannot be reopened yet, so the user edits the path in `settings.json`, or removes and adds the account again.
- The helper file is in use while Claude Code runs it, so an update must wait until those sessions stop.

### Risks and limits

- Notepad availability, its prompt for a missing file, and Git Bash invocation have not been verified on every supported Windows version.
- A file of blank space, or an empty object with extra line breaks, gets the text for a file with settings. The trailing comma then has to be removed; the user guide says so.
- Paths with spaces run through `powershell`, found on the normal search path of the status line shell.
- `Connected` does not prove which executable wrote the data.
- Two builds of the app at the same time in one source tree share the helper staging folder and are not supported.
- A project or managed status line can still suppress the command. Setup then stays at `Waiting`.
