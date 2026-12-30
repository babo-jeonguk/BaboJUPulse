# Tray

## Features

- Shows the tray icon, and shows it again after Explorer restarts.
- Opens the popup, the enrollment window, Settings and dialogs on the right monitor, inside its work area and at its scale.
- Closes the popup when it loses focus, except while a dialog of it is open or a read that the user started is running.
- Shows the latest reading of each source, also when readings arrive faster than the windows can draw.
- Supplies the Windows services that the portable modules need, such as the key store, the registry and the notification area.

Decision: [tray-first integration](../adr/0003-taskbar-integration-strategy.md).

## Relationships

- **Presentation**: window events, user actions, the latest readings and the state of each account.
- **Accounts**: the key store, the registered providers, and account operations by local account ID.
- **Provider adapters**: the request to build the provider catalog and the adapters in it.
- **Notifications**: metric observations, access to quota readings, and the way to show a notification.
- **Startup registration**: access to the current user's registry and the path of the running program.
