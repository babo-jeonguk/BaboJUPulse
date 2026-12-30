# Windows host

## Features

[App](../../src/BaboJUPulse/App.xaml.cs) requests software rendering before creating WPF surfaces. The app runs as a normal Windows user with explicit shutdown. Hiding the popup leaves monitoring alive.

```text
startup -> initialize theme and popup -> acquire account ownership
                                         |-- already owned -> exit before creating the icon
                                         |-- unavailable   -> show quota failure, keep metrics
                                         +-- acquired      -> load accounts and monitor
```

Exit stops UI and notification delivery before cancellation. A two-second grace period limits the wait for reads. Work that outlives the wait retains the resources it still uses. A timeout cannot establish successful cleanup.

See [desktop stack](../adr/0001-windows-desktop-stack.md) and [tray-first integration](../adr/0003-taskbar-integration-strategy.md).

## Relationships

- **[Tray](tray.md)** — Creates the icon, popup, account controller and UI updater. Supplies dispatcher callbacks and the exit command.
- **[System metrics](metrics.md)** — Starts the collectors with independent intervals and a delivery callback. Requests cancellation during shutdown.
