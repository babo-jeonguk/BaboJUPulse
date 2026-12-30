# ADR-0031: Review before the pull request opens

- **Status:** Accepted
- **Date:** 2026-12-31
- **Deciders:** Maintainer
- **Supersedes:** [ADR-0019](0019-change-scoped-local-validation.md) in part: only the draft pull request that starts CI before the review. The change-scoped local validation stays.
- **Related:** [ADR-0022](0022-parallel-ci-jobs-and-separate-text-check.md)

## Context

ADR-0019 opened a draft pull request so that CI and the independent review ran at the same time. ADR-0022 then shortened CI. From 2026-12-24 to 2026-12-30, 65 pull request runs of the `ci.yml` workflow succeeded with a median of about 3.6 minutes, and two failed.

The parallel start therefore saves a few minutes for each pull request. In return, CI also runs on commits that the review rejects, and the body is written once with a pending review and again after the approval.

## Decision

- `scripts/workflow/validate.sh changed` passes on the committed change before the review.
- The independent review reads the local commit.
- After the approval, the pull request opens ready for review with the completed review record. Opening it starts CI, and so does every later push to it.
- A fix for a CI failure or a comment returns to the review before it is pushed.

An outside contributor opens the pull request first, and the maintainers review it there.

The merge conditions, the CI gates, and branch protection do not change.

## Consequences

### Positive

- The public pull request starts with a reviewed commit and a complete record.
- CI runs on fewer commits that are later replaced.
- The procedure has no draft state and matches BaboJUGitInit.

### Negative and accepted risks

- A failure that only CI can find, such as in the Antigravity native tests, appears after the approval. The fix then needs another review of what changed.
- The review and CI run one after the other, so a change without problems waits a few minutes longer.

## Alternatives considered

- **Keep the draft.** Rejected because the time it saves no longer justifies the repeated body edits and CI runs.
- **Replace the local command with one full check, as BaboJUGitInit does.** Rejected because `validate.sh changed` already runs the build and tests for a code change, and `validate.sh full` runs everything that can run locally.
