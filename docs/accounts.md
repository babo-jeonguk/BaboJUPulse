# Accounts

What every account has in common, whatever its provider. For setup and messages of one provider, see [Codex](codex.md), [Claude Code](claude-code.md), [OpenCode Go](opencode-go.md) or [Antigravity](antigravity.md).

## Add an account

1. Open the **Tray Popup** and choose **Add account**, then a provider.
2. Enter an alias and what the provider needs, as its guide describes.
3. Check it and give your consent. A later change of it clears the consent.

The collection holds 32 accounts. Disabled accounts, incomplete removals and accounts that need recovery count too.

Aliases can repeat, so check the selected row before you change an account. Two sign-ins on this computer do not prove two separate subscriptions.

## Refresh

Accounts with automatic refresh are read about every ten minutes, with some variation. Opening the popup or choosing **Refresh** reads such an account again when at least two minutes have passed since the last read and the provider asked for no longer delay.

A provider can allow manual refresh only. Its guide says so, and its accounts are read only when you choose **Refresh**.

A value becomes stale after thirty minutes and stays visible.

## When a read fails

A problem with the sign-in, the permission, the saved binding or the identity can stop the regular reads of an account. Fix the reported problem before you try again. Other accounts and the system metrics continue.

## Remove an account

Removing an account deletes its local record and any protected key. It does not sign you out, revoke access at the provider, or change the provider's own files. If the cleanup fails, try the removal again before you add a replacement.

## Data on this computer

The account records hold aliases, chosen paths, settings and binding information. Keys are kept separately in Windows Credential Manager. Keep account files, logs, keys and provider responses private. This protection does not stop an administrator, malware that runs as your user, or someone with a copy of your profile.

When the saved accounts cannot be read, follow [account recovery](account-recovery.md). Never edit a record to get around a binding or cleanup warning.
