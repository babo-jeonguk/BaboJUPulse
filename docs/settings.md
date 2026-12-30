# Settings

Open **Settings** from the [Tray Popup](../README.md). Only one draft is open at a time.

## Save or discard

Reorder accounts to preview the list in the popup. Metric tiles stay fixed. **Restore defaults** stages changes. Choose **Apply** to save and keep the window open.

```text
Apply -> validate and confirm -> account order -> notifications -> startup
                                   | failure        | failure       | failure
                                   +----------------+---------------+
                                                    v
                                      stop and keep earlier saves
```

Correct a failed section and retry. **Cancel** closes immediately and discards only unsaved changes. Closing with X, Escape or Alt+F4 asks before discarding a changed draft. **Keep editing** preserves it.

Account order and notifications have separate preference files. A warning about an unreadable file means the app has loaded defaults and preserved the original. Applying an unrelated section leaves that file untouched. Change the affected section or restore its defaults and apply to replace or remove the file.

## Notifications

Enable **Notifications**, then enable **Resource alerts**, **Quota alerts** or both. Adjust the alert and clear thresholds and choose **Apply**. Restoring and applying notification defaults turns alerts off.

| Category | Default alert | Default clear |
| --- | --- | --- |
| Resources | At least 90% for 30 seconds with fresh samples at most five seconds apart | At or below 85% |
| Quotas | At least 90% used in an eligible window | At or below 85% used |

Resources cover CPU, RAM, GPU utilization and dedicated GPU memory with known capacity. Quota alerts need current percentage data. Manual Antigravity readings are excluded. Missing or stale readings cannot clear an alert. A recovery means the app observed lower usage. A reset time alone cannot establish recovery.

After clearing, the same condition has a five-minute repeat interval. The app attempts at most one notification every 30 seconds. Windows quiet time and notification settings can suppress delivery. The app keeps no history and does not retry a missed alert. Messages omit account aliases and credentials.

## Start with Windows

Turn **Start with Windows** on or off and choose **Apply**. Registration applies only to the current user and requires a local executable. Windows can delay or disable a registered app. Check **Settings > Apps > Startup** in Windows or use Task Manager.

If the executable moved, select **Repair** and apply to register the current path. To remove a stale entry, turn the switch off and apply. Confirm the requested change. A conflicting or unrecognized entry is preserved. Review it manually before proceeding.

If the registration is unavailable or denied, a Windows policy or permission prevents access to it. Read the message in Settings, check your Windows permissions and the Startup Apps policy, then reopen Settings. Do not edit the registry value of another user or application.

Disable startup before deleting the executable. Deleting the file alone leaves the [registration](adr/0014-windows-sign-in-startup-registration.md) behind.
