# Architecture

The modules of BaboJUPulse and which ones connect.

## Modules

| Module | Responsibility |
| --- | --- |
| [Windows host](host.md) | Assemble the tray process and own its lifetime. |
| [System metrics](metrics.md) | Collect independent CPU, physical RAM and GPU observations. |
| [Tray](tray.md) | Connect the Windows shell and WPF windows to portable behavior. |
| [Presentation](presentation.md) | Project readings and account state into the popup, enrollment flow and Settings draft. |
| [Accounts](accounts.md) | Own the local collection, protected bindings and per-account refresh lifetimes. |
| [Provider adapters](providers.md) | Translate a provider-specific authorization context and response into quota state. |
| [Notifications](notifications.md) | Evaluate opt-in conditions and admit bounded local delivery attempts. |
| [Startup registration](startup.md) | Inspect and change the current Windows user's sign-in registration. |

## Relationships

```text
Windows host -> Tray, System metrics
System metrics -> Tray
Tray -> Presentation, Accounts, Provider adapters, Notifications, Startup registration
Presentation -> Accounts, Notifications, Startup registration
Accounts -> Provider adapters
Provider adapters -> Accounts
Notifications -> Tray
Startup registration -> Tray
```
