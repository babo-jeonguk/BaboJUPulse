# BaboJUPulse

Check system load and AI coding quotas from the Windows notification area. BaboJUPulse runs in the tray without a main window. Quota monitoring, alerts and sign-in startup are off by default.

## Run from source

Use Windows 10 version 2004 (build 19041) or later, including Windows 11, with Git and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). You can run the app without administrator rights.

```powershell
git clone https://github.com/babo-jeonguk/BaboJUPulse.git
cd BaboJUPulse
./scripts/setup-dev.ps1
dotnet run --project src/BaboJUPulse -c Release
```

Find the **Tray Icon** in the notification area or its overflow and choose **Open BaboJUPulse**. Closing the **Tray Popup** keeps monitoring active. Choose **Exit** from the icon menu to stop it.

## Read system metrics

| Fixed tile | What it shows | Typical interval | Stale after |
| --- | --- | --- | --- |
| CPU | Busy time | 1 second | 3 seconds |
| RAM | Physical memory used and total in GiB | 1 second | 3 seconds |
| GPU | Busiest engine utilization | 2 seconds | 6 seconds |
| Dedicated GPU memory | Used memory and available capacity information | 2 seconds | 6 seconds |

Check the observation time before relying on a reading. A stale tile retains an older value. Warm-up, failed reads and unsupported measurements are distinct from zero.

GPU coverage depends on Windows counters, hardware and drivers. The supported mapping requires one non-software adapter with one physical node. Readings may differ from Task Manager. Temperature readings and a persistent taskbar readout are outside the current release.

## Accounts

Choose **Add account** and confirm the local sign-in or key you want to use. Select a row to see its quota windows, resets and actions. Available fields depend on the provider.

| Provider | What you need | How to check usage |
| --- | --- | --- |
| [Codex](docs/accounts.md#codex) | Windows-native executable and a signed-in Codex home | Local app-server reads |
| [Claude Code](docs/claude-code.md) | Installed Claude Code and a signed-in configuration folder | Local usage reads |
| [OpenCode Go](docs/accounts.md#opencode-go) | A key entered in the masked dialog | OpenCode Console status and usage requests |
| [Antigravity](docs/antigravity-manual-refresh.md) | Approved Google-signed Windows CLI | Select **Refresh** for each read |

See [managing accounts](docs/accounts.md) for multiple accounts, credential storage and refresh limits. If the saved collection is read-only, follow [account recovery](docs/account-recovery.md) before changing files.

## Settings

Open **Settings** from the popup to reorder accounts, set alert thresholds or start the app at sign-in. See [Settings](docs/settings.md) for saving changes, alert delivery and repairing a moved executable.

## Project

- [Product scope](docs/product-scope.md) and [architecture](docs/architecture/architecture.md)
- [Report an issue, set up the development environment or contribute](CONTRIBUTING.md)
- [Report a vulnerability privately](SECURITY.md)
- [MIT license](LICENSE) and [third-party notices](THIRD_PARTY_NOTICES.md)
