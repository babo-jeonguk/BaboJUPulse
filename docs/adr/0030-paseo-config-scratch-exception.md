# ADR-0030: Let paseo.json name scratch folders

- **Status:** Accepted
- **Date:** 2026-12-31
- **Deciders:** Maintainer
- **Related:** [ADR-0002](0002-static-analysis-and-architecture-enforcement.md), [BaboJUGitInit `paseo.json`](https://github.com/babo-jeonguk/BaboJUGitInit/blob/v1.2.0/templates/%7B%7Bcommon%7D%7D/paseo.json)

## Context

Paseo runs the commands in `paseo.json` when it creates or archives a worktree. The file from BaboJUGitInit copies the ignored notes in `.scratch/` between the main checkout and the worktree. Without it, archiving deletes the notes of that worktree.

The public-content checker rejects this file. Its `scratch-artifact` rule stops a published text from pointing to a note that its reader cannot open. In `paseo.json` the same pattern is a command that names folders, not a pointer for a reader, so the rule reports a false positive.

## Decision

The checker skips the `scratch-artifact` rule for `paseo.json` in the repository root.

Every other rule still applies to that file. The rule still applies to every other file, to a `paseo.json` in another folder, and to commit messages, titles, and bodies.

## Consequences

### Positive

- The file from BaboJUGitInit works here unchanged.

### Negative and accepted risks

- A reference to one particular note in `paseo.json` is no longer found automatically. Review has to find it. The file holds only commands and rarely changes.

## Alternatives considered

- **Allow the folder names everywhere.** Rejected because documents and pull requests could then point to notes that their readers cannot open.
- **Copy the whole `.scratch/` directory.** Rejected because it differs from BaboJUGitInit and copies old notes into every worktree.
- **Leave out `paseo.json`.** Rejected because the notes then have to be copied by hand before each archive.
