# Antigravity

BaboJUPulse reads the quota of Antigravity only when you choose **Refresh** on the account. Each time, it starts the Antigravity CLI that you chose once, with a fixed command that asks for the usage. It sends no message to a model, reads no sign-in files, and does not repeat the read by itself.

The answer does not say which subscription it belongs to. The values are therefore marked as unverified, and the alias is only a label.

## Before you start

- Install the Antigravity CLI for Windows, version 1.5.24 or later, and sign in. An older version can disturb an open session and spend quota on it. BaboJUPulse does not check the version. See [ADR-0026](adr/0026-antigravity-refresh-with-open-sessions.md).
- Only one Antigravity account is possible. A disabled account or an unfinished removal takes that place too.
- A CLI inside WSL is not used.

## Add an account

1. Open the **Tray Popup** and choose **Add account**, then Antigravity. The tile shows `Already added` while an Antigravity account exists.
2. Enter an alias and choose `antigravity.exe` or `agy.exe`. A file found on this computer is offered for you to confirm.
3. Give your consent and choose **Add account**.

BaboJUPulse accepts a Windows x64 program with a valid Google signature. It inspects the file without starting it, and checks it again before each read. An update of the CLI at the same path keeps working. A valid signature does not prove that the CLI gives an answer that BaboJUPulse can read, and a file that is replaced between the check and the start is not noticed.

The new account shows `Not checked` until your first refresh.

## Refresh

Choose **Refresh** on the account. There is no second confirmation. Refresh is available again two minutes after the last read, and a click during a read is ignored. Sessions of the CLI can stay open. Closing the popup does not cancel the read.

The CLI is stopped, together with the processes that it started, when it takes too long. BaboJUPulse tells this one process not to update itself. Your other CLI sessions and settings do not change, but the CLI can change its own files as in any other start.

## What is shown

| Status | Meaning |
| --- | --- |
| `Not checked` | No read since BaboJUPulse started, or since the account was enabled or added again |
| `Refreshing` | A read is running. Older values stay stale until it ends |
| `Current (unverified)` | The read succeeded. The time is that of the read, because Antigravity gives none |
| `Stale` | The value is old. Its original time stays visible |
| `No subscription quota` | The answer had no subscription quota, for example with an API key. This is not zero |
| `Refresh failed`, `Unsupported`, `Malformed`, `Provider error` | The read failed. The earlier value keeps its time |
| `Expired` | The reset time of this window has passed. The value is not replaced by zero |
| `Sign-in required` | Sign in with the CLI, then remove the account and add it again |
| `Re-add account` | The chosen program no longer passes the check, or the account comes from an earlier version. Remove it and add it again |

A value that Antigravity leaves out or that makes no sense stays unavailable. Values are kept only until BaboJUPulse exits. Antigravity accounts send no quota or recovery alerts, because their values are unverified.

## Change the sign-in

Remove the account before you sign in to the CLI with another one, then add it again. BaboJUPulse cannot notice a change of the sign-in by itself.

## Accounts from an earlier version

Earlier versions could receive the quota through a `statusLine` command in Antigravity's settings. That no longer exists.

1. An Account that used it shows `Re-add account` and is not read. It still occupies the single Antigravity Account. Remove it and add Antigravity again. Removing it also deletes its old capture files.
2. BaboJUPulse does not edit Antigravity's settings. In `%USERPROFILE%\.gemini\antigravity-cli\settings.json`, delete the `statusLine` entry whose command names `BaboJUPulse.Antigravity.StatusLine.exe`. If you had put that command in your own status line script, remove it there instead.
3. Then delete the helper file.

If removal reports incomplete cleanup, try it again. The Account keeps the reference to its capture until the cleanup succeeds.
