# Development

## Prerequisites

- Windows 10 version 2004 (build 19041) or later, or Windows 11.
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The repository pins `10.0.404` in `global.json`; newer patches in the same feature band are accepted.
- Git for Windows, or Git in WSL.
- [jq](https://jqlang.org/) 1.6 or newer for workflow-script Paseo parsing and the workflow tests.
- [ShellCheck](https://github.com/koalaman/shellcheck) 0.11.0 for workflow-script validation; 0.9.0 or newer is accepted. The CI documentation job installs the pinned 0.11.0 release.
- Optional: Visual Studio 2022 17.14+ with the **.NET desktop development** workload, or JetBrains Rider.

Linux and WSL can compile the Windows-targeted projects because `EnableWindowsTargeting` is enabled. They cannot run the WPF executable. Runtime checks require Windows.

## First setup

Windows PowerShell:

```powershell
./scripts/setup-dev.ps1
```

WSL or Linux:

```bash
./scripts/setup-dev.sh
```

Both scripts set `core.hooksPath` to `.githooks` and restore the solution. The hook enforces the commit convention and checks commit messages for local-only references. It is a local convenience, not a server-side guarantee: a contributor who has not run setup, or who uses `--no-verify`, is not stopped by it.

## Build and run

```powershell
dotnet build BaboJUPulse.slnx -c Release
dotnet run --project src/BaboJUPulse -c Release
```

The walking skeleton creates a **Tray Icon** and a compact **Tray Popup**. It has no startup main window and stays alive until Exit from the **Tray Icon** menu. CPU utilization and physical RAM are sampled independently about once per second; GPU utilization, dedicated GPU memory, and shared GPU memory are sampled about once every two seconds. Closing the popup does not stop sampling. The popup's Settings command opens one unified secondary **Settings** dialog for local Account order, opt-in local resource and quota notifications, and explicit opt-in current-user sign-in registration. The dialog stages edits in one draft: Account order previews in the popup, Apply validates and commits Account order, then notifications, then startup and stays open, explicit Cancel discards unsaved changes immediately and closes, and ordinary window dismissal (X, Escape, or Alt+F4) closes immediately when clean or asks once with Keep editing default before discarding dirty changes. Busy work blocks ordinary dismissal, and shutdown closes the owned prompt and Settings without waiting. Restore defaults stages defaults and writes nothing until Apply. Startup state is read from the documented current-user Run value and is never changed by Account-order or notification changes; notification preferences are stored in their own versioned file and apply after a successful commit. Windows may place the icon in the notification-area overflow.

The Claude Code forwarding helper is a separate silent console program. Publish it self-contained for Windows:

```powershell
dotnet publish src/BaboJUPulse.ClaudeCode.StatusLine/BaboJUPulse.ClaudeCode.StatusLine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

It shares the tested parser and snapshot contract with the Core adapter and is included in the solution build and CI publish step. Installation and coexistence are in [Claude Code status line](claude-code-statusline.md).

The Antigravity forwarding helper is a separate silent console program. Publish it self-contained for Windows:

```powershell
dotnet publish src/BaboJUPulse.Antigravity.StatusLine/BaboJUPulse.Antigravity.StatusLine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

It shares the tested Antigravity parser and snapshot contract with the Core adapter, compares the documented email with the enrollment-scoped keyed marker, and emits no stdout. Installation and coexistence are in [Antigravity status line](antigravity-statusline.md).

Only the latest result for each collector is queued for the UI. CPU/RAM readings not refreshed within the initial three-second freshness window, and GPU readings not refreshed within six seconds, are displayed as stale in both the popup and tooltip, while their original observation time and any explicit failure state are preserved. GPU utilization, dedicated memory, and shared memory keep independent availability and freshness. Exit stops UI delivery, requests cancellation, and waits up to two seconds for in-flight reads. A synchronous native read that outlives that grace period is reported as a timeout; cancellation cannot interrupt arbitrary P/Invoke, and its cancellation source and owned GPU resources are not released until the work finishes.

## Quality gates

Run these before opening a PR and after the final change:

```powershell
dotnet restore BaboJUPulse.slnx
dotnet format BaboJUPulse.slnx --verify-no-changes --no-restore
dotnet build BaboJUPulse.slnx -c Release --no-restore -warnaserror
dotnet test BaboJUPulse.slnx -c Release --no-build
```

| Gate | What it proves |
| --- | --- |
| `dotnet restore` | Package source pinning and transitive NuGet auditing |
| `dotnet format --verify-no-changes` | The tree matches `.editorconfig`; no formatting drift |
| `dotnet build -warnaserror` | Compiler, nullable, style, banned-API, complexity, and coupling checks pass |
| `dotnet test` | Behavior and repository/configuration invariant tests pass |

Do not format unrelated files. When formatting is needed, format only the files you changed and review the diff.

Required checks, suppression approval, analyzer changes, gate integrity, and enforcement limitations are defined in [Quality gates](agents/quality-gates.md). Do not duplicate or weaken those rules here.

## Workflow scripts

`scripts/workflow/` provides deterministic entry points for the mechanical parts of the development workflow. They require Bash, Git, and `jq`; `gh` is required for GitHub operations, ShellCheck is required for workflow-script validation, and Paseo is required only for workspace cleanup when the workspace is Paseo-managed. The individual commands above remain authoritative; the scripts sequence them and fail closed. A missing required command fails with an explicit dependency error instead of being treated as empty state.

| Script | Use |
| --- | --- |
| `scripts/workflow/workspace.sh prepare` | Verify the repository and issue, refresh `origin/main`, capture the base SHA, and detect an existing branch or worktree before a Paseo workspace operation. |
| `scripts/workflow/workspace.sh verify` | Verify the worktree, branch, base ancestry, current `origin/main` ancestry, and clean state after workspace creation. |
| `scripts/workflow/validate.sh slice` | Validate a completed slice with `--csharp`, `--config`, `--workflow`, `--docs`, or a combination. The staged snapshot is bound to the result; public content is always checked. |
| `scripts/workflow/validate.sh checkpoint` | Confirm that the committed checkpoint tree matches the validated tree, descends from the validated starting HEAD, and has a clean worktree. |
| `scripts/workflow/validate.sh targeted` | Run selected gates for iteration, for example `--format --build --test`, `--docs`, `--policy`, or `--workflow`. Build prerequisites are added automatically. Not completion evidence. |
| `scripts/workflow/validate.sh full` | Run restore, format, build, tests, repository-policy tests, documentation, public content, workflow ShellCheck, and workflow-script tests from a clean committed worktree. |
| `scripts/workflow/validate.sh docs` | Run documentation and public-content checks only. |
| `scripts/workflow/validate.sh range` | Verify and print a base-to-head review range, commit count, and diffstat. |
| `scripts/workflow/merge.sh inspect` | Read-only merge-readiness inspection against an explicit verified SHA. |
| `scripts/workflow/merge.sh execute` | Merge only after inspection passes, using the original verified SHA as `--match-head-commit`. It never deletes a branch; cleanup owns that decision. |
| `scripts/workflow/cleanup.sh inspect` | Read-only post-merge cleanup inspection, including effective repository identity, worktree, branch, workspace, agent identity, and Git query failures. |
| `scripts/workflow/cleanup.sh execute` | Verify repository and merge ancestry, retain unmerged local work, delete a safe same-repository remote branch with a lease, fast-forward local `main`, archive an ownership-verified Paseo workspace, remove a clean worktree, and delete the merged local branch. A fork or unverified PR head repository retains local branch, worktree, and workspace resources. A failed tracked, untracked, or ignored-content query blocks the affected destructive step. Use `--remove-build-output` only for fully reproducible generated output. |

Run `scripts/workflow/<script>.sh --help` for the exact options. `validate.sh` reports the repository, commit, snapshot or tree, checks, and results. Slice validation requires a staged snapshot whose worktree matches the index and has no non-ignored untracked files; full validation requires a clean committed worktree. Tests and policy checks run only after a successful restore and build in the same invocation, and dependent checks are skipped after a failed prerequisite. `workspace.sh` reports the base and head plus worktree cleanliness; `merge.sh` and `cleanup.sh` report the PR, SHAs, evaluated conditions, and final state. A failed required check exits nonzero; a concurrent HEAD, snapshot, index, or working-tree change during validation exits with status 3. Do not treat a script result as permission to skip review, documentation freshness, or a maintainer decision.

Complete a slice with:

```bash
git add <intended paths>
scripts/workflow/validate.sh slice --csharp --workflow
git commit
scripts/workflow/validate.sh checkpoint \
  --head <validated-head> \
  --tree <validated-tree>
```

Run `scripts/workflow/validate.sh full` from the final clean commit before review. The authoritative selection matrix and snapshot contract are in [Quality gates](agents/quality-gates.md#slice-completion-validation).

Run the scoped static check and the workflow-script tests directly:

```bash
bash scripts/check-workflow-shell.sh
bash scripts/test-workflow.sh
```

`check-workflow-shell.sh` runs ShellCheck 0.9.0 or newer with source following and the optional `check-extra-masked-returns` check (SC2312). `SC2310` was evaluated and is intentionally not enabled because the workflow helpers are invoked in conditions and return explicit statuses. It covers `scripts/workflow/*.sh` and `scripts/test-workflow.sh` only. The tests use temporary Git repositories and stubbed GitHub/Paseo commands; they never mutate GitHub or a real workspace. Git URL lookups are stubbed for local transport, while dedicated cases exercise real `git remote get-url` rewrite behavior and destination disagreement. Both commands fail explicitly when `jq` or ShellCheck is unavailable.


## Documentation validation

Run the documentation checks directly when you change Markdown, links, contributor guidance, or workflow documentation. They do not build the application:

```bash
bash scripts/test-check-documentation.sh
bash scripts/check-documentation.sh
```

The checker validates relative links, heading fragments, Git-ignored targets, local absolute paths, table shape, fenced-code closure, and the public-content policy. The repository-policy test invokes the same script, so there is one implementation of the rules. Policy and limitations are in [Quality gates](agents/quality-gates.md#documentation-validation).

The separate [documentation workflow](../.github/workflows/docs.yml) runs the same checks, the public-content tests, ShellCheck over the scoped workflow scripts, and the workflow-script tests on every pull request and push to `main`. It installs the pinned ShellCheck 0.11.0 release and requires `jq`; a missing dependency fails the job explicitly. It is not a branch-protection required check; the existing `build` workflow remains required and still runs on documentation-only commits.

## Tests

- `tests/BaboJUPulse.Core.Tests/` — pure product tests for display-preference validation, atomic save/reset, fallback, account-order reconciliation, fixed metric presentation and tooltip semantics, unified Settings draft, live preview, and sequential apply coordination, deterministic notification threshold, monotonic dwell and bounded gaps, discontinuity continuity, repeated and out-of-order samples, coalesced feed continuity markers, coherence of the resource and quota feed, hysteresis, rearm, cooldown, stale, unsupported, adapter-change, quota direction, zero, amount, expired, invalid-state, identity-change, generation-aware publication ordering and retained generation fences, coherent freshness snapshots, admission-time delivery revalidation, exact-current delivery revalidation, bounded-overflow, passive-content, observed-recovery, global-rate-limit, fair-selection, failed-sink, stopped-delivery, synthetic shell flag and buffer contract, and notification-preference validation, atomic save, invalid-byte retention, reset, and failed-commit behavior, popup and work-area placement, CPU, RAM, and GPU calculation, invalid and failure paths, GPU identity and per-engine aggregation, exact GPU memory bytes and percentage eligibility, saturation, stale retention and expiry with a deterministic clock, independent startup including synchronous blocking reads, same-collector non-overlap, bounded latest-value publication, cancellation, bounded shutdown with owned GPU resources, late-result suppression, quota window and banked-reset semantics, explicit provider-source, local-content-receipt, and acquisition-fallback time provenance, no-data and conflict outcomes, window expiry, keyed binding fingerprints, protected provider-secret enrollment/removal/rollback through in-memory and fault-injecting key stores, partial writes, failed deletions, configuration rollback failure, cancellation cleanup, account binding/rebind/removal and activation rollback, recoverable persisted-account adoption through the shared lifecycle including failed-enrollment, cancellation, and failed-rebind removal/retry/re-enrollment, read-only recovery without automatic repair or deletion for unreadable and ambiguous collections, version-2 migration for every authorization kind, per-account account-scoped collection mutation, duplicate-provider reservation, duplicate-ID and duplicate-capture-generation quarantine, cross-instance lost-update prevention, failed precommit write retention, concurrent multi-provider enrollment, independent multi-account runtime publication/removal, aggregate provider-operation bounds, and selected-account UI routing with duplicate aliases, successful-rebind monitoring continuity, and restart recovery, provider composition boundaries and the in-memory fake second provider through shared enrollment and activation, per-account refresh/backoff/suspension, timeout and generation safety, bounded replacement activation and deferral without overlapping reads, account-local retired-read isolation without blocking another account, and rebind validation, Codex protocol and lifecycle fixtures through a controlled child process, OpenCode Go HTTP and usage fixtures for meters, status mapping, redirects, bounds, timeout, cancellation, per-request credential deletion/replacement, and binding failure, Claude Code synthetic status-line parsing, opaque producer discrimination, legacy-snapshot producer migration, delayed-writer rejection, bounded atomic snapshot ordering, conflict and clock-rollback rejection, conflict recovery only by matching retained content, concurrent-writer serialization, generation/context mismatch, enrollment-before-marker ordering, failed-save and failed-cleanup recovery, re-enrollment blocking, old-command no-op after removal, Antigravity synthetic parsing of dynamic buckets, fractional and zero fractions, disabled and amount-only buckets, invalid resets and countdowns, duplicate/oversized/malformed input, keyed email comparison, missing identity, account mismatch without rebinding, A/B/A ambiguity, conversation rollover handoff, missing-producer ambiguity, delayed/equal writers, restart, empty receipts, removal, composition enrollment consent and intended-email validation, and real shared-lifecycle enrollment/waiting/restart, startup-registration command quoting/length/target classification, fake-registry absent/registered/stale/conflicting/unavailable outcomes, explicit enable/disable/repair/remove with no unwanted writes, typed read/write/delete/verification failure, cancellation before and after mutation, serialized settings-session shutdown, and duplicate-owner contention classification, and popup placement. They run on Windows and on Linux/WSL.
- `tests/BaboJUPulse.Codex.TestChild/` — a test-only fake app-server used by the Codex adapter tests. It is not a production adapter and is not shipped by the application.
- `tests/BaboJUPulse.ArchitectureTests/` protects repository and configuration invariants: target framework, no startup window, quality-gate settings, CI commands, analyzer configuration, source suppressions, documentation validation, local-only content, and ArchUnitNET dependency boundaries for the Core assembly, including separation of shared presentation from the Codex adapter.
- A bug fix needs a regression test that fails before the fix.
- Tests must not depend on machine load, GPU presence, network access, locale, or wall-clock time.

Run one test class while iterating:

```powershell
dotnet test tests/BaboJUPulse.ArchitectureTests -c Release --filter FullyQualifiedName~ProjectPolicyTests
```

Run the repository-policy subset used by the dedicated CI step:

```powershell
dotnet test tests/BaboJUPulse.ArchitectureTests/BaboJUPulse.ArchitectureTests.csproj -c Release --no-build --filter "Category=RepositoryPolicy" -- RunConfiguration.TreatNoTestsAsError=true
```

CI treats a test run with no matching tests as an error, so removing the policy tests cannot turn the gate into a silent pass.

Run the public-content checker and its synthetic tests directly:

```bash
bash scripts/test-public-content.sh
bash scripts/check-public-content.sh --tracked
```

The checker reports only a rule identifier, safe file label, and line number. It never prints the matching text.

## Contribution workflow

External contributors start at [CONTRIBUTING.md](../CONTRIBUTING.md). They may use any editor, IDE, or local workflow; Paseo and the internal agent orchestration are not required.

The internal sequence is defined in [Development workflow](agents/development-workflow.md): issue and readiness, isolated workspace, slice-based implementation, independent review, PR, documentation freshness review, and merge with cleanup. Branch naming, commit messages, publication, and local-only artifact rules are in [GitHub operations](agents/github-operations.md). Required validation and review gates are in [Quality gates](agents/quality-gates.md). The PR Summary and Merge Danger guidance is in [Pull request](agents/pull-request.md). Canonical product terminology is in [GLOSSARY.md](../GLOSSARY.md) and [Domain guidance](agents/domain.md).

## Windows-specific validation

- Run the app on Windows to verify startup, shutdown, DPI behavior, and host integration. The walking skeleton has no startup main window; find the **Tray Icon** in the notification area or its overflow and use its menu to open the **Tray Popup** or exit.
- Verify that CPU and physical RAM readings update independently at approximately one-second intervals, that GPU readings update approximately every two seconds, that closing and reopening the popup does not stop sampling, and that Escape, outside-focus dismissal, and Exit behave as specified.
- Verify unified Settings on Windows: confirm the popup always shows the four fixed metric tiles and CPU/RAM/GPU tooltip order with no metric visibility or ordering controls. Reorder Accounts with the drag grip, always-visible up/down arrows, and Alt+Up/Alt+Down while confirming the popup previews the staged order live, boundary arrows disable, focus and polite announcements work, and Apply, Cancel, X/Escape, and Restore defaults behave as specified with the selected **QuotaAccountId** and account actions preserved. Repeat with duplicate aliases, disabled or safe recoverable rows, a non-authoritative account snapshot with preserved unknown IDs, and add/remove/re-add flows. Exercise invalid or unsupported preference files and confirm fixed defaults plus a recovery warning while original bytes remain unchanged on unrelated Apply and on Restore defaults followed by Cancel. Confirm per-section recovery authorization: only an explicit change or staged Restore defaults for that section, committed by Apply, replaces or removes that section's file, Restore defaults itself writes nothing, and other recovering files stay byte-identical. Exercise a failed save with previous file and view unchanged. Confirm Notifications numeric fields and sliders stay synchronized, temporary blank or crossed thresholds show invalid amber styling and accessible help while blocking Apply, blur/Enter normalization works, master off dims and disables the alert area, category off dims and disables only its thresholds, and invalid thresholds restore to the last valid pair when switched off. Confirm the popup, unified Settings dialog, and affected enrollment dialogs stay inside the selected monitor work area at 100/125/150% and mixed DPI, short work areas, negative origins, and long Account lists, with keyboard focus and screen-reader labels usable. Confirm edits freeze during Apply, Apply stays open, and shutdown during an in-flight Apply starts no new writes and produces no late publication or dialog; an already-started durable write may finish without being published to the closing UI. Inject a failure in the notifications or startup section after an earlier section commits, and confirm the earlier committed section stays saved, later work stops, the remaining draft stays staged for retry, retry skips already-saved sections, and Cancel does not roll back a committed section.
- Verify the Settings visual polish on Windows: confirm the **Tray Popup** header shows only Settings and Close and Settings still opens the unified dialog; switch thumbs glide smoothly and snap when Windows client-area animations are disabled; inset focus cues stay hidden after pointer clicks and while typing in threshold editors, reappear after Tab or keyboard navigation/activation, and remain visible on any enabled focused control in high-contrast themes; each threshold editor reads as one control with an integrated non-interactive unit suffix while keeping selection, paste, caret, validation, and screen-reader names intact; moving one threshold slider never shifts the paired thumb while legal limits, invalid text projection, and synchronization remain correct; the footer shows a neutral "Unsaved changes" label only while staged changes are pending; Apply stays open and is disabled when there are no pending changes or thresholds are invalid, with tooltip precedence invalid, clean "No changes to apply.", then "Apply changes.", while Restore defaults stays enabled when clean; and Settings-only tooltips wrap all copy at a 340 DIP maximum width without clipping the notification summary, validation, startup, account, or error help.
- Verify the Settings footer, threshold pointer drag, and Start with Windows warning polish on Windows: confirm Restore defaults stays open and stages defaults without writing (account order defaults, notifications off with 90/85 and 10/15, Registered disables, Stale removes, absent has no intent, conflict/unavailable stay untouched) with Apply required and recovery warnings preserved until accepted writes; confirm the neutral "Unsaved changes" label is right-aligned beside Cancel/Apply; Cancel is an immediate discard-and-close action with no prompt even when dirty; header X, Escape, and Alt+F4 close immediately when clean, recovery-only, or error-only without pending intent, and when dirty (including invalid threshold text, staged defaults/repair/removal, declined startup confirmation, or remaining partial retry work) show the owned "Discard unsaved changes and close Settings?" prompt once with Keep editing as the default, initial, and Escape/cancel action and Discard explicit; only Discard closes without Apply or rolling back already committed sections, while Keep editing preserves draft, label, errors, previews, and retry state and restores the pre-prompt control when still valid, otherwise actionable Apply/Cancel/window, without overriding newer input or pointer-suppressed/keyboard-visible focus cues; busy and confirming states block ordinary dismissal without queueing, the first Escape cancels a threshold or account drag (including a pending grip), held Escape autorepeat is ignored until a fresh press, and duplicate X/Escape/Alt+F4 cannot queue a second prompt, and shutdown/stop dismisses a queued or open prompt without consent and closes Settings without waiting; confirm Apply commits without closing, a clean or recovery-only draft leaves Apply disabled and hidden-label consistent while errors and partial retry work remain distinguishable, and after busy Apply focus returns to Apply when it was focused and is still actionable, otherwise to Cancel, without overriding newer valid focus and while preserving pointer-suppressed or keyboard-visible cues; confirm pressing or dragging anywhere on a threshold slider's 20 DIP track jumps and continues across the fixed track through legal bounds and textbox synchronization while thumb-origin drag, keyboard/Home/End, and UIA remain native, partner thumbs stay stationary, and Escape ends only the drag; confirm the Start with Windows warning/error icons have 28 DIP hover targets with delayed tooltips and accessible help, the stale explanation is plain and sanitized, Repair stays an actionable disabled-until-valid slot, staging Repair replaces it with a stationary clock plus "Repair" in the same slot without immediate writing and moves focus to the toggle when disabled, turning the switch off or using Restore defaults stages a clock plus inert "Remove" label and turning it back on cancels removal without creating Repair, repeated Repair activation adds no second staged change or announcement, confirmation defaults to No, and decline/failure/verification states retain independent error help and clock only while intent remains with retry/error feedback; check light/dark/high contrast, 100/125/150/200% DPI, keyboard, and screen-reader use.
- Verify Windows sign-in startup only with explicit authorization and a disposable/test-owned registration. Confirm the feature is off by default, the Settings Start with Windows row reads without writing, and staging is discarded by explicit Cancel immediately or by a confirmed dirty window discard without writing; Keep editing preserves the staged intent and clean dismissal closes without writing; shutdown/stop closes Settings and any prompt without waiting. Confirm Enable creates the exact quoted current-user path value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, Disable is idempotent, and Windows Settings > Apps > Startup and Task Manager show the entry and respect a user disable. Confirm a normal sign-in launch creates the tray application without a main window, a manual launch during that startup exits without a second tray or monitoring host, and a moved/upgraded executable appears as a stale app-owned entry with warning and Repair; confirm Repair and stale removal each require a Yes/No confirmation defaulting to No before any write. Confirm a displayed stale value that is replaced by another value or kind before Repair/removal is rejected and the refreshed state is shown, a verification failure re-reads without auto-retry, and conflicting or malformed or unavailable values are preserved read-only with no raw registry, path, or exception text. Confirm a denied operation reports a sanitized failure, and Account-order and notification Apply/Cancel/Restore defaults plus application startup or Exit do not mutate the registry. Only disposable test cleanup removes the disposable test-owned entry; it must never remove a real user's entry. Do not modify a real user's actual startup settings during implementation or CI. Record individual unverified checks; a previous waiver does not transfer.
- Verify local notifications on Windows 10 and Windows 11 with a normal user and synthetic/disposable fixtures or authorized non-provider conditions. Confirm off by default, global opt-in, independent resource and quota categories, numeric field and slider synchronization, invalid styling and HelpText that block Apply until corrected or normalized, restoration of the last valid threshold pair when a category or notifications are turned off, master and category dim/disable behavior, Apply/Cancel/Restore defaults on a separate file, recovery from invalid or unsupported settings with original bytes preserved, and that Account-order and startup settings remain independent. Confirm actual tray delivery or record documented OS suppression, quiet time, title/body bounds, no forced focus or custom sound, click/dismiss behavior, Explorer restart, duplicate launch, DPI and keyboard use, multiple Accounts, shutdown without late delivery, and no lingering notification work. Confirm a continuously breached condition does not repeat, a stale, repeated, or out-of-order sample does not advance dwell or rearm it, a time jump preserves fired state without fabricating a recovery, GPU adapter change does not attach old state, quota consumed/remaining normalization, amount/missing/expired/disabled states, a changed or superseded generation does not deliver stale quota values, no false reset from elapsed time, no cross-account transfer, and no provider request from notification settings. Record whether a time-sensitive notification is discarded rather than displayed late when the shell cannot show it immediately. Do not change a real user's notification or focus settings during implementation or CI. If actual Windows acceptance is unavailable, record each unverified check and obtain explicit maintainer disposition on the exact reviewed head before merge.
- Confirm that the popup and tooltip stop presenting a reading as current when no new result arrives within its freshness window (three seconds for CPU/RAM, six seconds for each GPU metric), and that a new result restores the current value. Forcing an uncooperative native read usually requires fault injection and is not part of normal smoke testing.
- Compare CPU, RAM, and GPU readings with Windows tools approximately; exact Task Manager parity is not promised. Exercise one temporary CPU workload and one bounded GPU workload, confirm the readings respond, then let the workloads end.
- Verify GPU behavior on the available hardware: the adapter label, utilization response, dedicated used/capacity and any eligible percentage, shared bytes, a valid zero dedicated value on UMA, and an explicit unavailable or unsupported state when the one-adapter/one-node contract is not met. A saturated reading above 100 must remain visibly marked.
- Verify Codex quota only with explicit maintainer authorization for the exact Windows-native Codex executable and account context. Confirm the disabled-by-default state, the consent text, that no app-server starts before consent, add/confirm, alias, disable, rebind, and remove, the remembered account on restart, a real `account/read` plus `account/rateLimits/read` binding, popup quota windows and banked-reset count, last sync and stale display, manual refresh minimum age, and that Exit terminates the owned child. Confirm that replacement activation does not start a replacement read while the previous read is still outstanding; if the bounded grace expires, the popup shows the deferred state instead of overlapping reads. Record only sanitized status, version, latency, and observed field presence; do not publish private quota values, emails, user/workspace identifiers, or raw protocol output.
- Verify OpenCode Go only with separate explicit authorization and a suitable key entered through the local masked dialog. Confirm the disabled-by-default state, consent text and destination, alias labeling as unverified identity, one real usage GET, rolling/weekly/monthly field presence, reset times where supplied, missing plan/banked-reset/source-time behavior, manual refresh gating, disable/enable, restart, remove, Credential Manager cleanup, changed/missing key failure without a request, and safe retry after a non-cooperative read. Record only sanitized status, latency, and field presence; do not publish quota values, key prefixes, workspace identifiers, raw responses, or the actual key scope. Never request a key in chat and never use environment variables, command arguments, clipboard automation, or saved CLI credentials.
- Verify Claude Code passive capture only with separate explicit authorization for the exact subscription context and an ordinary user-initiated Claude Code session. Do not edit Claude settings automatically, read credentials or transcripts, or trigger inference to create a quota event. Confirm the unverified-context warning, explicit configuration-directory selection, manual forwarding-command installation in that context's own settings, a received snapshot after a normal status-line update, waiting before the first data, unknown source age, zero and fractional values, missing windows, reset expiry, stale retention, repeated identical receipts, one selected session, a different session's conflicting value shown as unavailable without advancing value age, two declared contexts with independent commands, duplicate-directory rejection including aliases where observable, legacy single-account operation, disable/enable, restart, rename, remove, sibling preservation, old-command no-op after removal, wrong-marker cleanup failure, enrollment cleanup recovery, and cleanup. Use [Claude Code status line](claude-code-statusline.md) for installation and coexistence guidance. Record only sanitized field presence, CLI version, status, timing, and verified cleanup; do not publish quota values, identifiers, raw payloads, or local paths.
- Verify Antigravity passive capture only with separate explicit authorization for the exact account context and an ordinary user-initiated Antigravity CLI session. Do not edit Antigravity settings automatically, read credentials or auth files, or trigger inference to create a quota event. Confirm the intended-email confirmation, unverified-context warning, manual forwarding-command installation, no stdout disturbance, a received snapshot after a normal status-line update, waiting before the first data, unknown source age, zero and fractional fractions, disabled and amount-only buckets, no-window receipts, reset expiry, stale retention, repeated identical receipts, a different email shown as account mismatch without rebinding, missing email shown as identity unavailable, one selected conversation, a different conversation's conflicting cached content shown as ambiguous without advancing value age, ordinary conversation rollover handoff, delay/equal-write rejection, disable/enable, restart, rename, remove, old-command no-op after removal, cleanup recovery, and `cmd /c` quoting/startup timing against the documented five-second deadline and 300 ms invocation floor. Use [Antigravity status line](antigravity-statusline.md) for installation and coexistence guidance. Record only sanitized field presence, CLI version, status, timing, and verified cleanup; do not publish quota values, emails, conversation identifiers, raw payloads, or local paths. Legacy passive records retain this behavior. The manual CLI source is verified separately.
- Verify the Antigravity manual CLI source only with separate explicit authorization for one session-closed, user-clicked Refresh on the exact supported signed Windows x64 1.5.27 executable. Confirm no read on startup, enrollment, activation, restart, popup open, schedule, freshness or reset expiry, or notification evaluation; one read per confirmed refresh and no queued second attempt; the executable gate rejects `.cmd`, `.bat`, shim, script, wrong architecture, wrong version, invalid signature, missing file, and unreadable metadata without a probe; the process preflight rejects a detected or indeterminate Antigravity process without terminating it; fixed arguments, no shell, hidden window, closed stdin, bounded concurrent streams, strict UTF-8, an 18-second deadline, and actual owned-tree termination on timeout, overflow, cancellation, disable, removal, re-enrollment, and shutdown; no owned orphan, no raw output in logs, and a sanitized explicit failure rather than zero quota. Confirm Not checked after start, restart, disable/enable, removal, and re-enrollment; historical retention after a failed refresh; no quota or recovery alert; and that Codex, OpenCode Go, Claude Code, and legacy passive Antigravity behavior is unchanged. Record only sanitized version/signature state, elapsed time, exit and termination evidence, field presence, zero model turns or tokens, and absence of an owned orphan. Do not publish quota values, account data, paths, raw output, or private identifiers. Concurrent-session safety remains unverified. Use [Antigravity manual refresh](antigravity-manual-refresh.md) for user guidance.
- Do not claim a live Codex subscription read, an OpenCode Go read or key scope, a live Claude Code status-line capture, app-server compatibility, WSL support, or another provider's coverage without an actual authorized run on that environment. Synthetic, fake-child, and controlled-HTTP tests prove controlled behavior, not live provider behavior.
- Do not claim discrete-GPU, multi-GPU, multi-node, Windows 10, or localized-only counter coverage without an actual run on that environment.
- Verify exclusive account collection ownership with two ordinary app processes for the same Windows user: the second instance must report that the collection is already owned and must not read, activate, or change an Account. Exit the first instance normally, confirm a restart acquires ownership again, and repeat after a forced termination to confirm the owner file is not a stale lock. Keep this synthetic/local storage check separate from authorized live provider reads.
- Restart Explorer only with explicit authorization and verify that one **Tray Icon** returns without restarting the application.
- Test at 100%, 125%, 150%, and mixed-DPI configurations when touching UI.
- Test with the taskbar on each monitor edge when taskbar behavior is involved.
- Do not assume a GPU or temperature sensor exists. Test the unavailable path as well as the available path.

## Local-only artifacts

`.scratch/` is the designated local workspace and is ignored by Git. It may contain plans, investigation notes, handoffs, logs, and intermediate artifacts. Do not reference a concrete artifact below it in published content; see [GitHub operations](agents/github-operations.md#local-only-artifacts). Do not put anything there that is required to build or test the project.

## Troubleshooting

| Symptom | Cause | Fix |
| --- | --- | --- |
| `NETSDK1100` on Linux/WSL | Windows targeting is disabled | Confirm `EnableWindowsTargeting` is `true` in `Directory.Build.props` |
| The app exits immediately | Tray initialization failed or the process is shutting down | Read the startup message; do not replace a visible failure with an inaccessible background process |
| `dotnet format` reports changes | Code does not match `.editorconfig` | Format only the changed files, review the diff, and commit the formatting |
| Commit rejected by `commit-msg` | Invalid Conventional Commit, too-long subject, or local-only reference | Fix the message; do not use `--no-verify` |
| CI cannot find the SDK | `global.json` pins an unavailable patch | Update `global.json` in a dedicated PR |
| Repository-policy test fails | A source suppression, nested config, disabled analyzer, weakened threshold, conditional CI step, or null-forgiving operator was introduced | Fix the code/configuration or request maintainer approval under [Quality gates](agents/quality-gates.md) |
| Startup registration is unavailable or denied | Windows policy or permission prevents reading or changing the current-user Run value | Read the sanitized Start with Windows message in Settings, check the current user's Windows permissions and Startup Apps policy, then reopen Settings. Do not edit another user's or application's registry value. |
| Documentation checker rejects a file | A relative link or fragment is broken, a target is Git-ignored or local, a table has inconsistent columns, or a fence is unclosed | Use the reported rule and line to fix the document; rerun `bash scripts/check-documentation.sh` |
| Public-content checker rejects text | A concrete local-only artifact path, local absolute path, or obvious secret pattern matched | Use the reported rule and line to fix the text locally; do not paste the matching value into a comment |
| Workflow scripts fail with `required command is unavailable: jq` | `jq` is not installed or not on `PATH` | Install `jq` 1.6 or newer before running Paseo parsing or the workflow tests |
| `check-workflow-shell.sh` fails with `required command is unavailable: shellcheck` | ShellCheck is not installed or not on `PATH` | Install ShellCheck 0.11.0, or any 0.9.0+ release |

## Releases

No release process exists yet. Packaging, signing, update channels, and versioning will be decided in an ADR before the first distributable build.
