# ADR-0015: Opt-in local notifications through the existing Tray Icon

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** Maintainer
- **Supersedes:** none
- **Related:** [Issue #68](https://github.com/babo-jeonguk/BaboJUPulse/issues/68), [Issue #70](https://github.com/babo-jeonguk/BaboJUPulse/issues/70), [ADR-0001](0001-windows-desktop-stack.md), [ADR-0003](0003-taskbar-integration-strategy.md), [ADR-0004](0004-system-metric-sources.md), [ADR-0005](0005-gpu-and-vram-metric-sources.md), [ADR-0014](0014-windows-sign-in-startup-registration.md), [ADR-0016](0016-antigravity-manual-quota-refresh.md)

## Context

The tray-first Alpha has a **Tray Icon**, a compact **Tray Popup**, and secondary Display Preferences and Startup surfaces. The product scope includes notifications for resource thresholds and quota events. The current release needs a narrow, opt-in notification path that does not add a taskbar readout, a dashboard, a toast runtime, package identity, COM activation, an installer prerequisite, provider requests, or persistent notification history.

The existing **Tray Icon** is registered with the documented `Shell_NotifyIcon` API. Microsoft documents `NIF_INFO` for a notification-area balloon and `NIIF_RESPECT_QUIET_TIME` in `dwInfoFlags` to honor the user's quiet time. `NIF_REALTIME` in `uFlags` is a separate documented flag that discards a balloon when it cannot be displayed immediately; it does not bypass quiet time. A balloon request returns whether the shell accepted the request; it does not prove that the user saw or retained a notification, and modern Windows may present it through the notification system with different history and focus behavior.

The application already holds one exclusive application-lifetime owner and serializes settings through a small versioned non-secret document. Metric sampling and quota refresh already publish bounded typed latest state to the dispatcher.

## Decision

### Delivery boundary

- Use only the existing **Tray Icon** `Shell_NotifyIcon` path with `NIM_MODIFY` and `NIF_INFO`.
- Set `NIF_REALTIME` with `NIF_INFO` so a time-sensitive observation is discarded rather than presented later when the shell cannot show it immediately. Set `NIIF_RESPECT_QUIET_TIME` and an informational or warning icon so Windows quiet time and notification settings remain in control. Do not force focus, activate a window, play a custom sound, or bypass focus-assistance or notification settings.
- Bound and sanitize the title and body to the documented struct fields. Use generic provider and metric labels by default; never include an account identifier, alias, token, path, key, raw provider payload, or private log. Use provider-defined window labels only as bounded display text.
- A shell success is not delivery proof, and a rejection or suppression is not a monitoring failure. Do not retry a suppressed or failed submission automatically, and do not keep a notification history.
- A missing icon, Explorer restart, or shutdown may make a submission unavailable. The existing icon recovery remains responsible for re-registering the icon; a notification failure never blocks metric sampling, quota monitoring, or account state.

### Opt-in preferences

- Notifications are off by default. Global enablement, resource alerts, and quota alerts are independent user choices.
- Store the choice in a small separate versioned `notification-preferences.json` beside, never inside, `display-preferences.json` and `accounts.json`. It contains only the enable flags and bounded threshold integers.
- An absent `notification-preferences.json` leaves notifications off without a recovery warning or bytes to preserve. Invalid, oversized, or unsupported-version content falls back to all-off defaults, preserves the original bytes, and warns until an explicit Notifications change or staged Restore defaults for the Notifications section is committed by a successful Apply; an unrelated Apply or defaults preview does not replace those bytes. A failed save leaves the previous file and applied behavior unchanged.
- Reuse the existing application-lifetime owner and settings-session guarantees: one settings surface, serialized load/save/reset, admission stop at shutdown, bounded waiting for admitted filesystem work, and no publication to a closing UI. A notification settings failure cannot block metrics or quota monitoring, and notification settings never mutate an Account, credential, display preference, or startup registration.
- A committed change applies immediately to the in-memory policy without a restart or provider work. Applying a change clears condition state so old breaches are not replayed in a burst.

### Condition semantics

- Resource conditions are CPU utilization, RAM usage, GPU utilization, and dedicated GPU memory percentage. Shared GPU memory has no verified denominator and is excluded; temperature remains deferred.
- Only current, available, fresh samples from the existing cadences are eligible. Updating a notification policy never changes collector cadence.
- A resource condition must stay at or above the inclusive high threshold for a sustained interval of successive fresh samples with distinct content times, bounded monotonic evaluation gaps, and monotonic elapsed time. One high sample plus elapsed wall time is not sufficient, repeated identical content does not advance the dwell, and a wall-clock jump cannot fabricate sustained use. A bounded latest-reading continuity marker preserves a high/low/high, high/invalid/high, or out-of-order publication break even when only the final high reading reaches evaluation. A missing, stale, failed, unsupported, or out-of-order sample breaks the streak and does not rearm a fired condition.
- A fired resource condition is rearmed only by a fresh sample at or below the inclusive clear threshold. One continuous breach alerts at most once. A per-condition cooldown limits a new alert after rearm, and one global submission interval limits attempts across conditions. Cooldown, the submission interval, dwell, and bounded sample gaps use monotonic time.
- A GPU adapter label change discards old GPU condition state. Adapter identity remains session-local and is not persisted; equal display labels are not treated as proof of the same hardware adapter.
- Quota conditions accept only valid percentage windows from an enabled, unsuspended, current Ready observation with no failure, conflict, or mismatch. Consumed values are complemented to remaining; amount-only, missing, expired-reset, stale, and invalid states are ignored.
- A quota condition alerts once at or below the inclusive low threshold. It is rearmed only by a fresh comparable observation at or above the inclusive clear threshold, which reports an observed recovery. Passing a reset instant alone is not proof of a reset, and the wording never guarantees a provider reset or a banked reset.
- The Antigravity manual source accepted by [ADR-0016](0016-antigravity-manual-quota-refresh.md) is unverified and is not eligible for a quota or recovery alert until a stable identity exists. Other providers and legacy passive Antigravity records are unchanged.
- A backward wall-clock change or a gap longer than the one-minute discontinuity threshold preserves fired/rearm state and monotonic cooldown. The first following new eligible content can rearm a fired condition from positive high evidence, but an unobserved transition never produces a recovery alert. Re-evaluating unchanged passive content does not clear that suppression. Missing evidence never establishes a recovery or a new baseline.
- Account identity changes, removal, disablement, a changed runtime generation, and a window absent from a current eligible observation discard or expire condition state without producing a false recovery or transferring state to another Account or window. A newer runtime generation supersedes old content even when its content time is older; a superseded generation cannot overwrite current state. A bounded generation fence survives local invalidation and removal, so a retired read cannot resurrect an earlier lifecycle, while a genuinely newer activation is accepted. A reappearing window is a fresh baseline. Alias changes are labels and do not reset condition identity.
- A coherent freshness read captures state, enablement, and a session-local lifecycle version from the same lifecycle moment. The source set rejects an in-flight read whose version predates a later local invalidation within the same runtime generation; a replacement generation starts a new version baseline. An identical passive receipt becomes eligible again only when its local receipt is genuinely newer; unchanged content time does not duplicate an alert.
- A delivery candidate must still match its exact current observation, runtime generation, enabled state, readiness, and unexpired reset before submission. `NotificationDelivery` re-reads the current bounded publications immediately before sink admission, so a known disablement, removal, newer observation, or continuity break rejects a stale candidate. This does not claim atomicity with the OS after admission. An older or changed observation is rejected rather than displayed with stale values.
- Condition state is bounded by the supported metric set and the existing 32-Account limit plus a bounded window count. Overflow skips new candidates instead of fabricating an observation or evicting an existing sibling condition.
- Simultaneous candidates are selected deterministically with fair rotation. There is no queue of stale alerts; a candidate not selected is re-evaluated from current state.

### Defaults

- Resource alert at 90%, clear at 85%, sustained for 30 seconds, bounded sample gap 5 seconds.
- Quota alert at 10% remaining, clear at 15% remaining. Since [Issue #134](https://github.com/babo-jeonguk/BaboJUPulse/issues/134), Settings and the notification text show these as 90% used and 85% used. The policy and the saved document keep the remaining percentages.
- Per-condition minimum repeat interval 5 minutes after rearm; at most one submission attempt per 30 seconds.

These are conservative Alpha defaults, not hardware or medical safety limits. Thresholds are editable within bounded validation; the timing defaults are fixed in this decision.

### Flag contract correction (2026-12-07)

The first version of this decision incorrectly called the immediate-delivery flag `NIIF_REALTIME` and said it bypasses quiet time. That description was wrong and is corrected here rather than left as silent history:

- The documented `NOTIFYICONDATAW` field split is `NIF_REALTIME` (`uFlags`, `0x00000040`) and `NIIF_RESPECT_QUIET_TIME` (`dwInfoFlags`, `0x00000080`).
- `NIF_REALTIME` asks the shell to discard a balloon that cannot be displayed immediately. It does not bypass quiet time.
- `NIIF_RESPECT_QUIET_TIME` keeps Windows quiet time and notification settings in control.

The implementation now sets both documented flags for these time-sensitive observations, keeps no retry queue, and treats shell submission acceptance as distinct from delivery. Actual Windows display, suppression, and quiet-time behavior remain a runtime gate; the synthetic adapter test only verifies the documented flag and buffer contract.

### Quota states are read, not published (2026-12-27)

This changes where a **Quota Alert** gets its state ([Issue #146](https://github.com/babo-jeonguk/BaboJUPulse/issues/146)). The conditions above first worked on copies: each **Account** published its state, and a source set ordered the copies with a generation fence, a lifecycle version, and a receipt rule. While an Account was being disabled, the copy was still the low state until the disabled state was published, so an evaluation in between could raise an alert for a disabled Account.

- `NotificationDelivery` now lists the existing Accounts at each evaluation and reads each state from the runtime that owns it. It reads the candidate's Account again immediately before sink admission. A read can wait for the Account, so expiry and the intervals use the time after it. The source set, its generation fence, its version comparison, and its receipt rule are removed.
- These statements above are superseded: the bounded generation fence, the source set's rejection of an in-flight read, and the rule that an identical passive receipt becomes eligible again only when its local receipt is genuinely newer. A state that its owner reports as current and Ready is eligible. An unchanged content time still does not duplicate an alert.
- A read that cannot be resolved raises nothing and keeps the condition state.
- The last read decides. An Account that is disabled after that read can still get the alert that was admitted with it.

## Alternatives considered

### Packaged or unpackaged toast notifications with COM activation

Rejected for this slice. They add package identity, activation, runtime, or installer prerequisites that the unpackaged Alpha does not have. The existing notification-area path satisfies the narrow local-observation need without a new platform dependency.

### Bypassing quiet time or forced foreground delivery

Rejected. The product must respect focus-assistance and notification settings. `NIF_REALTIME` is retained only for immediate-only delivery, combined with `NIIF_RESPECT_QUIET_TIME`; it is not a quiet-time bypass.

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
- A backward wall-clock change or a stall/sleep gap longer than the one-minute discontinuity threshold preserves fired/rearm and monotonic cooldown state. It breaks an incomplete resource dwell and does not assert sustained use from wall time or missing samples. A quota transition that was not observed never becomes a recovery alert. A shorter gap is handled by the same bounded monotonic sample and freshness rules, not by the discontinuity baseline.
- The policy keeps condition state only for the current process session. Restart establishes a new baseline and never replays old alerts.
- This document records a narrow delivery choice; it does not establish a universal Windows notification API or a packaged toast contract.

## References

- [Issue #68](https://github.com/babo-jeonguk/BaboJUPulse/issues/68) and [Issue #70](https://github.com/babo-jeonguk/BaboJUPulse/issues/70).
- Microsoft: [Shell_NotifyIconW](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shell_notifyiconw), [NOTIFYICONDATAW](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/ns-shellapi-notifyicondataw), and [Notification area](https://learn.microsoft.com/en-us/windows/win32/shell/notification-area).
- [Architecture](../architecture/architecture.md), [Product scope](../product-scope.md), and [GLOSSARY.md](../../GLOSSARY.md).
