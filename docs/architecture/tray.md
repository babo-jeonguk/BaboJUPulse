# Tray

## Features

[Tray](../../src/BaboJUPulse/Tray/) owns the icon, popup, dialogs and Windows adapters. An Explorer restart recreates the icon without restarting monitoring. A bounded buffer retains the latest reading per collector and schedules at most one dispatcher drain. Drains queued before shutdown become harmless after delivery stops.

The WPF window supplies live visibility, activation, modal and manual-read state to the portable dismissal decision. The host owns the 400 ms opening guard and coalesces deferred checks. Escape and explicit close remain distinct from losing focus. An owned dialog must not reopen an already dismissed popup.

Convert the selected work area to device-independent units at its effective DPI, preserving negative origins. Clamp size and position with a 12-DIP margin. Anchor the popup at the bottom right and center enrollment on its owner's monitor.

## Relationships

- **[Presentation](presentation.md)** — Forwards window events, user actions, latest readings and account projections. Renders the returned view state.
- **[Accounts](accounts.md)** — Supplies the Windows key store and registered provider compositions to the account manager. Routes operations by local account ID.
- **[Provider adapters](providers.md)** — Builds the ordered catalog from provider descriptions and creates the provider compositions.
- **[Notifications](notifications.md)** — Supplies metric observations, quota read callbacks and the shell notification sink.
- **[Startup registration](startup.md)** — Supplies access to the current-user registry and the path of the running executable.
