# Managing accounts

Open **Add account** in the [Tray Popup](../README.md#accounts). Choose a provider, enter an alias and confirm the target before consenting. A single local match can fill an untouched field. Use **Browse** to choose another target. Changing the target clears consent.

The collection supports 32 configured or recoverable accounts. Disabled accounts and incomplete removals still count. Select the intended row before changing it. Aliases can repeat, and separate local contexts cannot prove separate subscriptions.

## Codex

Choose a trusted Windows-native executable. Sign in with Codex before adding the account. The first account can use the default home. Each additional account needs a distinct existing home already signed in to the intended subscription. Switching executables or using a different spelling of the same path cannot separate accounts.

The app asks the local app-server for the account and rate limits. Codex handles login and token refresh. Do not copy authentication files. If the identity changes, confirm the intended sign-in before rebinding.

## Claude Code

Use a different existing configuration folder for each account. The first read must return limits before the account can be added. See [Claude Code limits](claude-code.md) for setup, sign-in errors and removal of an older status line.

## OpenCode Go

Enter a separate key for each account. The alias and workspace identity are unverified. Consent allows the app to store the key in Windows Credential Manager and send it to the [status and fallback usage endpoints](adr/0025-opencode-go-exact-usage.md). The row shows consumption over five hours, seven days and one month. Plan, banked resets and source time may be unavailable.

Replacing a key removes the selected account before starting a new enrollment. Canceling after removal cannot restore it. Revoke unwanted keys in OpenCode Console. Local removal cannot revoke provider access. If cleanup fails, retry it before replacing the account.

## Antigravity

Only one account can occupy the shared local sign-in, including disabled accounts and pending cleanup. It uses [manual refresh](antigravity-manual-refresh.md). An account from an earlier version that used the status line shows `Re-add account`. [Remove it and add it again](antigravity-manual-refresh.md#accounts-from-an-earlier-version).

## Refresh and failures

Automatic reads normally run about every ten minutes, with some variation. A retained observation becomes stale after thirty minutes. For automatically polled accounts, popup or manual refresh must wait at least two minutes after the last read and respect retry delays. Authentication, permission, binding and identity failures can suspend polling. Resolve the reported problem before retrying.

Manual Antigravity has its own refresh rules. Opening the popup cannot trigger its CLI. One account's failure leaves other accounts and system metrics running.

## Local data

Local account records contain aliases, selected paths, settings, opaque references and binding information. Windows Credential Manager holds protected keys separately. Keep account files, logs, keys and provider responses private. Local protection cannot defend against administrators, same-user malware or copied profiles.

If the app cannot establish ownership, follow [account recovery](account-recovery.md). Never hand-edit records to bypass a binding or cleanup warning.
