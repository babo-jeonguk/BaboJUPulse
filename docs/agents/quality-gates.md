# Quality gates

Who may change or bypass a check, and what enforces that. `verification.md` describes the checks themselves.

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

## Required approvals

| Change | Approval and trust boundary |
| --- | --- |
| Narrow suppression for a genuine false positive | Maintainer only, after reproducible evidence |
| Project-wide analyzer or quality-gate change | Maintainer; separate PR |
| Weakening a quality gate | Maintainer; separate PR and ADR |
| Documentation validation policy or required-check change | Maintainer only; do not self-authorize |
| Merge strategy, visibility, license, approval requirements | Maintainer only |
| Public-content policy exception | Maintainer only; do not self-authorize |

## Protected checks

Maintainer review is required for any change to `.editorconfig`, `Directory.Build.props`, `BannedSymbols.txt`, `CodeMetricsConfig.txt`, either `config.nsdepcop`, the policy tests, `scripts/check-public-content.sh`, `scripts/check-documentation.sh`, or the workflows under `.github/workflows/`.

- Adding the `documentation` job to branch protection, or removing the required `build` coverage, needs explicit maintainer authorization.
- Keep the `documentation` workflow without a `paths` or `paths-ignore` filter, so that it cannot stay pending.
- Keep the workflows on `pull_request` with read-only permissions. Do not switch to `pull_request_target` to inspect untrusted pull request text.

## Trust boundary

| Layer | Scope | What it guarantees |
| --- | --- | --- |
| Local `commit-msg` hook | Clones that configured `core.hooksPath` | Commit format, subject length, and public-content check, unless someone bypasses it |
| Agent instructions | Agents working in the repository | Guidance and review expectations; not enforcement |
| CI `build` | Every push to `main`, every PR, manual runs | Restore audit, formatting, build, tests, policy tests, public-content checks |
| CI `documentation` | Every push to `main`, every PR, manual runs | Documentation, public-content and workflow-script checks |
| CI `pr-text` | Every PR, including title and body edits | Public-content check of the title and body |
| Merge procedure | Merges through `scripts/workflow/merge.sh` | `build`, `documentation`, and `pr-text` passed on the verified head |
| Branch protection | Server-side on `main` | PR required, `build` required, up-to-date branch, resolved conversations, no force push or deletion, admins included |
| CodeQL and dependency review | CI checks | Advisory security and dependency signals; not required |
| Secret scanning and push protection | Server-side | Known secret formats in commits and pushes; no local paths or private context |

- A rule that must hold for every contributor belongs in CI or branch protection.
- The default Actions token is read-only. All Actions are allowed, and commit-SHA pinning is not enforced; workflows use major version tags and Dependabot updates them weekly.
- Secret scanning, push protection, Dependabot alerts and security updates are enabled. Secret scanning of non-provider patterns and validity checks are unavailable on the current plan. Private vulnerability reporting is enabled through [SECURITY.md](../../SECURITY.md).
- `merge.sh` reads the head and the check results when it runs. It cannot prevent a concurrent change on GitHub after it passes the verified SHA.
- A result of the workflow scripts is mechanical evidence. It does not approve an architecture change, a review finding or a documentation-only delta.

A repository-controlled guard is **not tamper-proof**. An agent with permission to modify both the implementation and the guard can weaken both. Branch protection, maintainer review, and the separation between implementation and approval are the trust boundary. Do not claim the guard is impossible to bypass.
