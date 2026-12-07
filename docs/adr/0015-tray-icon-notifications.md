# ADR-0015: Opt-in local notifications through the existing Tray Icon

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** Maintainer
- **Supersedes:** none
- **Related:** [Issue #68](https://github.com/babo-jeonguk/BaboJUPulse/issues/68), [ADR-0001](0001-windows-desktop-stack.md), [ADR-0003](0003-taskbar-integration-strategy.md), [ADR-0004](0004-system-metric-sources.md), [ADR-0005](0005-gpu-and-vram-metric-sources.md), [ADR-0014](0014-windows-sign-in-startup-registration.md)

## Context

The tray-first Alpha has a **Tray Icon**, a compact **Tray Popup**, and secondary Display Preferences and Startup surfaces. The product scope includes notifications for resource thresholds and quota events. The current release needs a narrow, opt-in notification path that does not add a taskbar readout, a dashboard, a toast runtime, package identity, COM activation, an installer prerequisite, provider requests, or persistent notification history.

The existing **Tray Icon** is registered with the documented `Shell_NotifyIcon` API. Microsoft documents `NIF_INFO` for a notification-area balloon and `NIIF_RESPECT_QUIET_TIME` to honor the user's quiet time. `NIIF_REALTIME` bypasses quiet time and is not appropriate for this feature. A balloon request returns whether the shell accepted the request; it does not prove that the user saw or retained a notification, and modern Windows may present it through the notification system with different history and focus behavior.

The application already holds one exclusive application-lifetime owner and serializes settings through a small versioned non-secret document. Metric sampling and quota refresh already publish bounded typed latest state to the dispatcher.

## Decision

### Delivery boundary

- Use only the existing **Tray Icon** `Shell_NotifyIcon` path with `NIM_MODIFY` and `NIF_INFO`.
- Set `NIIF_RESPECT_QUIET_TIME` and an informational or warning icon. Do not use `NIIF_REALTIME`, force focus, activate a window, play a custom sound, or bypass focus-assistance or notification settings.
- Bound and sanitize the title and body to the documented struct fields. Use generic provider and metric labels by default; never include an account identifier, alias, token, path, key, raw provider payload, or private log. Use provider-defined window labels only as bounded display text.
- A shell success is not delivery proof, and a rejection or suppression is not a monitoring failure. Do not retry a suppressed or failed submission automatically, and do not keep a notification history.
- A missing icon, Explorer restart, or shutdown may make a submission unavailable. The existing icon recovery remains responsible for re-registering the icon; a notification failure never blocks metric sampling, quota monitoring, or account state.

### Opt-in preferences

- Notifications are off by default. Global enablement, resource alerts, and quota alerts are independent user choices.
- Store the choice in a small separate versioned `notification-preferences.json` beside, never inside, `display-preferences.json` and `accounts.json`. It contains only the enable flags and bounded threshold integers.
- A missing, invalid, oversized, or unsupported-version document keeps notifications off and preserves the original bytes until an explicit reset or successful apply replaces them. A failed save leaves the previous file and applied behavior unchanged.
- Reuse the existing application-lifetime owner and settings-session guarantees: one settings surface, serialized load/save/reset, admission stop at shutdown, bounded waiting for admitted filesystem work, and no publication to a closing UI. A notification settings failure cannot block metrics or quota monitoring, and notification settings never mutate an Account, credential, display preference, or startup registration.
- A committed change applies immediately to the in-memory policy without a restart or provider work. Applying a change clears condition state so old breaches are not replayed in a burst.

### Condition semantics

- Resource conditions are CPU utilization, RAM usage, GPU utilization, and dedicated GPU memory percentage. Shared GPU memory has no verified denominator and is excluded; temperature remains deferred.
- Only current, available, fresh samples from the existing cadences are eligible. Updating a notification policy never changes collector cadence.
- A resource condition must stay at or above the inclusive high threshold for a sustained interval of successive fresh samples with distinct observation times and bounded gaps. One high sample plus elapsed wall time is not sufficient. A missing, stale, failed, unsupported, or out-of-order sample breaks the streak and does not rearm a fired condition.
- A fired resource condition is rearmed only by a fresh sample at or below the inclusive clear threshold. One continuous breach alerts at most once. A per-condition cooldown limits a new alert after rearm, and one global submission interval limits attempts across conditions. Cooldown and the submission interval use a monotonic timestamp; dwell uses bounded observation gaps so a wall-clock change cannot fabricate sustained use.
- A GPU adapter label change discards old GPU condition state. Adapter identity remains session-local and is not persisted.
- Quota conditions accept only valid percentage windows from an enabled, unsuspended, current Ready observation with no failure, conflict, or mismatch. Consumed values are complemented to remaining; amount-only, missing, expired-reset, stale, and invalid states are ignored.
- A quota condition alerts once at or below the inclusive low threshold. It is rearmed only by a fresh comparable observation at or above the inclusive clear threshold, which reports an observed recovery. Passing a reset instant alone is not proof of a reset, and the wording never guarantees a provider reset or a banked reset.
- Account identity changes, removal, disablement, a changed runtime generation, and a window absent from a current eligible observation discard or expire condition state without producing a false recovery or transferring state to another Account or window. A reappearing window is a fresh baseline. Alias changes are labels and do not reset condition identity.
- Condition state is bounded by the supported metric set and the existing 32-Account limit plus a bounded window count. Overflow skips new candidates instead of fabricating an observation or evicting an existing sibling condition.
- Simultaneous candidates are selected deterministically with fair rotation. There is no queue of stale alerts; a candidate not selected is re-evaluated from current state.

### Defaults

- Resource alert at 90%, clear at 85%, sustained for 30 seconds, bounded sample gap 5 seconds.
- Quota alert at 10% remaining, clear at 15% remaining.
- Per-condition minimum repeat interval 5 minutes after rearm; at most one submission attempt per 30 seconds.

These are conservative Alpha defaults, not hardware or medical safety limits. Thresholds are editable within bounded validation; the timing defaults are fixed in this decision.

## Alternatives considered

### Packaged or unpackaged toast notifications with COM activation

Rejected for this slice. They add package identity, activation, runtime, or installer prerequisites that the unpackaged Alpha does not have. The existing notification-area path satisfies the narrow local-observation need without a new platform dependency.

### `NIIF_REALTIME` or forced foreground delivery

Rejected. It bypasses quiet time and user notification controls, and the product must respect focus-assistance and notification settings.

### Persistent notification history or retry queue

Rejected. It adds unbounded state and can replay stale alerts after resume, Explorer restart, or shutdown. The product keeps only bounded current condition state in memory.

### Notifications in `accounts.json` or `display-preferences.json`

Rejected. Notification policy is not Account state or display state, and mixing it would couple unrelated lifecycle and downgrade behavior.

### Taskbar-adjacent notification UI

Rejected. A standalone surface or dashboard is outside the product shape, and the taskbar technique remains deferred by [ADR-0003](0003-taskbar-integration-strategy.md).

## Consequences

### Positive

- Adds the notification capability without a new runtime, package identity, service, or provider request.
- One separate opt-in document with strict validation and atomic replacement.
- Deterministic resource and quota rules with bounded state and no alert history.
- Delivery respects supported Windows controls and never changes monitoring state on failure.

### Negative

- Actual Windows balloon/toast presentation, quiet time, click and dismiss behavior, Explorer restart, and DPI/keyboard acceptance remain a Windows runtime gate. Linux build and synthetic tests cannot prove them.
- Windows may suppress the notification, hide it in notification history, or present it differently across versions.
- The feature cannot offer a guaranteed delivery or a persistent history.
- Threshold timing values are not user-editable in this slice.

### Risks and limits

- `Shell_NotifyIcon` success is not proof of display.
- A wall-clock change, a stalled dispatcher, or a sleep/resume gap longer than one minute starts a fresh baseline instead of replaying old condition state; a smaller backward change does not allow a burst. Resource streaks require bounded sample gaps and do not treat elapsed wall time alone as continuous high use.
- The policy keeps condition state only for the current process session. Restart establishes a new baseline and never replays old alerts.
- This document records a narrow delivery choice; it does not establish a universal Windows notification API or a packaged toast contract.

## References

- [Issue #68](https://github.com/babo-jeonguk/BaboJUPulse/issues/68).
- Microsoft: [Shell_NotifyIconW](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shell_notifyiconw), [NOTIFYICONDATAW](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/ns-shellapi-notifyicondataw), and [Notification area](https://learn.microsoft.com/en-us/windows/win32/shell/notification-area).
- [Architecture](../architecture.md), [Product scope](../product-scope.md), and [GLOSSARY.md](../../GLOSSARY.md).
