# Quality gates

Authoritative for verification, static-analysis enforcement, suppression approval, and gate integrity. Code rules live in [CODING_STANDARDS.md](../../CODING_STANDARDS.md); environment and command definitions live in [Development](../development.md#quality-gates), [Development tests](../development.md#tests), and [Development documentation validation](../development.md#documentation-validation).

## Required gates

The required CI workflow is [`.github/workflows/ci.yml`](../../.github/workflows/ci.yml). Its `checks` and `test` jobs run on `windows-latest` at the same time, and its `build` job is the required check: it passes only when both succeeded. A separate [documentation workflow](../../.github/workflows/docs.yml) runs lightweight documentation validation on every pull request and push to `main`, and the [`pr-text` workflow](../../.github/workflows/pr-text.yml) checks the pull request title and body. Neither is a branch-protection required check; the merge procedure requires both. The decision and its accepted risks are in [ADR-0022](../adr/0022-parallel-ci-jobs-and-separate-text-check.md).

| Gate | Enforces |
| --- | --- |
| Restore | Pinned NuGet source and transitive audit |
| Format | `.editorconfig` formatting and style; also the analyzers, which here read links in documentation comments |
| Build | Compiler, nullable analysis, warnings-as-errors, .NET analyzers, BannedApiAnalyzers, and NsDepCop for references between folders, except links in documentation comments |
| Test | Behavior tests and repository-invariant tests |
| Repository policy | Syntax- and configuration-aware checks described below |
| Documentation | Relative links, heading fragments, ignored and local-only targets, table shape, fence closure, and public-content policy |
| Public content | Publication policy and local-reference checks |
| Workflow scripts | ShellCheck static analysis and synthetic Git repositories with stubbed GitHub commands for validation and merge behavior |
| CodeQL | C# security analysis; advisory, not required |
| Dependency review | New dependency vulnerabilities and licenses; advisory, not required |

The exact quality-gate commands are in [Development](../development.md#quality-gates); the repository-policy and public-content commands are in [Development tests](../development.md#tests); the documentation commands are in [Development documentation validation](../development.md#documentation-validation). Do not duplicate them in new documents.

## Workflow automation

[`scripts/workflow/`](../../scripts/workflow/) is the deterministic entry point for validation and for merge inspection and execution. It sequences the existing gates; it does not replace or weaken them.

- `validate.sh changed` runs the local gates that the changed paths need and names the gates left to CI. It is the only local gate a push requires; see [Local validation before a push](#local-validation-before-a-push).
- `validate.sh targeted` runs only the named checks for iteration. `--workflow` runs ShellCheck and the workflow-script tests.
- `validate.sh docs` runs documentation and public-content checks only.
- `validate.sh full` runs every gate that has a local command from a clean committed worktree. It is optional.
- `validate.sh range` verifies and prints a review range.
- `merge.sh` separates read-only inspection from execution and requires the explicit verified SHA. It does not decide whether a review finding is acceptable.

`scripts/check-workflow-shell.sh` runs ShellCheck over `scripts/workflow/*.sh` and `scripts/test-workflow.sh` with source following and the optional `check-extra-masked-returns` check for masked exit statuses (SC2312). SC2310 was evaluated and is intentionally not enabled because the workflow helpers are invoked in conditions and return explicit statuses. `scripts/test-workflow.sh` supplies synthetic Git repositories and stubbed GitHub commands. Both run locally and in the documentation workflow. A change to a workflow script needs its test coverage and review; do not treat the script's convenience as a reason to skip the underlying gate. Missing ShellCheck is an explicit dependency failure, not a skipped check.

A validation result applies only to the commit and content it inspected. `validate.sh` exits with status 3 when HEAD, the branch, the index, or the content of a changed or non-ignored untracked file differs after the run, because the evidence may no longer describe the inspected state. The comparison cannot see an edit that was made and reverted during the run, so do not edit the worktree while validation is running. A merge script result is mechanical evidence, not an architecture approval or a substitute for authorized engineering judgment.

## Local validation before a push

Local validation covers what a change touches. CI on the final head runs every gate and is the merge evidence; a local pass never replaces it. The decisions and their accepted risks are in [ADR-0019](../adr/0019-change-scoped-local-validation.md) and [ADR-0031](../adr/0031-review-before-pull-request.md).

- **While working:** run the focused tests for the behavior being changed.
- **Before the review and before every push:** commit, then pass `scripts/workflow/validate.sh changed` without options from the clean worktree.
- **After that:** a maintainer change goes through [review](workflow-review.md) before its pull request opens. An outside contributor opens the pull request first, as in [CONTRIBUTING.md](../../CONTRIBUTING.md). Opening it starts CI, and so does every later push to it. The conditions for the merge are in [PR merge](workflow-pull-request.md#entry-criteria).

`validate.sh changed` selects the gates from the changed paths. A mixed change runs the union, and each gate runs once.

| Changed paths | Local gates | Left to CI |
| --- | --- | --- |
| C#, XAML, and other application sources | restore, format, build, Core tests, Architecture tests without `DocumentationValidationTests` | Antigravity native tests, `DocumentationValidationTests` |
| Build, analyzer, dependency, or CI configuration | restore, format, build, repository-policy tests without `DocumentationValidationTests` | Core tests, the other Architecture tests, and the gates above |
| Documentation, issue forms, and the documentation or public-content scripts | documentation checks | every .NET gate |
| Workflow scripts and their tests | ShellCheck, workflow-script tests | every .NET gate |
| Any path that no rule recognizes, such as `config.nsdepcop` | all of the local gates above | Antigravity native tests, `DocumentationValidationTests` |

Public-content checks always run, because a push publishes the content. The exact path patterns live in `select_for_path` in [`validate.sh`](../../scripts/workflow/validate.sh). The selection follows path patterns, not dependencies, so a change can still break a gate that was left to CI. Add an affected check when you know of one.

The output names the comparison commit, the selected gates, and the gates left to CI as `deferred_to_ci`. A deferred gate has not run; do not report it as passed.

A passing run on a clean worktree records HEAD as the verified commit of that worktree, in `refs/worktree/babojupulse/verified`. The next run compares with that commit when it is an ancestor of HEAD, and otherwise with the merge base of HEAD and `origin/main`. The record stays where it was after a failure, a concurrent change, a dirty run, `--dry-run`, or `--base`.

- `--dry-run` prints the plan and starts no gate.
- `--base <ref>` compares with the merge base of HEAD and that ref instead. Use it to look at a wider or narrower range; it is not evidence for a push.

Test gates require a successful fresh build in the same run, and format and build require restore. A failed or unavailable prerequisite marks its dependent gates skipped and fails the run; a stale test binary is never used. This applies to every mode.

If a gate fails, fix the cause and rerun. Do not suppress the diagnostic or narrow the gate independently.

## Enforcement coverage

| Area | Automated now | Remaining manual or deferred |
| --- | --- | --- |
| Formatting, style, naming | `dotnet format` and IDE analyzers | Judgment about whether a name or layout is clear |
| Nullability and type safety | Compiler nullable analysis and the prohibition on null-forgiving operators | Avoiding `dynamic`, reflection, and dishonest annotations |
| Blocking waits and selected unsafe APIs | `BannedApiAnalyzers` with `BannedSymbols.txt` | Synchronous I/O that is not in the banned list |
| Async correctness | `CA1849`, `CA2012`, `CA2016`, banned blocking waits | `async void`, fire-and-forget, and ownership of background work |
| Resource ownership | `CA1001`, `CA1063`, `CA1816`, `CA2000`, `CA2213` | Event unsubscription and native handle lifetime |
| Exception handling | `CA1031`, `CA2201` | Error-message quality and the correct boundary for a failure |
| Complexity and coupling | `CA1502` and configured `CA1506` thresholds | God classes, method length, and whether an abstraction earns its keep |
| Architecture boundaries and cycles | NsDepCop for references between folders of Core and of the app, under [ADR-0028](../adr/0028-folder-dependencies.md); ArchUnitNET tests for Windows-free Core, namespace cycles, and provider boundaries; `TrayFolderTests` for the XAML of `Tray`; compiler rejects project-reference cycles | Directions in other XAML files; dependencies through reflection or text |
| Duplication | None | Review; introduce a focused analyzer only after a recurring failure |
| Workflow shell correctness | ShellCheck with source following and SC2312 masked-status checks; SC2310 evaluated but not enabled | Whether a script's external command contract and filesystem assumptions are correct |
| Security | CodeQL, NuGet audit, dependency review, secret scanning, banned TLS/process APIs | Threat modeling, credential handling, and data-flow review |

The table records coverage, not permission to ignore a manual rule.

## Suppression policy

There are three different actions. Do not treat them as the same.

### Narrow, justified suppression

A narrow suppression is **not self-authorized**. It requires maintainer approval. The conditions below describe an approvable exception, not a checklist an implementation agent may satisfy alone.

A line-level or member-level suppression is acceptable only when all of these are true:

1. The diagnostic is a genuine false positive for this exact code, not an inconvenience.
2. The suppression is the narrowest form available.
3. A comment states why the code is safe.
4. The PR description records the diagnostic ID, the scope, and the alternative considered.
5. The suppression does not hide a real defect, a failing test, or an unhandled resource leak.

A narrow suppression for a documented false positive is reviewed like any other code. It is not a quality-gate change.

### Project-wide configuration change

Changing `.editorconfig`, `Directory.Build.props`, `BannedSymbols.txt`, `config.nsdepcop`, an analyzer package, or a CI gate changes the rules for everyone. It needs its own PR with:

- The diagnostic or gate being changed and the concrete problem it causes.
- Evidence that the change does not reduce coverage for an existing class of defect.
- The scope of the change and the files affected.

Strengthening a gate is normal maintenance. Weakening it is not.

### Weakening a quality gate

Removing a banned symbol, lowering a severity, disabling an analyzer, adding project-wide `NoWarn`, disabling nullable, lowering `AnalysisLevel`, excluding files from analysis, or removing a CI step is a weakening. It requires:

- A separate PR, never bundled with a feature or bug fix.
- An ADR that records why the gate is wrong or impractical, what replaces it, and what risk is accepted.
- Maintainer approval.

### No self-authorized suppressions

The agent that introduces a violation must not declare its own violation acceptable.

- A comment, a `SuppressMessage` justification, a passing test, or an agent-generated review does **not** authorize a suppression.
- A comment claiming that a blocking call runs outside the UI thread, that a broad exception handler is needed for stability, or that a diagnostic is "known safe" is not evidence.
- If an analyzer appears to report a genuine false positive, stop and provide reproducible evidence: the diagnostic, the exact code, why the analyzer is wrong, and the alternative considered.
- Request explicit maintainer approval. Approval must come from the maintainer, not another coding agent.
- Approved exceptions must be narrowly scoped, auditable, and supported by evidence.
- Suppressing a warning merely to pass CI is prohibited.

No approved-exception framework exists yet. Do not invent one to land a change. If a real approved false positive appears, add the smallest maintainer-controlled mechanism that cannot be self-authorized by an implementation agent.

## Automated integrity checks

These checks run as tests and as a dedicated `Category=RepositoryPolicy` CI step. They cover active configuration, not merely text presence.

| Check | Detects |
| --- | --- |
| Source policy | `#pragma warning disable`, `#nullable disable`, `SuppressMessage`, and `UnconditionalSuppressMessage` in tracked handwritten `.cs` files; tracked generated-file suffixes and `GeneratedCode` markers are rejected |
| Comment policy | In tracked `.cs` files, a run of comments with more than three lines, where a long line counts once per 120 characters and a line of only XML documentation tags counts as zero; an issue or PR number, a review round, or a link to an issue or PR of this repository in a comment. `owner/repo#1` of another repository is allowed |
| Null-forgiving policy | Every postfix `!` null-forgiving operator in tracked handwritten C#, including inactive preprocessor branches; a comment is not an exception |
| Project policy | `NoWarn`, `WarningsNotAsErrors`, false `TreatWarningsAsErrors`/`EnableNETAnalyzers`/`RunAnalyzers*`/`CodeAnalysisTreatWarningsAsErrors`/`EnableDefaultCompileItems`, lowered `AnalysisLevel`, `AnalysisMode=None/Minimum`, disabled nullable, `Compile Remove`, `AutoGen` source exclusion, or `DefaultItemExcludes` for C# |
| Nested configuration | Nested `.editorconfig`, `.globalconfig`, `Directory.Build.props`, or `Directory.Build.targets` overrides |
| Folder rules | A `config.nsdepcop` that differs from the tracked shared folders in any rule or option, a second shared folder on one level, one of the two projects without a direct, unconditional reference to NsDepCop 3.4.0, another `*.nsdepcop` file, a folder that would get the namespace of another folder or of Core, a C# file that does not declare everything directly in the one namespace of its folder, or an `#if` in the sources of the two projects |
| Banned symbols | Every active entry is required; removing or commenting out any entry fails the policy test |
| Coupling thresholds | `CA1506(Type) <= 40` and `CA1506(Method) <= 20` |
| CI policy | Mandatory steps exist, are unconditional, are not `continue-on-error`, and do not contain `\|\| true`, `\|\| exit 0`, `set +e`, or `exit 0`; required commands and the policy step are present; no-test runs fail; checkout uses full history; `build` always runs and requires every other job; PR edits rerun `pr-text` and not `build` |
| Documentation | Relative links and heading fragments resolve, Git-ignored and local absolute targets are rejected, table columns and fenced-code closure are checked, and public-content rules are applied |
| Public content | Concrete local-only artifact references, local absolute paths, and obvious secrets are rejected; [Public-content coverage](#public-content-coverage-and-limits) lists what is allowed and the limits; failure output is limited to a rule identifier, safe file label, and line number |

The null-forgiving policy test matches the Roslyn `SuppressNullableWarningExpression` syntax node. A self-written justification comment has no effect. Fix the invariant with explicit null checks, sound type modeling, or another non-suppressing implementation; a genuine exception is a maintainer-approved policy change, not an agent-authored annotation.

## Documentation validation

[`scripts/check-documentation.sh`](../../scripts/check-documentation.sh) is the single local and CI implementation of the documentation checks. The repository-policy test invokes that script rather than maintaining a second link checker. `scripts/test-check-documentation.sh` supplies synthetic invalid and valid documents.

The checker validates:

- Relative links resolve to a tracked or untracked repository file or directory.
- Heading fragments resolve to a generated GitHub-style heading slug.
- Links do not target Git-ignored paths or leave the repository.
- Links do not use local absolute paths or file URLs.
- Table rows have the same column count as their header.
- Fenced code blocks are closed.
- Documentation files satisfy the public-content policy, using the existing checker rather than a second pattern set.

The [documentation workflow](../../.github/workflows/docs.yml) runs the checker, its synthetic tests, the public-content tests, ShellCheck over the scoped workflow scripts, and the workflow-script tests on every pull request and push to `main`. It installs the pinned ShellCheck 0.11.0 release. It has no `paths` or `paths-ignore` filter, so it cannot be skipped into a permanently pending state. The existing `build` workflow remains the only branch-protection required check; the merge procedure requires the documentation result on the final head. Adding the documentation job to branch protection, or removing the required `build` coverage, needs explicit maintainer authorization.

A documentation-only commit after review does not change CI scope. It still triggers the full required `build` check and the documentation workflow. The narrow review exception in [Code review](workflow-review.md#documentation-only-follow-up-after-approval) changes review effort, not the validation that must pass on the final head.

External links are not checked. Rate limits, authentication requirements, temporary failures, and site restrictions make them unreliable merge blockers. Markdown rendering style is not broadly linted, and Mermaid source is not rendered; the checker verifies fence closure and repository structure instead of imposing a formatting rule set.

`markdownlint-cli2` and Mermaid rendering tools were evaluated. They were not adopted for this path because the repository has no Node.js runtime requirement, the default rule set would add broad formatting policy, and Mermaid rendering needs a browser-scale dependency. Reconsider a dedicated linter only when a concrete documentation defect class justifies the added dependency and maintenance.

## Public-content coverage and limits

The checker is a pattern-based pre-publication control, not a complete data-loss-prevention system.

- It rejects concrete local-only artifact paths, common local absolute paths (including mounted Windows user paths and WSL UNC paths), file URLs, and obvious credential and private-key formats.
- A bare `.scratch/` convention mention is allowed because contributors need to document the local workspace. A reference to a particular artifact below it is rejected, except in the root `paseo.json`, whose commands name folders there. See [ADR-0030](../adr/0030-paseo-config-scratch-exception.md).
- Failure output is deliberately redacted: rule identifier, safe file label, and line number only. The matching text is never printed, so a raw credential cannot leak while the checker reports it.
- The local script is the practical pre-publication control for issue, PR, comment, and review text. Run it on the exact text before posting.
- CI rechecks the PR title and body, PR commit messages, and all tracked text files. The `pr-text` workflow includes the `edited` type, so a title or body change is revalidated without repeating the build. Keep the workflows on `pull_request` with read-only permissions; do not switch to `pull_request_target` to inspect untrusted PR text.
- CI runs after the content is visible. It is post-publication detection, not prevention of initial disclosure. Editing or deleting content does not remove every copy or cache.

## Enforcement layers and trust boundary

| Layer | Scope | What it guarantees |
| --- | --- | --- |
| Local `commit-msg` hook | Clones that configured `core.hooksPath` | Commit format, subject length, and public-content check |
| Agent instructions | Agents working in the repository | Guidance and review expectations; not enforcement |
| CI `build` | Every push to `main`, every PR, manual runs | Restore audit, formatting, build, tests, policy tests, public-content checks |
| CI `documentation` | Every push to `main`, every PR, manual runs | Documentation links, fragments, local-only targets, table shape, fence closure, and public-content checks |
| CI `pr-text` | Every PR, including title/body edits | Public-content check of the title and body |
| Branch protection | Server-side on `main` | PR required, `build` required, up-to-date branch, resolved conversations, no force push or deletion, admins included |
| CodeQL / dependency review | CI checks | Advisory security and dependency signals; not required |
| Secret scanning / push protection | Server-side | Known secret formats in commits and pushes |

A repository-controlled guard is **not tamper-proof**. An agent with permission to modify both the implementation and the guard can weaken both. Branch protection, maintainer review, and the separation between implementation and approval are the trust boundary. Do not claim the guard is impossible to bypass.

## Required approvals

| Change | Approval and trust boundary |
| --- | --- |
| Narrow suppression for a genuine false positive | Maintainer only, after reproducible evidence |
| Project-wide analyzer or quality-gate change | Maintainer; separate PR |
| Weakening a quality gate | Maintainer; separate PR and ADR |
| Documentation validation policy or required-check change | Maintainer only; do not self-authorize |
| Merge strategy, visibility, license, approval requirements | Maintainer only |
| Public-content policy exception | Maintainer only; do not self-authorize |

## Known limitations

- CI checks a PR after its title, body, and commits are visible. It cannot prevent initial disclosure in a PR. Issue and comment publication has no server-side pre-publication guard.
- The `pr-text` workflow revalidates a changed title or body, but it does not validate the text before the edit becomes visible.
- The public-content checker is pattern-based. It can miss unusual references and can reject benign text. Sanitized summaries are allowed. Because output is redacted, use the reported rule and line to locate a match locally.
- The checker scans text. `--tracked` skips binary files, and `--files` fails closed when grep cannot report a line number. Review binary additions manually.
- Secret scanning and push protection cover known secret formats, not local paths or private context.
- CodeQL and dependency review are advisory; only `build` is required by branch protection.
- The `documentation` and `pr-text` workflows are not branch-protection required checks. The merge procedure requires their results, but a repository setting change would be needed to enforce them server-side.
- The documentation checker does not validate external link reachability, Mermaid rendering, or general Markdown formatting style. It validates repository structure and the checks listed above.
- The checker resolves inline links and images. Reference-style link definitions are not currently resolved; prefer inline links or verify them manually.
- The table, link, and anchor checks skip four-space-indented code blocks as a heuristic. A malformed table, broken link, or anchor nested four spaces under a list item may be skipped; verify that case manually.
- Tab-indented code blocks are not covered by the four-space heuristic. A fake link or malformed table inside a tab-indented block can be reported; normalize tabs or verify that case manually.
- Prose local-path detection relies on the public-content checker's supported patterns. Link targets are rejected separately.
- The local commit hook is bypassable and does not apply to contributors who did not run setup.
- NsDepCop does not read XAML and does not see a dependency through reflection or text. The ArchUnitNET tests load only Core. The normal build does not read links in documentation comments; the format gate and editors do. The environment variable `DisableNsDepCop` switches the tool off on one machine; CI does not set it. See [ADR-0028](../adr/0028-folder-dependencies.md).
- The comment check does not read inactive preprocessor branches, scripts, or project files. It cannot tell whether a comment is needed; review does.
- The null-forgiving check rejects the operator; it does not prove that every other nullable annotation or nullability contract is honest.
- An agent that can edit both code and validation can weaken a repository-controlled check. Maintainer review is required for any change to `.editorconfig`, `Directory.Build.props`, `BannedSymbols.txt`, `CodeMetricsConfig.txt`, either `config.nsdepcop`, the policy tests, `scripts/check-public-content.sh`, `scripts/check-documentation.sh`, or the workflows under `.github/workflows/`.
- The workflow scripts are mechanical aids. They do not decide whether an architecture change is acceptable, whether a review finding is valid, or whether a documentation-only delta is substantive.
- ShellCheck covers `scripts/workflow/*.sh` and `scripts/test-workflow.sh` only. It does not lint the documentation, public-content, setup, or other repository scripts.
- Workflow linting requires ShellCheck. A missing ShellCheck fails explicitly; it is not silently skipped.
- `merge.sh` reads the PR head and check results at the moment it runs. A head change after inspection blocks the merge, but the script cannot prevent a concurrent GitHub-side change after it passes the verified SHA.
