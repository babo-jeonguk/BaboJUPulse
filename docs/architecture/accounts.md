# Accounts

## Features

- Keeps several accounts side by side, each identified by a local ID and never by its alias, position or path.
- Saves the collection and its protected bindings for the current Windows user. Only one running process owns them.
- Refreshes each account with automatic refresh on its own schedule. An account with manual refresh is read only when the user asks for it.
- Keeps accounts independent. A slow or failed one delays neither the others nor the system metrics.
- Stops automatic refresh after an authentication, support or identity failure.
- Discards the result of a read when its account was changed or removed in the meantime.
- Remembers an unfinished cleanup across restarts until it succeeds.
- Opens a damaged collection read-only and keeps the original file for [recovery](../account-recovery.md).

Decisions: [credential ownership](../adr/0007-account-identity-and-credential-ownership.md), [concurrent accounts](../adr/0011-concurrent-provider-accounts.md), [several accounts of one provider](../adr/0012-staged-same-provider-accounts.md).

## Relationships

- **Provider adapters**: enrollment settings and read requests, each for one account.
