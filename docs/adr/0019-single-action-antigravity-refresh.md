# ADR-0019: Single-action Antigravity refresh

- **Status:** Accepted
- **Date:** 2026-12-23
- **Deciders:** Maintainer
- **Supersedes:** [ADR-0016](0016-antigravity-manual-quota-refresh.md) in part: the per-acquisition confirmation only.
- **Related:** [Issue #112](https://github.com/babo-jeonguk/BaboJUPulse/issues/112), [ADR-0016](0016-antigravity-manual-quota-refresh.md), [ADR-0017](0017-antigravity-per-selection-approval-and-enrollment-path-discovery.md)

## Context

Pressing Refresh on a manual Antigravity **Account** opened a second confirmation dialog. It used the default window frame, unlike the other dialogs. It repeated what enrollment already disclosed. A console-like window could also flash. The launcher already starts the CLI with `CREATE_NO_WINDOW`.

The CLI log shows that a run whose last update check is older than 15 minutes starts a separate background update process. In one observed Refresh, that updater replaced the executable about 14 seconds later, so it no longer matched the digest approved at enrollment. That the flashing window belongs to the updater is an inference; it was not reproduced in isolation. The [Antigravity CLI troubleshooting guide](https://antigravity.google/docs/cli/troubleshooting/) documents `AGY_CLI_DISABLE_AUTO_UPDATE=true` to turn off automatic updates.

The **Tray Popup** hides on every deactivation. Opening one of the app's own dialogs deactivated it, and the row status is hidden while the pointer or keyboard focus is on the row, which is when Refresh is pressed.

## Decision

### One activation, one attempt

The per-acquisition confirmation dialog and confirmation token are removed. One activation of the row's Refresh button starts at most one read. There is no dialog, no confirmation token, and no stored or repeated consent. Enrollment consent stays.

The existing session preflight, executable approval gate, minimum manual age, fixed arguments, process ownership, unverified labels, and alert exclusion are unchanged. ADR-0017 executable approval does not change.

Only that activation can start a manual Antigravity read. Startup, schedule, popup open, enablement, expiry, failure, and the generic manual trigger start none, and nothing retries. A second activation while a read is pending or running is ignored, not queued. A Refresh that is too early is a disabled button with the tooltip `Try again later`, not a message.

The row shows `Refreshing` and then the result after Refresh is pressed, even while the pointer or focus stays on the row. The row actions return on the next pointer entry or key press. An executable that no longer matches its approval shows `Re-add account`, not `Unsupported`. A new failure is not hidden behind `Stale`.

The implementation keeps one authority for each concern. The refresh coordinator owns the single explicit-manual slot, projects its reserved or executing phase as `Refreshing`, and returns an immutable stamped admission snapshot before the waiting worker can take it; the terminal result and slot release commit in one coordinator critical section. The click applies that admission edge once through the ordinary update path, while later display updates and freshness ticks resolve current state by local **QuotaAccountId** from dirty-ID invalidations instead of replaying payloads. Notifications continue to receive full stamped payloads, including removal tombstones. A disabled or retired runtime never reports a running read.

### Child-only update suppression

The owned CLI child receives `AGY_CLI_DISABLE_AUTO_UPDATE=true`. The app's own environment, the user's environment, and the CLI installation are unchanged. Each launch builds a Unicode environment block from the current process environment. Every inherited case variant of the variable is dropped, exactly one entry with the value `true` is added, and every other entry is kept unchanged. If the child environment block cannot be built, the CLI is not started.

### Tray Popup dismissal

The **Tray Popup** stays open while one of the app's own dialogs is open, and gets focus back when the dialog closes. While a manual read is running, losing focus without a pointer press does not close the popup. When the read ends, a popup that is still inactive closes.

The portable `TrayPopupDismissalSession` in Core owns one dismissal phase and non-reused tickets for the opening guard, deferred restore, and activation attempts. The WPF host forwards synchronized window, modal, pointer-at-deactivation, and aggregate-read facts, keeps the real 400 ms timer and dispatcher handles, and performs at most one effect per event. Modal entry invalidates an earlier guard or restore; modal leave requests one deferred restore, and re-entry invalidates that restore and any old activation result. A stale callback cannot hide or activate a newer session. Exit ends the session before any dialog is dismissed or shutdown is awaited.

A pointer button down that deactivates the popup, Escape, and the close button still close the popup at once, also during a read. Once another window already has focus during a manual read, a later click elsewhere raises no deactivation event, so the popup closes when the read ends, not at that click. A pointer-button deactivation during the 400 ms opening guard also hides at once; a non-pointer guard deactivation stays ignored unless an explicit-manual read is running, which holds the popup and blocks guard reactivation. A failed guard activation hides an inactive popup unless an own modal or manual read holds it. The popup is never topmost, never takes focus repeatedly, and is never stuck open. Exit while a dialog is open, a dialog that opens while the popup is hidden, and nested dialogs do not reopen or activate the popup. No global input hook, foreground-window polling, or new package is added.

## Alternatives considered

- **Keep the confirmation dialog.** Rejected. It adds a click to a read that enrollment already disclosed, uses an inconsistent window frame, and opens an app dialog that deactivates the **Tray Popup**.
- **Remember consent across attempts.** Rejected. A stored consent flag changes nothing about the CLI preflight or session prerequisite, and enrollment consent already covers the selected executable.
- **Set the variable for the user or the whole app.** Rejected. A user-wide variable changes other CLI sessions and installations. An app-wide variable changes the parent environment. The owned child is the only place that needs the setting.
- **Hide windows with startup flags.** Rejected. Startup flags can hide the owned child but cannot hide a separate updater process or stop it from replacing the executable. The documented CLI variable turns the update off.

## Consequences

### Positive

- One click starts the read, and the row shows progress and the result.
- The coordinator's admission edge and current-state reconciliation prevent a queued display payload or a replaced generation from overriding newer state.
- Dismissal is one portable event-driven session: late callbacks cannot reopen or re-activate a newer popup, and the host keeps only real platform handles and pointer sampling.
- The **Tray Popup** stays usable while an own dialog is open or a manual read runs.
- The owned child does not replace its executable during a Refresh.

### Negative and limits

- That the flashing window belongs to the updater is an inference; it was not reproduced in isolation.
- While a manual read holds an inactive popup, a later click on another window does not close it before the read ends. This is the accepted cost of having no global input hook or foreground-window polling.
- The child setting relies on documented CLI behavior and may change in a future CLI release.
- An executable updated outside the app still needs removal and re-adding the **Account** to approve the new digest.
- Display and freshness reconciliation coalesce to current state per account; intermediate frames are not guaranteed to render.
- Portable dismissal-session sequences cover the state and effect order, while real WPF activation, modal ordering, pointer sampling, DPI, keyboard, and screen-reader behavior remain Windows runtime verification.

## References

- [Issue #112](https://github.com/babo-jeonguk/BaboJUPulse/issues/112).
- [Antigravity CLI troubleshooting](https://antigravity.google/docs/cli/troubleshooting/).
- [ADR-0016](0016-antigravity-manual-quota-refresh.md), [ADR-0017](0017-antigravity-per-selection-approval-and-enrollment-path-discovery.md), [Antigravity manual refresh](../antigravity-manual-refresh.md), [Architecture](../architecture.md), [Product scope](../product-scope.md), and [GLOSSARY](../../GLOSSARY.md).
