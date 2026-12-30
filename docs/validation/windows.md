# Windows integration checks

Use a normal Windows user and disposable fixtures. Record OS version, hardware coverage and unverified cases. Follow the separate [Settings](settings.md), [enrollment](enrollment.md) and [live provider](providers.md) procedures for those surfaces.

## Tray, focus and placement

- [ ] Run the app on Windows to verify startup, shutdown, DPI behavior, and host integration.
- [ ] Confirm startup opens no main window.
- [ ] Find the **Tray Icon** in the notification area or its overflow and use its menu to open the **Tray Popup** or exit.
- [ ] Verify that CPU and physical RAM readings update independently at approximately one-second intervals, that GPU readings update approximately every two seconds, and that closing and reopening the popup does not stop sampling.
- [ ] Open an owned dialog. The popup stays open and regains focus on dismissal unless another program has focus. In that case the popup closes without taking focus.
- [ ] Nested dialogs and one dialog followed by another do not reopen or activate the popup, and Exit while a dialog is open does not reopen it.
- [ ] While a manual read is running, focus loss without a pointer press holds the popup, including during the 400 ms opening guard and without guard reactivation, and closes after the read ends if still inactive.
- [ ] A pointer button down at deactivation and Escape or the close button hide at once without cancelling the read.
- [ ] A non-pointer guard deactivation stays ignored when no read is running, and a failed guard activation hides an inactive popup unless a modal or manual read holds it.
- [ ] Once another window has focus during a read, a later click elsewhere does not close the popup until the read ends.
- [ ] The popup is never topmost, never takes focus repeatedly, and is never stuck open or inactive.
- [ ] Verify real WPF activation, modal ordering, pointer sampling, DPI, keyboard, and screen-reader behavior on Windows.
- [ ] Restart Explorer only with explicit authorization and verify that one **Tray Icon** returns without restarting the application.
- [ ] Test at 100%, 125%, 150%, and mixed-DPI configurations when touching UI.
- [ ] Test with the taskbar on each monitor edge when taskbar behavior is involved.

## System metrics

- [ ] Confirm that the popup and tooltip stop presenting a reading as current when no new result arrives within its freshness window (three seconds for CPU/RAM, six seconds for each GPU metric), and that a new result restores the current value.
- [ ] Record a blocked native read as unverified unless exercised through fault injection.
- [ ] Compare CPU, RAM, and GPU readings with Windows tools approximately.
- [ ] Exercise one temporary CPU workload and one bounded GPU workload, confirm the readings respond, then let the workloads end.
- [ ] Verify GPU behavior on the available hardware: the adapter label, utilization response, dedicated used/capacity and any eligible percentage, shared bytes, a valid zero dedicated value on UMA, and an explicit unavailable or unsupported state when the one-adapter/one-node contract is not met.
- [ ] A saturated reading above 100 must remain visibly marked.
- [ ] Do not claim discrete-GPU, multi-GPU, multi-node, Windows 10, or localized-only counter coverage without an actual run on that environment.
- [ ] Do not assume a GPU or temperature sensor exists.
- [ ] Test the unavailable path as well as the available path.

## Exclusive ownership

- [ ] Verify exclusive account collection ownership with two ordinary app processes for the same Windows user: the second instance must report that the collection is already owned and must not read, activate, or change an Account.
- [ ] Exit the first instance normally, confirm a restart acquires ownership again, and repeat after a forced termination to confirm the owner file is not a stale lock.
- [ ] Keep this synthetic/local storage check separate from authorized live provider reads.

## Sign-in registration

- [ ] Verify Windows sign-in startup only with explicit authorization and a disposable/test-owned registration.
- [ ] Confirm the feature is off by default, the Settings Start with Windows row reads without writing, and staging is discarded by explicit Cancel immediately or by a confirmed dirty window discard without writing.
- [ ] Keep editing preserves the staged intent and clean dismissal closes without writing.
- [ ] Shutdown/stop closes Settings and any prompt without waiting.
- [ ] Confirm Enable creates the exact quoted current-user path value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, Disable is idempotent, and Windows Settings > Apps > Startup and Task Manager show the entry and respect a user disable.
- [ ] Confirm a normal sign-in launch creates the tray application without a main window, a manual launch during that startup exits without a second tray or monitoring host, and a moved/upgraded executable appears as a stale app-owned entry with warning and Repair.
- [ ] Confirm Repair and stale removal each require a Yes/No confirmation defaulting to No before any write.
- [ ] Confirm a displayed stale value that is replaced by another value or kind before Repair/removal is rejected and the refreshed state is shown, a verification failure re-reads without auto-retry, and conflicting or malformed or unavailable values are preserved read-only with no raw registry, path, or exception text.
- [ ] Confirm a denied operation reports a sanitized failure, and Account-order and notification Apply/Cancel/Restore defaults plus application startup or Exit do not mutate the registry.
- [ ] Remove only the disposable test registration during cleanup.
- [ ] Do not modify a real user's actual startup settings during implementation or CI.
- [ ] Record individual unverified checks.

## Notifications

- [ ] Verify local notifications on Windows 10 and Windows 11 with a normal user and synthetic/disposable fixtures or authorized non-provider conditions.
- [ ] Confirm off by default, global opt-in, independent resource and quota categories, numeric field and slider synchronization, invalid styling and HelpText that block Apply until corrected or normalized, restoration of the last valid threshold pair when a category or notifications are turned off, master and category dim/disable behavior, Apply/Cancel/Restore defaults on a separate file, recovery from invalid or unsupported settings with original bytes preserved, and that Account-order and startup settings remain independent.
- [ ] Confirm actual tray delivery or record documented OS suppression, quiet time, title/body bounds, no forced focus or custom sound, click/dismiss behavior, Explorer restart, duplicate launch, DPI and keyboard use, multiple Accounts, shutdown without late delivery, and no lingering notification work.
- [ ] Confirm a continuously breached condition does not repeat, a stale, repeated, or out-of-order sample does not advance dwell or rearm it, a time jump preserves fired state without fabricating a recovery, GPU adapter change does not attach old state, quota consumed/remaining normalization, amount/missing/expired/disabled states, a changed or superseded generation does not deliver stale quota values, no false reset from elapsed time, no cross-account transfer, and no provider request from notification settings.
- [ ] Record whether a time-sensitive notification is discarded rather than displayed late when the shell cannot show it immediately.
- [ ] Do not change a real user's notification or focus settings during implementation or CI.
- [ ] If actual Windows acceptance is unavailable, record each unverified check and obtain explicit maintainer disposition on the exact reviewed head before merge.
