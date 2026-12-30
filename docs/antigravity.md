# Antigravity

BaboJUPulse reads the quota of Antigravity only when you choose **Refresh** on the account. Each time, it starts the Antigravity CLI that you chose once, with a fixed command that asks for the quota and not for an answer of a model. It does not repeat the read by itself. BaboJUPulse never reads credentials or transcripts; the CLI uses its own sign-in.

The answer names no account, email, workspace or organization. BaboJUPulse therefore cannot tell which subscription the values belong to and marks them as unverified. The alias is only a label.

## Before you start

- Install the Antigravity CLI for Windows, version 1.5.24 or later, and sign in. An older version can disturb an open session and spend quota on it. BaboJUPulse does not check the version. See [ADR-0026](adr/0026-antigravity-refresh-with-open-sessions.md).
- Only one Antigravity account is possible. A disabled account or an unfinished removal takes that place too.
- A CLI inside WSL is not used.

## Add an account

1. Open the **Tray Popup** and choose **Add account**, then Antigravity. The tile shows `Already added` while an Antigravity account exists.
2. Enter an alias and choose an `antigravity.exe` or `agy.exe` that you trust. BaboJUPulse can offer files from the local folders in `PATH`. For that it reads only the properties of a file, and starts none. It fills the field only while you have not touched it and only when a complete search found one file. Otherwise choose one of the offered files or use **Browse**.
3. Give your consent and choose **Add account**.

BaboJUPulse accepts a Windows x64 program with a valid Google signature. It inspects the file without starting it, and checks it again before each read. A valid signature proves neither that the program is the Antigravity CLI nor that BaboJUPulse can read its answer. A file that is replaced between the check and the start is not noticed.

An update of the CLI at the same path keeps working. To use a program at another path, remove the account and add it again.

The new account shows `Not checked` until your first refresh.

## Refresh

Choose **Refresh** on the account. There is no second confirmation. Refresh is available again two minutes after the last read, and a click during a read is ignored. Sessions of the CLI can stay open, but nobody has proven for every CLI version that a read leaves them alone.

BaboJUPulse stops the process that it started when the read takes too long, and with it the child processes that it still controls. It cannot promise that no other process of the CLI continues. It tells this process not to update the CLI. It never stops another session and does not edit the CLI's settings. What the CLI itself does is outside its control: the CLI can change its own files, and a future version could again affect an open session or spend quota.

Escape, the close button, or a click that takes the focus away closes the popup at once and does not cancel the read. When the popup loses the focus in another way, it stays open until the read ends, and later clicks elsewhere do not close it before that. If another program still has the focus then, the popup closes. Open it again to see the result. The popup also stays open while a dialog of BaboJUPulse is open. When the dialog closes, the popup gets the focus back, or closes if you work in another program by then.

## What is shown

The percentages are the quota **used**, not the quota left. `5h` and `7d` appear only when Antigravity states the length of the window. A label or a name alone says nothing about the length, the plan or credits.

| Status | Meaning |
| --- | --- |
| `Not checked` | No read since BaboJUPulse started, or since the account was enabled or added again |
| `Refreshing` | A read is running. Older values stay stale until it ends |
| `Current (unverified)` | The read succeeded. The time is that of the read, because Antigravity gives none |
| `Stale` | The value is old. Its original time stays visible |
| `No subscription quota` | The answer had no subscription quota, for example with an API key. This is not zero |
| `Refresh failed`, `Unsupported`, `Malformed`, `Provider error` | The read failed. The earlier value keeps its time |
| `Expired` | The reset time of this window has passed. The value is not replaced by zero. A missing or invalid reset time, also one of 1 January 1970, is unavailable, not expired |
| `Sign-in required` | Sign in with the CLI, then remove the account and add it again |
| `Re-add account` | The chosen program no longer passes the check, or the account comes from an earlier version. Remove it and add it again |

A value that Antigravity leaves out or that makes no sense stays unavailable. Values are kept only until BaboJUPulse exits or you disable, remove or replace the account. A read that ends after that is discarded. Antigravity accounts send no quota or recovery alerts, because their values are unverified.

## Change the sign-in

Remove the account before you sign in to the CLI with another one, then add it again. BaboJUPulse cannot notice a change of the sign-in by itself.

## Accounts from an earlier version

Earlier versions could receive the quota through a `statusLine` command in Antigravity's settings. That no longer exists.

1. An Account that used it shows `Re-add account` and is not read. It still occupies the single Antigravity Account. Remove it and add Antigravity again. Removing it also deletes its old capture files.
2. BaboJUPulse does not edit Antigravity's settings. In `%USERPROFILE%\.gemini\antigravity-cli\settings.json`, delete the `statusLine` entry whose command names `BaboJUPulse.Antigravity.StatusLine.exe`. If you had put that command in your own status line script, remove it there instead.
3. Then delete the helper file.

If removal reports incomplete cleanup, try it again. The Account keeps the reference to its capture until the cleanup succeeds.
