# Provider adapters

## Features

- Reads the quota of Codex, OpenCode Go, Claude Code and Antigravity, each through its own adapter.
- Describes each provider in one place, so that accounts and presentation need no provider-specific logic. An unknown provider gets the most restricted capabilities.
- Checks that a reading belongs to the enrolled account as far as the provider can prove it.
- Leaves out a field that the provider does not supply, and classifies every failure.
- Keeps credentials and raw responses inside the adapter.

Decisions: [provider description](../adr/0027-provider-description.md), [quota sources](../adr/0006-provider-quota-sources.md), [OpenCode Go usage](../adr/0025-opencode-go-exact-usage.md), [Claude Code usage](../adr/0023-claude-code-direct-usage-read.md), [Antigravity refresh](../adr/0021-single-action-antigravity-refresh.md).

## Relationships

- **Accounts**: an observation for one account with its quota windows, time and identity evidence, or a classified failure.
