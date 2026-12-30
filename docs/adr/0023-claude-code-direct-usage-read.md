# ADR-0023: Claude Code direct usage read

- **Status:** Accepted
- **Date:** 2026-12-23
- **Deciders:** Maintainer
- **Supersedes:** [ADR-0009](0009-claude-code-passive-capture.md), [ADR-0018](0018-bundled-claude-code-helper-and-setup-receipt.md), and [ADR-0020](0020-claude-code-setup-diagnosis.md); [ADR-0013](0013-claude-code-independent-capture-contexts.md) in part: everything about capture. One Account per distinct configuration folder and the single Antigravity Account stay.
- **Related:** [Issue #122](https://github.com/babo-jeonguk/BaboJUPulse/issues/122), [ADR-0006](0006-provider-quota-sources.md), [ADR-0007](0007-account-identity-and-credential-ownership.md)

## Context

Claude Code **Accounts** received their limits through a `statusLine` command that the user pasted into `settings.json`. In real use on Windows this did not work reliably:

- The first session after enrollment became the only accepted producer. A new session or `/clear` with other values was a conflict.
- Claude Code uses one effective `statusLine`. When it starts in the user's home folder, the `.claude` settings there are project settings too, and they override the `statusLine` of another configuration folder.
- Nothing arrived until the user ran Claude Code.

ADR-0009 chose this path because no scriptable read was known. Claude Code has one now: in its stream-json print mode it answers a `get_usage` control request. Several published projects use it, directly or through the official SDK.

The maintainer decided to port that working code instead of designing another path.

## Decision

### Source

Each read starts the installed native `claude.exe` once, sends `initialize` and `get_usage`, takes the answer, closes standard input, and stops the process tree if it is still running after two seconds. A read has 20 seconds. It sends no message to a model. As in TasteCode, it declines or refuses what Claude Code asks meanwhile.

The code is a port. [Third-party notices](../../THIRD_PARTY_NOTICES.md) lists the source files and licences.

| Reference | What is taken |
| --- | --- |
| [TasteCode](https://github.com/Leonxlnx/tastecode) | The request without the SDK, process lifetime, response mapping, executable lookup |
| [conduit](https://github.com/dibstern/conduit) | Configuration folder rule, sign-in failure |
| [rex-pack](https://github.com/boundsj/rex-pack) | New empty working folder |
| [codex-minibar](https://github.com/vertopolkaLF/codex-minibar) | Variables that select another sign-in |
| [CodexBar](https://github.com/steipete/CodexBar) | No self-update during a read |

The read uses no hooks, setting sources, MCP servers, saved session, or IDE connection. The default folder is read without `CLAUDE_CONFIG_DIR`, because naming it makes Claude Code look for its sign-in in other places than an ordinary start does. Any other folder is passed through that variable.

### Differences from the references

The maintainer approved these:

- Only a native `claude.exe` is started. TasteCode starts an npm `claude.cmd` through `cmd.exe`. Current npm packages contain `claude.exe`, so the app starts that file, found with TasteCode's own shim lookup. When the first `claude` command has no native program, Claude Code counts as not found.
- The variables that select another sign-in are removed for the default folder too. codex-minibar removes them only for a chosen folder.
- In one folder, `claude.exe` goes before `claude.cmd`. TasteCode follows the order in `PATHEXT`, which is the same unless someone changed it.
- A reset time must be ISO 8601. JavaScript's `Date.parse` also takes other forms and reads a date without a time as UTC. Claude Code sends full ISO 8601 times.
- The letter case of a model name changes by .NET's rules. They differ from JavaScript's for a few letters, such as `ß` and `İ`.

### Accounts

An Account is one configuration folder. It uses the delegated login of [ADR-0007](0007-account-identity-and-credential-ownership.md). The answer does not name an account, so the keyed binding covers the folder's directory identity, not the person signed in there. Two Accounts cannot use the same folder.

Adding an Account reads the folder once and needs at least one limit. The regular refresh policy then applies, as for Codex. There is no setup step and no waiting or conflict state.

An Account saved by an earlier version is never read. Its binding belongs to the old helper, and its consent did not cover starting Claude Code. Its row asks to remove it and add it again. It does not block its folder. Removal deletes its named capture under the old ownership check.

### Values

A changed answer is a failed read, never a guessed value. Limits that are reported as available but missing are a failed read, not zero. Only the limits and a fixed failure category leave the adapter. The answer, account details, and error output are not shown, stored, or logged.

## Alternatives considered

- **Repair the status line path.** Rejected. The producer rule, the one effective `statusLine`, and the need for an open session come from that source, not from one defect.
- **Read the sign-in token and call the usage endpoint.** Rejected. Other projects do it, but the app would own a provider credential, against ADR-0007.
- **Use the official SDK.** Rejected. It needs a JavaScript or Python runtime beside the app. TasteCode shows that the same request works without it.
- **Read the text of the `/usage` screen.** Rejected. It needs a pseudo terminal and depends on screen text.
- **Convert saved Accounts.** Rejected. The app would start a program that the user did not agree to.

## Consequences

### Positive

- Adding an Account is choosing a folder, and it is checked before it is saved.
- Limits arrive while Claude Code is closed, and sessions do not matter.
- The helper program, setup screen, settings inspection, and capture files are gone.

### Negative and limits

- The usage request is marked experimental in the official SDK and can change.
- A read starts a process and contacts Anthropic through Claude Code's sign-in.
- The app cannot tell that a folder was signed in to another account.
- Existing Accounts must be added again, and the user removes the old `statusLine` entry.
- An earlier build cannot read Accounts added after this decision.

## References

- [Issue #122](https://github.com/babo-jeonguk/BaboJUPulse/issues/122).
- [Claude Code limits](../claude-code.md), [Architecture](../architecture/architecture.md), [Product scope](../product-scope.md), and [GLOSSARY](../../GLOSSARY.md).
