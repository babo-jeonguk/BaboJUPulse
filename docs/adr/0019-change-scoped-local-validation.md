# ADR-0019: Change-scoped local validation with CI as merge evidence

- **Status:** Accepted; superseded in part by [ADR-0031](0031-review-before-pull-request.md) for the draft pull request that starts CI before the review
- **Date:** 2026-12-23
- **Deciders:** Maintainer
- **Related:** [ADR-0002](0002-static-analysis-and-architecture-enforcement.md), which keeps every analyzer and CI gate described here

## Context

The local workflow required a validated snapshot for every slice and a full local run on the final commit, repeated whenever that commit changed. CI already runs every gate on every pull request, on Windows, where the product runs. The local runs repeated that work, and one full run executed the documentation checks three times.

## Decision

- Before a push, one command, `validate.sh changed`, selects the local gates from the changed paths. A path that no rule recognizes selects every local gate.
- The command names the gates it leaves to CI and never reports them as passed.
- Each worktree remembers the last commit that passed completely, and the next run covers only what changed since then.
- The per-slice snapshot and checkpoint evidence is removed. Slices remain coherent commits with focused tests.
- A full local run is optional.
- A draft pull request starts CI before the review, and both run at the same time.
- `build` and `documentation` must both pass on the exact final head before a merge. `merge.sh` offers no waiver for a required check.

CI steps, analyzer configuration, and branch protection do not change.

## Consequences

### Positive

- Local work repeats less of what CI does.
- One command replaces a choice of profiles, so a gate is not missed by choosing the wrong one.
- The merge evidence comes from the platform the product runs on.

### Negative and accepted risks

- A defect outside the selected gates appears in CI instead of before the push. The Antigravity native tests, the documentation wrapper tests, and helper publishing run only in CI by default.
- The selection follows path patterns, not dependencies. Deleting a source file that a document links to selects no documentation check locally.
- A CI outage blocks merging, because no local result replaces a required check.
- Individual commits inside a branch no longer carry their own validation record. Only pushed heads and the final head do.
- Branch protection requires only `build`. The `documentation` requirement is enforced by the merge procedure, not by the server.

## Alternatives considered

- **Keep the per-slice and full local gates.** Rejected because they repeat CI and give weaker evidence on a non-Windows machine.
- **Select individual related tests inside a project.** Rejected because the Core tests are fast as a whole, and a dependency map would need its own maintenance.
- **Let CI alone decide, with no local gate.** Rejected because a push publishes content, and formatting or build failures are cheaper to find first.
