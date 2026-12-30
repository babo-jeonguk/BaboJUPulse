# Provider adapters

## Features

Each [provider folder](../../src/BaboJUPulse.Core/Providers/) owns input validation, composition, read mechanism, mapping and its [provider description](../adr/0027-provider-description.md). Register descriptions once in the app. Adding a provider must leave shared account and presentation logic independent of provider identifiers. An unknown provider receives conservative capabilities.

| Adapter | Read boundary |
| --- | --- |
| Codex | Own a short-lived app-server child. Match replies to the initialization, account and rate-limit requests. Reject an identity change during the read and terminate the process tree on timeout. |
| OpenCode Go | Verify the protected key binding before each request. Try [exact usage](../adr/0025-opencode-go-exact-usage.md) first and fall back to the usage endpoint. Keep a missing workspace identity explicit. |
| Claude Code | Use the selected configuration directory and an isolated child environment for a [direct usage read](../adr/0023-claude-code-direct-usage-read.md). Discard raw child output. |
| Antigravity | Start one [explicit manual read](../adr/0021-single-action-antigravity-refresh.md) for each request. Check the selected executable before every start. |

Providers share local directory identity, strict JSON checks and the cleanup of captures that earlier versions left. A record of a [removed passive source](../adr/0029-remove-antigravity-passive-capture.md) is never read. No adapter imports another. Keep credentials and raw responses out of presentation state.

## Relationships

- **[Accounts](accounts.md)** — Returns an account-scoped observation with available windows, timing and identity evidence, or a classified failure. Missing fields remain absent.
