# Agent Workflow: Pull Request

Start at the first incomplete step within the maintainer's requested scope.

```text
open draft -> checks + review -> ready -> merge -> verify -> clean up
                   |               ^
                   +-> fix -> validate -> push -> repeat checks and review
```

## 1. Open

After local validation, push the topic branch and open a draft against `main` with `gh pr create --draft`. Follow [public content](public-content.md) before publishing or editing. Fill the [PR template](../../.github/PULL_REQUEST_TEMPLATE.md) explicitly, including with the CLI. Link a completed issue with `Closes`, related work with `Refs`. For direct maintainer work without an issue, replace the closing line with the request and acceptance criteria. Remove readiness labels from linked work in progress.

Use the smallest clear Summary (tree, diff, diagram, pseudocode or short explanation). Map each criterion to evidence or mark it unverified or inapplicable. Show before and after for visible changes. Include actual local commands, commit and deferred gates. Keep pending review explicit. In Merge Danger describe reversibility, blast radius, failure, mitigation and recovery. Explain consequences a revert cannot undo.

**Done when:** CI and [independent review](workflow-review.md) have the same committed head.

## 2. Checks

- Watch all checks with `gh pr checks <number> --watch`. Inspect failed logs. Take a defect through design as needed, implementation, validation and review. Retry an external failure once and escalate if it recurs.
- Read comments and reviews. Give each finding a [verdict](workflow-review.md#2-verdicts), address it and have the reviewer confirm resolution of blockers before closing conversations. Keep the branch current without force-pushing. Repeat verification and affected review after any head change.
- Inspect the diff against the request and affected docs. Record inspected, updated, unchanged and unresolved items. Apply the [documentation-only exception](workflow-review.md#documentation-only-follow-up-after-approval) only after checking the entire delta.
- Record the reviewed SHA, final SHA, verdicts, evidence and any exception. Update the body, mark ready only after approval and recheck `pr-text` after edits.

**Done when:** the final head satisfies every merge condition below.

## Entry criteria

All of the following are true:

- The acceptance criteria of the request or issue are satisfied or explicitly deferred by maintainer decision.
- Every blocking review finding is resolved.
- The PR is no longer a draft.
- `build`, `documentation`, and `pr-text` all pass on the exact final head. A local result replaces none of them.
- Relevant advisory security checks have been inspected.
- All required review conversations are resolved.
- The branch is mergeable and up to date as required by branch protection.
- The approved implementation SHA matches the current head, or the difference is a recorded documentation-only delta accepted under [Code review](workflow-review.md#documentation-only-follow-up-after-approval).
- The pre-merge documentation freshness review is recorded in the PR.
- The change is classified as a two-way or one-way door, and a one-way door has the maintainer decision required by the PR's Merge Danger assessment.

## 3. Merge

Wait for authorization for outside contributions, protected changes and irreversible effects. Preserve branch protection and the merge commit strategy. Use the original SHA from the review and verification record in both commands. Stop on failed inspection or a mismatch and repeat affected review and checks. Never substitute a freshly fetched head.

```bash
scripts/workflow/merge.sh inspect --pr <number> --verified-sha <verified-final-sha>
scripts/workflow/merge.sh execute --pr <number> --verified-sha <verified-final-sha>
```

```bash
gh pr view <number> --json state,mergedAt,mergeCommit,headRefName,headRepositoryOwner,headRepository
git fetch origin --prune
git log --oneline -5 origin/main
git merge-base --is-ancestor <final-head-sha> origin/main
```

Confirm:

- The PR is merged with the expected merge commit.
- The expected merge commit exists on `origin/main`.
- The reviewed and verified changes are present on the default branch. A successful merge reference alone is not proof of content; inspect the merge commit or the paths that matter.
- The required CI result on `main` is green or explainable.
- Any linked issue meant to close was closed by the merge. If GitHub did not close it, ask the maintainer or delegated triage agent to close it with the merge reference.
- Any linked issue state reflects the actual outcome, including any deferred acceptance criterion.

**Done when:** the expected merge and changes are verified on `origin/main` and issue outcomes match the result.

## 4. Clean up

Confirm server-side deletion of the merged repository branch. Preserve forks. For work in the main checkout, inspect status, switch safely to `main` and skip the separate worktree commands. Keep any work that cannot be removed safely.

Local worktrees and branches belong to whoever created them. The repository has no script for them. Run these from the main checkout, one at a time, and stop at the first failure:

```bash
git fetch origin --prune
git merge --ff-only --no-overwrite-ignore origin/main
git worktree list
git -C <worktree-path> merge-base --is-ancestor HEAD origin/main
git -C <worktree-path> status --short --ignored --untracked-files=all
git worktree remove <worktree-path>
git branch -d <branch>
```

- The list must show the main checkout on `main` at the commit of `origin/main`, and the worktree on the branch of the pull request. Keep a worktree that shows another branch or a detached HEAD.
- When `git merge-base` fails, the worktree has commits that are not on `main`. Keep it.
- Read every file in the status. `git worktree remove` refuses modified and untracked files, but it deletes ignored files without asking. Continue only when each ignored file is build output that can be built again.
- Do not add `--force`, and do not use `git branch -D`.
- If the worktree belongs to a Paseo workspace, do the same checks and then archive the workspace instead of removing its directory. Do not archive one that still has a running agent.
- Never delete a fork's branch or a branch or worktree of someone else.

**Done when:** verify local `main` matches `origin/main`, check branch and workspace removal, and report the PR, merge commit, closed issues and anything retained. Report cleanup failures separately.
