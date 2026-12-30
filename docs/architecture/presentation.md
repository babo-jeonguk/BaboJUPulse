# Presentation

## Features

- Decides what the popup, the icon tooltip, enrollment, Settings and dialogs show, without depending on WPF.
- Marks a reading as stale by the time of its observation, and keeps showing it.
- Lists every provider when the user adds an account, with the reason when one is unavailable.
- Suggests local paths for enrollment. A late suggestion never replaces what the user entered, and changing the target asks for consent again.
- Holds Settings changes in one draft until Apply. The popup previews a new account order at once, and Cancel restores the last applied one.
- Applies the sections of Settings in order and stops at the first failure. Saved sections stay saved, and the rest can be tried again.

Decisions: [enrollment paths](../adr/0017-antigravity-per-selection-approval-and-enrollment-path-discovery.md), [registration ownership](../adr/0014-windows-sign-in-startup-registration.md), [notification preferences](../adr/0015-tray-icon-notifications.md).

## Relationships

- **Accounts**: requests to enroll, rename, disable, rebind or remove the selected account.
- **Notifications**: validated alert preferences after a successful save.
- **Startup registration**: the changes that the user confirmed.
