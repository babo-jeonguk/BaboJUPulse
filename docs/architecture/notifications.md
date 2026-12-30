# Notifications

## Features

[Notification policy](../../src/BaboJUPulse.Core/SharedDomain/Notifications/) uses existing readings. It starts no collectors or provider calls. Resource dwell uses monotonic time and distinct observations. Preserve discontinuities when updates coalesce so an intervening low, failed or out-of-order sample breaks an incomplete streak.

Only current, enabled, unsuspended percentage windows can trigger or clear quota conditions. Compare remaining quota internally and display usage. An elapsed reset or missing window cannot establish recovery. Retiring an account generation invalidates its condition state.

Select simultaneous candidates fairly within bounded state. Revalidate freshness, preferences and generation at admission. Keep no backlog of stale alerts. Sink failures leave monitoring operational. See [notification delivery](../adr/0015-tray-icon-notifications.md).

## Relationships

- **[Tray](tray.md)** — Submits a time-sensitive notification through the injected icon sink. A successful submission cannot prove Windows displayed it.
