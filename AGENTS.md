# BaboJUPulse

BaboJUPulse is a Windows tray utility for system metrics and AI coding subscription quotas. The taskbar and tray are the product UI.

## Invariants

- No standalone main window, dashboard, or cross-platform UI. Do not add one without an explicit product decision.
- Do not assume a provider, GPU, sensor, or quota field is supported. Missing capabilities stay explicit.
- Do not add product features unless the task asks for them. Product scope is intent, not implemented behavior.
- Never publish credentials, tokens, account data, local absolute paths, or references to Git-ignored working artifacts. Published content must stand on tracked files, issues/PRs, commits, CI, or public references.
- Do not suppress a static-analysis diagnostic, weaken a quality gate, or change analyzer configuration independently. Stop and request maintainer approval with reproducible evidence; follow [quality gates](docs/agents/quality-gates.md).
- Do not use the null-forgiving operator (`!`) or a self-written comment to silence nullability analysis. Fix the invariant with explicit null checks or sound type modeling; a genuine exception needs maintainer approval.
- Do not claim a command, test, CI run, or Windows behavior passed unless you actually verified it.

## Commands and completion

Use [Contributing](CONTRIBUTING.md#set-up-the-environment) for setup and builds, and [Verification](docs/agents/verification.md) for tests and Windows checks. Run focused checks while working and `scripts/workflow/validate.sh changed` on the clean committed change before a review, push or local handoff. Report the commit, commands, results, deferred checks and anything unverified. A blocked check leaves the change unverified.

## Workflow

For maintainer work, start at the first unmet completion condition and stop at the requested boundary. A direct request can start without an issue. Follow [CONTRIBUTING.md](CONTRIBUTING.md) for outside contributions.

```text
issue or request -> design if needed -> implementation -> validation -> review -> ready PR + CI -> merge -> cleanup
                          ^                    ^                          |             |
                          |                    +-- fixes -----------------+-------------+
                          +-- changed assumptions ------------------------+-------------+
```

Use the model the maintainer names. Obtain approval before changing models.

Start a Paseo profile that a document names with these MCP calls, filling `provider` and `settings` from the profile:

```text
list_profiles()
create_agent(
  title, initialPrompt,
  workspaceId: "<the worktree's, when the change has one>",
  provider: "<provider>/<model>",
  settings: { modeId, thinkingOptionId, systemPrompt, features: <options> }
)
```

For BaboJUBus tasks, send the requested skills, relevant files and constraints.

When a profile is unavailable, report it to the maintainer and wait.

Create a worktree only with these MCP calls, the first for a new branch and the second for an existing one:

```text
create_workspace(isolation: "worktree", branchName: "<new branch>", baseBranch: "<base branch>")
create_workspace(isolation: "worktree", mode: "checkout-branch", branch: "<existing branch>")
```

## Routing

Read the matching document before acting. Repository rules take precedence over generic skill advice.

- Design, research or experiment → [Design](docs/agents/workflow-design.md)
- Prepare a branch or implement a change → [Implementation](docs/agents/workflow-implementation.md)
- Review or respond to findings → [Review](docs/agents/workflow-review.md)
- Open, update, merge or clean up a PR → [Pull request](docs/agents/workflow-pull-request.md)
- Explore code or name concepts → [Domain](docs/agents/domain.md) and [Glossary](GLOSSARY.md)
- Decide product scope or support → [Product scope](docs/product-scope.md)
- Change module boundaries → [Architecture](docs/architecture/architecture.md) and relevant [ADRs](docs/adr/)
- Write or review code → [Shared principles](docs/agents/CODING_STANDARDS.md) and [Pulse rules](CODING_STANDARDS.md)
- Write or move documentation → [Documentation](docs/agents/documentation.md)
- Choose tests, validate or change dependencies → [Verification](docs/agents/verification.md)
- Write a branch name, commit or GitHub content → [Public content](docs/agents/public-content.md)
- Read or update issues → [Issue tracker](docs/agents/issue-tracker.md)
- Triage or label issues → [Triage](docs/agents/triage.md) and [Labels](docs/agents/triage-labels.md)

## Protected files

Get maintainer approval before changing agent or contributor instructions, files in `docs/agents/`, or lint, test, hook, CI and validation settings or checks. Follow the [quality gate approval procedure](docs/agents/quality-gates.md#suppression-policy) for any exception. Another agent cannot grant approval. Ask before consequential decisions outside repository policy.
