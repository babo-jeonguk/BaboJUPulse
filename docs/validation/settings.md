# Windows checks for Settings

Use disposable preferences and account data. Test sign-in changes only with explicit permission and a test-owned registration. See [Windows integration](windows.md#sign-in-registration) for the registry checks.

## Draft and partial saves

- [ ] Verify unified Settings on Windows: confirm the popup always shows the four fixed metric tiles and CPU/RAM/GPU tooltip order with no metric visibility or ordering controls.
- [ ] Reorder Accounts with the drag grip, always-visible up/down arrows, and Alt+Up/Alt+Down while confirming the popup previews the staged order live, boundary arrows disable, focus and polite announcements work, and Apply, Cancel, X/Escape, and Restore defaults behave as specified with the selected **QuotaAccountId** and account actions preserved.
- [ ] Repeat with duplicate aliases, disabled or safe recoverable rows, a non-authoritative account snapshot with preserved unknown IDs, and add/remove/re-add flows.
- [ ] Exercise invalid or unsupported preference files and confirm fixed defaults plus a recovery warning while original bytes remain unchanged on unrelated Apply and on Restore defaults followed by Cancel.
- [ ] Confirm per-section recovery authorization: only an explicit change or staged Restore defaults for that section, committed by Apply, replaces or removes that section's file, Restore defaults itself writes nothing, and other recovering files stay byte-identical.
- [ ] Exercise a failed save with previous file and view unchanged.
- [ ] Confirm Notifications numeric fields and sliders stay synchronized, temporary blank or crossed thresholds show invalid amber styling and accessible help while blocking Apply, blur/Enter normalization works, master off dims and disables the alert area, category off dims and disables only its thresholds, and invalid thresholds restore to the last valid pair when switched off.
- [ ] Confirm the popup, unified Settings dialog, and affected enrollment dialogs stay inside the selected monitor work area at 100/125/150% and mixed DPI, short work areas, negative origins, and long Account lists, with keyboard focus and screen-reader labels usable.
- [ ] Confirm edits freeze during Apply, Apply stays open, and shutdown during an in-flight Apply starts no new writes and produces no late publication or dialog.
- [ ] An already-started durable write may finish without being published to the closing UI.
- [ ] Inject a failure in the notifications or startup section after an earlier section commits, and confirm the earlier committed section stays saved, later work stops, the remaining draft stays staged for retry, retry skips already-saved sections, and Cancel does not roll back a committed section.

## Layout and accessibility

- [ ] Verify the Settings visual polish on Windows: confirm the **Tray Popup** header shows only Settings and Close and Settings still opens the unified dialog.
- [ ] Switch thumbs glide smoothly and snap when Windows client-area animations are disabled.
- [ ] Inset focus cues stay hidden after pointer clicks and while typing in threshold editors, reappear after Tab or keyboard navigation/activation, and remain visible on any enabled focused control in high-contrast themes.
- [ ] Each threshold editor reads as one control with an integrated non-interactive unit suffix while keeping selection, paste, caret, validation, and screen-reader names intact.
- [ ] Moving one threshold slider never shifts the paired thumb while legal limits, invalid text projection, and synchronization remain correct.
- [ ] The footer shows a neutral "Unsaved changes" label only while staged changes are pending.
- [ ] Apply stays open and is disabled when there are no pending changes or thresholds are invalid, with tooltip precedence invalid, clean "No changes to apply.", then "Apply changes.", while Restore defaults stays enabled when clean.
- [ ] Settings tooltips wrap within 340 DIP without clipping the notification summary, startup guidance or errors.

## Footer, sliders and startup warnings

- [ ] Verify the Settings footer, threshold pointer drag, and Start with Windows warning polish on Windows: confirm Restore defaults stays open and stages defaults without writing (account order defaults, notifications off with 90/85 for resources and 90/85 used for quota, Registered disables, Stale removes, absent has no intent, conflict/unavailable stay untouched) with Apply required and recovery warnings preserved until accepted writes.
- [ ] Confirm the neutral "Unsaved changes" label is right-aligned beside Cancel/Apply.
- [ ] Cancel is an immediate discard-and-close action with no prompt even when dirty.
- [ ] Header X, Escape, and Alt+F4 close immediately when clean, recovery-only, or error-only without pending intent, and when dirty (including invalid threshold text, staged defaults/repair/removal, declined startup confirmation, or remaining partial retry work) show the owned "Discard unsaved changes and close Settings?" prompt once with Keep editing as the default, initial, and Escape/cancel action and Discard explicit.
- [ ] Only Discard closes without Apply or rolling back already committed sections, while Keep editing preserves draft, label, errors, previews, and retry state and restores the pre-prompt control when still valid, otherwise actionable Apply/Cancel/window, without overriding newer input or pointer-suppressed/keyboard-visible focus cues.
- [ ] Busy and confirming states block ordinary dismissal without queueing, the first Escape cancels a threshold or account drag (including a pending grip), held Escape autorepeat is ignored until a fresh press, and duplicate X/Escape/Alt+F4 cannot queue a second prompt, and shutdown/stop dismisses a queued or open prompt without consent and closes Settings without waiting.
- [ ] Confirm Apply commits without closing, a clean or recovery-only draft leaves Apply disabled and hidden-label consistent while errors and partial retry work remain distinguishable, and after busy Apply focus returns to Apply when it was focused and is still actionable, otherwise to Cancel, without overriding newer valid focus and while preserving pointer-suppressed or keyboard-visible cues.
- [ ] Confirm pressing or dragging anywhere on a threshold slider's 20 DIP track jumps and continues across the fixed track through legal bounds and textbox synchronization while thumb-origin drag, keyboard/Home/End, and UIA remain native, partner thumbs stay stationary, and Escape ends only the drag.
- [ ] Check delayed tooltips and accessible help on the 28 DIP startup warning and error targets. The stale explanation uses sanitized text.
- [ ] Repair stays disabled until valid. Staging it leaves a stationary clock and Repair label in place, moves focus to the toggle and writes nothing. A repeated action creates no duplicate announcement or intent.
- [ ] Turning startup off or restoring defaults stages a clock with an inert Remove label for a stale value. Turning it back on cancels removal without staging Repair.
- [ ] Confirmation defaults to No. After decline, failure or verification, check independent error help and retry feedback. The clock stays visible only for a pending intent.
- [ ] Check light/dark/high contrast, 100/125/150/200% DPI, keyboard, and screen-reader use.
