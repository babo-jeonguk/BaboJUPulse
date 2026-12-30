# Architecture

The Windows tray process joins WPF and Windows adapters to portable Core modules. The legacy status line helper runs separately. See [product scope](product-scope.md) for planned capabilities.

## Modules

| Module | Responsibility |
| --- | --- |
| [Windows host](architecture/host.md) | Assemble the tray process and own its lifetime. |
| [System metrics](architecture/metrics.md) | Collect independent CPU, physical RAM and GPU observations. |
| [Tray](architecture/tray.md) | Connect the Windows shell and WPF windows to portable behavior. |
| [Presentation](architecture/presentation.md) | Project readings and account state into the popup, enrollment flow and Settings draft. |
| [Accounts](architecture/accounts.md) | Own the local collection, protected bindings and per-account refresh lifetimes. |
| [Provider adapters](architecture/providers.md) | Translate a provider-specific authorization context and response into quota state. |
| [Notifications](architecture/notifications.md) | Evaluate opt-in conditions and admit bounded local delivery attempts. |
| [Startup registration](architecture/startup.md) | Inspect and change the current Windows user’s sign-in registration. |
| [Status line helper](architecture/helper.md) | Forward legacy Antigravity status input without disturbing terminal output. |

## Relationships

Each arrow points from a sender to its recipients at runtime. A callback can carry data back across an interface without a reverse source dependency.

```text
Windows host -> Tray, System metrics
System metrics -> Tray
Tray -> Presentation, Accounts, Provider adapters, Notifications, Startup registration
Presentation -> Accounts, Notifications, Startup registration
Accounts -> Provider adapters
Provider adapters -> Accounts
Notifications -> Tray
Startup registration -> Tray
Status line helper -> Provider adapters
```

## Source boundaries

Within the app and Core, parents assemble children. Siblings share code through their level's shared folder. [ADR-0028](adr/0028-folder-dependencies.md) defines the permitted references and enforcement. The app can use Core. Core keeps WPF out of its portable logic. The provider helper [WindowsPathIdentity](../src/BaboJUPulse.Core/Providers/Shared/LocalContext/WindowsPathIdentity.cs) uses a Windows handle to resolve directories across drive substitutions and short names.

[Shared inputs](../src/BaboJUPulse.Core/SharedDomain/SharedInputs/) hold metric and quota contracts, preference storage and serialized operations. Accounts, Notifications and Startup share these contracts without importing each other. See [coding standards](../CODING_STANDARDS.md) for design rules and [ADRs](adr/) for decision history.
