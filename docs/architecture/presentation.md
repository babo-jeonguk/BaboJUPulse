# Presentation

## Features

- Decides what the popup, the icon tooltip, enrollment, Settings and dialogs show, without depending on WPF.
- Marks a reading as stale by the time of its observation, and keeps showing it.
- Lists every provider when the user adds an account, with the reason when one is unavailable.
- Suggests local paths for enrollment. The user chooses, and changing the target asks for consent again.
- Holds Settings changes in one draft until Apply. Cancel restores the last applied state.
- Applies the sections of Settings in order and stops at the first failure. Saved sections stay saved, and the rest can be tried again.

## Relationships

- **Accounts**: requests to enroll, rename, disable, rebind or remove the selected account.
- **Notifications**: validated alert preferences after a successful save.
- **Startup registration**: the changes that the user confirmed.
