# Windows host

## Features

- Runs one tray process for each Windows user, without administrator rights. A second start exits before it shows an icon.
- Keeps monitoring while the popup is hidden, until the user chooses to exit.
- Shows system metrics even when the accounts cannot be opened.
- Stops the interface and notifications first on exit, then waits a short time for reads that still run.

Decisions: [desktop stack](../adr/0001-windows-desktop-stack.md), [tray-first integration](../adr/0003-taskbar-integration-strategy.md).

## Relationships

- **Tray**: the start of the icon, popup, accounts and updates, and the exit command.
- **System metrics**: the start with an interval for each collector, and cancellation on exit.
