# Workspace

Authoritative for preparing an isolated worktree and branch for one issue. It does not own build commands ([Development](../development.md)), issue readiness ([Issue tracker](issue-tracker.md)), or merge cleanup ([PR merge](pr-merge.md)).

## Purpose

Keep each issue's changes isolated, reproducible, and easy to review. The default relationship is **one issue → one worktree → one branch → one pull request**.

## Required inputs

- A ready issue with a number, title, and acceptance criteria.
- The repository owner and name, confirmed with `gh repo view --json nameWithOwner`.
- A fetched, current `origin/main`.
- A short branch description and worktree slug.

## Entry criteria

- The issue is `ready-for-agent` or `ready-for-human`, or a maintainer authorized an exception and recorded it in the issue.
- The working tree is not being reused for unrelated unfinished work.
- The contributor has permission to push a branch to the appropriate repository or fork.

## Procedure

### 1. Check for existing work

```bash
git fetch origin
git worktree list
git branch --all --list '*<short-name>*'
```

If a worktree or branch for the issue exists, use it instead of creating a duplicate. If its worktree is dirty, inspect and preserve the content before continuing.

### 2. Create the worktree

```bash
git worktree add ../BaboJUPulse-<short-name> -b <type>/<short-name> origin/main
```

A Paseo workspace with worktree isolation does the same and is an internal convenience. Use the operation that the installed version exposes, with `origin/main` as the base. External contributors are not required to use it.

### 3. Verify the worktree

From the new worktree:

```bash
git status --short --branch
git merge-base HEAD origin/main
```

The branch matches the issue, the merge base is current `origin/main`, and nothing is modified. Do not begin implementation on a worktree that does not correspond to the issue.

Record the issue number, branch name, and base commit in the issue. These are shareable and self-contained. Keep the actual local worktree path, Paseo workspace identifier, session information, and other machine-specific details in private local working notes, not in published issue text. A bare `.scratch/` convention mention is allowed; a concrete artifact below it is not. Do not create a separate workspace report.

Run the environment setup appropriate to the platform from [Development](../development.md#first-setup) before editing.

### 4. Keep the branch current

Update the branch by merging `origin/main` when required by branch protection or when the base has changed materially:

```bash
git fetch origin
git merge origin/main
```

Do not rewrite reviewed history with a force push. If a merge changes behavior or creates conflicts, resolve them and repeat the affected verification and review.

## Required outputs

- An isolated worktree directory.
- A branch based on `origin/main`.
- The issue number, branch name, and base commit recorded in the issue with only shareable identifiers.
- Local worktree paths and workspace or session identifiers kept in private local notes.
- A clean starting status, or an explicit note about pre-existing changes.
- No separate workspace report.

## Exit criteria

- The branch and worktree correspond to the correct repository and issue.
- The branch is based on current `origin/main`.
- The workspace is clean enough to distinguish this issue's changes.
- Setup and restore are complete for the platform.

## Prohibited actions

- Editing or committing on `main`.
- Branching from a stale local `main` or an unrelated feature branch.
- Creating a duplicate workspace for an issue that already has a matching one.
- Mixing unrelated issues in one branch without maintainer agreement.
- Copying credentials, private logs, or local-only artifacts into the worktree.
- Publishing a local worktree path, workspace identifier, or session detail in an issue.
- Deleting a worktree that contains uncommitted changes or artifacts that still need to be preserved.
- Requiring Paseo or internal agent orchestration for an external contribution.
- Creating a workspace report or other artifact that only restates Git or Paseo state.

## References

- [Development workflow](development-workflow.md) for the overall sequence.
- [Issue tracker](issue-tracker.md) and [triage labels](triage-labels.md) for readiness.
- [Implementation](implementation.md) for the next stage.
- [PR merge](pr-merge.md) for cleanup rules.
- [Development](../development.md) for setup, build, test, and workflow-script commands.
- [GitHub operations](github-operations.md#artifact-ownership) for the information-location model.
- Paseo documentation: [Git worktrees](https://paseo.sh/docs/worktrees) and [parallel development](https://paseo.sh/docs/parallel-development).
