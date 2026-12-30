# Agent Workflow: Pull Request

Take a reviewed change to a merged pull request with nothing left behind. Start at the first incomplete step within the maintainer's requested scope.

```text
reviewed commit -> open -> checks -> merge -> verify -> clean up
                             |  ^
                             v  |
                fix -> validate -> review -> push
```

## 1. Open

After the [review](workflow-review.md) approves the validated commit, push the topic branch and open the pull request against `main`, ready for review, with `gh pr create`. Follow [public content](public-content.md) before publishing or editing. Fill the [PR template](../../.github/PULL_REQUEST_TEMPLATE.md) explicitly, including with the CLI. Link a completed issue with `Closes`, related work with `Refs`. For direct maintainer work without an issue, replace the closing line with the request and acceptance criteria. Remove readiness labels from linked work in progress.

Use the smallest clear Summary (tree, diff, diagram, pseudocode or short explanation). Map each criterion to evidence or mark it unverified or inapplicable. Show before and after for visible changes. Include actual local commands, commit and deferred gates. Record the reviewed SHA, final SHA, verdicts, evidence and any exception. In Merge Danger describe reversibility, blast radius, failure, mitigation and recovery. Explain consequences a revert cannot undo.

**Done when:** the pull request is open and its head is the reviewed commit.

## 2. Checks

- Watch all checks with `gh pr checks <number> --watch`. Inspect failed logs. Take a defect through design as needed, implementation, validation and review, then push. Retry an external failure once and escalate if it recurs.
- Read comments and reviews. Give each finding a [verdict](workflow-review.md#2-verdicts), address it and have the reviewer confirm resolution of blockers before closing conversations. Keep the branch current without force-pushing. Repeat verification and affected review after any head change.
- Inspect the diff against the request and affected docs. Record inspected, updated, unchanged and unresolved items. Apply the [documentation-only exception](workflow-review.md#documentation-only-follow-up-after-approval) only after checking the entire delta.
- Correct the body where it is no longer true and recheck `pr-text` after edits.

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

When an outside contributor opened the pull request or an issue it closes, comment there with the matching line:

```text
PR:    @<author> Thank you for contributing this! It is merged, and the next release will credit you as a contributor.
issue: @<author> Thank you for reporting this! #<PR number> resolves it, and the next release will credit you as a contributor.
```

Then clean up in this order. Without a separate worktree, go to step 3. Leave the worktrees and branches of someone else.

1. **Check the worktree.** It must be on the branch of the pull request in `git worktree list`, no other agent may still run in it, and both commands must succeed. Otherwise keep it and report why.

   ```bash
   git -C <worktree-path> merge-base --is-ancestor HEAD origin/main
   git -C <worktree-path> status --short --ignored --untracked-files=all
   ```

   The first command fails when the worktree has commits that are not on `main`. Read every file that the second one lists, because removal deletes ignored files without asking. Paseo saves `.scratch/` when it archives a workspace. From any other worktree, copy the notes you still need from `.scratch/` to the main checkout. Continue only when the rest is build output that can be built again.
2. **Remove the worktree.** Archive a Paseo workspace with `archive_workspace(workspaceId)`. When archiving would lose work, keep the worktree and report the warning. Archiving saves the worktree's `.scratch/` to the main checkout and ends every agent in the worktree. When you are one of them, report first and leave the archive and the script to the maintainer. Remove any other worktree with `git worktree remove <worktree-path>`, without `--force`.
3. **Remove the branch.** Run `scripts/clean-up.sh <branch>` in the main checkout. It updates the local base branch and deletes the merged branch, keeping anything still in use.

**Done when:** the pull request, the merge commit, the closed issues, and anything left behind are reported. Report a failed cleanup separately from the merge.
