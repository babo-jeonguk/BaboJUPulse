# ADR-0029: Remove Antigravity passive capture

- **Status:** Accepted
- **Date:** 2026-12-30
- **Deciders:** Maintainer
- **Supersedes:** [ADR-0010](0010-antigravity-passive-capture.md); [ADR-0016](0016-antigravity-manual-quota-refresh.md) in part: the coexistence with passive Accounts and the rollback to passive capture. One Antigravity Account stays the limit.
- **Related:** [Issue #194](https://github.com/babo-jeonguk/BaboJUPulse/issues/194), [ADR-0022](0022-parallel-ci-jobs-and-separate-text-check.md), [ADR-0023](0023-claude-code-direct-usage-read.md)

## Context

ADR-0016 made the manual CLI read the only source for a new Antigravity **Account**. The passive status line source stayed for Accounts from earlier builds. It needs a separate helper executable, a publish step in CI, and most of the code of the Antigravity adapter.

The repository has published no release, so only a local build can have saved such an Account. The live acceptance of the passive source on Windows was never completed.

## Decision

### Source

The manual read is the only Antigravity source. The helper project and the passive reader, parser, and writer are removed.

### Earlier Accounts

They are treated as ADR-0023 treats earlier Claude Code Accounts:

- An Account saved with the passive source is never read. Its row asks to remove it and add it again.
- It is not converted, because its consent did not cover starting the CLI.
- It occupies the single Antigravity Account until it is removed.
- Removal deletes its named capture under the existing ownership check.
- BaboJUPulse does not edit Antigravity settings. The user removes the old `statusLine` command.

### CI

The step that publishes the helper is removed from `ci.yml`, together with the workflow test that requires it and the `helper-publish` name in the local validation. The step goes first, in its own pull request, because the gate rules do not allow it in the same one as the code.

Nothing replaces the step. Its only subject was the helper executable. Every other gate stays as it is.

## Consequences

### Positive

- Antigravity has one source, one consent, and one set of failure states.
- CI no longer builds a self-contained program that no new Account uses.

### Negative and accepted risks

- An earlier passive Account must be removed and added again, and it then needs **Refresh** for each read.
- An old `statusLine` command stays in the user's settings until the user removes it.
- Between the two pull requests the helper is still built and tested with the solution, but no gate checks its self-contained publish.

## Alternatives considered

- **Keep the passive source for earlier Accounts.** Rejected. It keeps the whole path for records that only a local build can have.
- **Remove the helper only.** Rejected. The reader would wait for data that nothing writes.
- **Convert saved Accounts.** Rejected. The app would start a program that the user did not agree to.
