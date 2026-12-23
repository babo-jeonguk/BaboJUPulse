# ADR-0022: Parallel CI jobs and a separate pull request text check

- **Status:** Accepted
- **Date:** 2026-12-23
- **Deciders:** Maintainer
- **Related:** [Issue #119](https://github.com/babo-jeonguk/BaboJUPulse/issues/119), [ADR-0002](0002-static-analysis-and-architecture-enforcement.md), [ADR-0019](0019-change-scoped-local-validation.md)

## Context

The `build` check ran every gate in one sequential Windows job and took 8 to 9 minutes. The title and body check was one of its steps, so a text edit restarted all of it and cancelled a run in progress. The workflow asks for a body edit after the review.

## Decision

- `ci.yml` runs two Windows jobs at the same time. `checks` runs the public-content and formatting gates. `test` runs the build, all tests, the repository-policy tests, and helper publishing.
- `build` keeps its name, because branch protection requires it. It depends on both jobs, always runs, and passes only when both succeeded. GitHub skips a job whose dependency failed, and a skipped check does not block a merge.
- The `pr-text` workflow checks the title and body when a pull request is opened, updated, reopened, or edited. An edit starts no other CI job.
- `merge.sh` requires `pr-text`, as it does `documentation`. Branch protection does not change.

Every gate command still runs on every push to a pull request and to `main`.

## Consequences

### Positive

- The slowest job decides the duration, not the sum of all gates.
- A body edit after the review no longer repeats the build or discards one in progress.

### Negative and accepted risks

- The server no longer blocks a merge when the title or body contains prohibited content. The merge procedure does. A merge outside `merge.sh` can miss it.
- Changing the base branch of a pull request is also an edit, so it no longer restarts `build`. Branch protection still requires a branch that is up to date with `main`.
- Restore runs twice, once in each Windows job.

## Alternatives considered

- **Require `pr-text` in branch protection.** Declined by the maintainer.
- **Require each job in branch protection instead of `build`.** Rejected because every later change to the jobs would need a settings change.
- **Skip the build for documentation-only commits.** Rejected because the final head must pass every gate.
