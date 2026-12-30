# Notifications

## Features

- Alerts on resource use and quota when the user turned the alert on.
- Uses the readings that other modules already collected and starts no read of its own.
- Alerts on a resource only after its use stayed high over several observations in a row.
- Alerts on quota only from a current window of an enabled account.
- Drops an alert that is no longer current instead of delivering it late.
- Leaves monitoring unaffected when a delivery fails.

Decision: [notification delivery](../adr/0015-tray-icon-notifications.md).

## Relationships

- **Tray**: a notification to show now. Its acceptance does not prove that Windows displayed it.
