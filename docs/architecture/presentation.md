# Presentation

## Features

[Core presentation](../../src/BaboJUPulse.Core/Presentation/) keeps WPF out of decisions. Popup, Settings, Enrollment and Dialogs share controls and account projections through SharedUi. The popup and icon tooltip evaluate freshness from the original observation time using an injected clock. Keep a retained value visibly stale.

One Add account invocation uses one window. Availability comes from one collection snapshot and the provider catalog. Keep unavailable options visible with their reason. Local path discovery suggests candidates only. Changing a target invalidates prior consent and a late result cannot replace user input.

Settings owns one draft. Account ordering previews immediately. Cancel restores the last applied order. Keep unknown IDs when the snapshot cannot establish that an account was removed. The separate display preference file contains local IDs and legacy metric configuration. Legacy visibility settings cannot change the four fixed tiles.

```text
validate thresholds -> refresh accounts -> collect confirmations
    -> save order -> save notifications -> apply startup intent
```

Each successful section becomes the baseline immediately. Stop on the first failure and keep pending sections available for retry. A session that has closed cannot publish a late preview into a newer session.

## Relationships

- **[Accounts](accounts.md)** — Reads available accounts and sends enrollment, rename, disable, rebind and removal requests for the selected ID.
- **[Notifications](notifications.md)** — Applies validated alert preferences and publishes the result of a successful save.
- **[Startup registration](startup.md)** — Reads registration state and submits only confirmed changes at Apply.
