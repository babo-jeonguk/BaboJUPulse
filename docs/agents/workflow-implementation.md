# Agent Workflow: Implementation

Turn a design, a request, or a failed CI check into commits that are ready for review.

```text
start ──┬──> failing test ──> product code ──> acceptance ──┬──> validation ──> draft + review
        │         ▲                ▲               │        │         ▲
        │         │                └── rejected ───┘        │         │
        │         └────────────── next slice ───────────────┘         │
        └──────────────────── no new test needed ─────────────────────┘
```

## 1. Start

Read the request, design and any [triaged issue](triage.md). Identify observable outcomes, exclusions, dependencies and checks. Return open choices to [design](workflow-design.md).

Run `git fetch origin main`, inspect `git status -sb` and `git worktree list`, then reuse a matching branch or create a [named branch](public-content.md#commits-and-branches) from the latest remote base. Keep unrelated work intact. Use a separate worktree when the directory is busy or isolation is needed. Record the branch and base SHA. Never implement on `main`.

**Done when:** the base and branch are verified and every outcome has a check.

## 2. Slices

Follow the TDD skill one observable behavior at a time. Use an agreed or existing test boundary. For work needing no new test, make the change directly, inspect the diff, run focused checks and commit it.

1. **Failing test.** Write the smallest test and any stub needed to compile. Verify it fails for the intended reason and commit the test before implementing the behavior.
2. **Product code.** Give the approved Paseo worker the behavior, allowed files and [test and static check commands](../development.md). Keep tests and check settings outside its scope. Have it report a faulty test or insufficient scope. Check that report against the design before revising the test or brief. Implement directly when delegation is outside the request.
3. **Acceptance.** Run the focused tests and static checks yourself, inspect the diff and commit only the accepted slice. Return rejected work with evidence. After two rejections, complete it yourself. Finish each slice on a clean commit.

If the code disproves a design assumption, return to design. Apply the [Pulse testability rules](../../CODING_STANDARDS.md#testability) throughout.

**Done when:** each requirement has verification evidence and the commits contain only the intended work.

## 3. Validation

Run [verification](verification.md) on the clean committed branch. Fix failures at their cause. Stop at a requested local handoff. Otherwise [open the draft](workflow-pull-request.md#1-open) to start CI and send the specification, base and head SHAs, diff, evidence and unverified behavior to [independent review](workflow-review.md).

**Done when:** validation passed on the handed-off commit and the requested handoff is complete.
