# Code review

Authoritative for independent review of an implemented change. Remediation lives in [Review remediation](review-remediation.md); loop limits and escalation live in [Development workflow](development-workflow.md); coding rules live in [Coding standards](../../CODING_STANDARDS.md); verification policy lives in [Quality gates](quality-gates.md); the output format lives in the [review report template](templates/review-report.md).

## Purpose

Evaluate the actual change against the issue specification and the repository's engineering rules. Review both correctness against the contract and the quality of the implementation. A review is not a summary of what the implementer says they did.

## Required inputs

- The issue and its acceptance criteria.
- The base commit SHA and the exact head commit SHA under review.
- The diff for that range and the relevant surrounding code.
- The implementer's verification evidence and known limitations, including the local validation result, the gates left to CI, and the draft pull request.
- [Coding standards](../../CODING_STANDARDS.md), [architecture](../architecture.md), relevant [ADRs](../adr/), and [quality gates](quality-gates.md).

## Entry criteria

- Implementation is complete for the issue's scope.
- The working tree is clean enough that the diff is reproducible.
- `validate.sh changed` passed on the head commit, and its deferred gates are listed.
- The draft pull request is open and CI has started on the head commit. CI may still be running; the review does not wait for it.
- The review is performed in a fresh context, not by continuing the implementation reasoning.

## Procedure

### 1. Fix the review range

```bash
scripts/workflow/validate.sh range --base <base-sha> --head <head-sha>
```

The script refreshes `origin`, confirms both commits exist and that the base is an ancestor of the head, then prints the commit count and diffstat. Use `git diff <base>...<head>` and `git log --oneline <base>..<head>` for the full change. Review the committed range, not an uncommitted working tree. If the head changes during review, run the range check again and review the new range.

### 2. Check specification conformance

For each acceptance criterion, determine whether the change satisfies it and whether the evidence proves it. Look for:

- Missing requirements or partially implemented behavior.
- Behavior that exceeds the issue's scope.
- Acceptance criteria changed to match the implementation instead of the contract.
- Edge cases and failure behavior not handled.
- Documentation or templates that no longer match the behavior.

### 3. Check engineering quality

- Architectural boundaries and dependency direction.
- Nullability and type modeling, including any null-forgiving operator.
- Resource ownership, disposal, cancellation, and concurrency.
- Error handling at the correct boundary and secret-safe messages.
- Security and privacy, including credentials, logs, and local-only artifacts.
- Tests: do they exercise the behavior, the failure path, and the regression?
- Domain language: does the implementation and test vocabulary match the issue and [GLOSSARY.md](../../GLOSSARY.md), without asserting unverified relationships?
- Duplication, unnecessary abstraction, and unrelated refactoring.
- Quality-gate integrity: no unauthorized suppression, analyzer change, or CI weakening.

### 4. Write actionable findings

Use the [review report template](templates/review-report.md). Give every actionable finding a stable identifier such as `B1` or `N1` so later rounds, remediation, and the PR can refer to the same item. Each finding includes:

- **Identifier**: a stable ID that does not change when the finding is discussed again.
- **Severity**: blocking or non-blocking.
- **Location**: file and line or a precise symbol.
- **Evidence**: the code or behavior that demonstrates the problem.
- **Rule or requirement**: the acceptance criterion, coding standard, architecture rule, or gate policy affected.
- **Impact**: the failure scenario or why the change cannot be accepted.
- **Expected correction or verification**: what would resolve it.

A blocking finding is a correctness defect, a missed acceptance criterion, a security or privacy problem, an architectural violation, an unauthorized gate change, or a test gap that could hide a real failure. A style preference or optional improvement is non-blocking.

Do not use "nit" as a substitute for a clear severity. Do not require unrelated cleanup as a condition of approval. A review with no findings records "None" and does not invent filler.

The completed template may be the session output. Store it under the local-only workspace only when a separate session genuinely needs it; the PR must remain understandable without that file. See [GitHub operations](github-operations.md#artifact-ownership).

### 5. Verify claims independently

Run the commands needed to confirm the important claims. Use focused tests, `scripts/workflow/validate.sh targeted`, or the CI run for the head commit. At minimum, inspect that the reported checks correspond to the head commit. A gate that was left to CI is unverified until its CI job passes; record it as pending rather than passed. An approval given while CI is running does not permit the merge. A result reported for another commit is not evidence for this review. Do not accept a build result as evidence of Windows runtime behavior.

### 6. Record the decision

Use the [review report template](templates/review-report.md). The review output states:

- **Decision**: approve, or request changes.
- **Issue and base SHA**: the specification and review range.
- **Reviewed commit**: the exact full SHA.
- **Acceptance-criteria coverage**: satisfied, not satisfied, not applicable, or unverified, with evidence.
- **Blocking findings**: stable IDs, count, and summary.
- **Non-blocking findings**: optional improvements with stable IDs.
- **Verification performed**: commands, test results, or CI runs actually checked and the commit they apply to.
- **Unverified areas**: behavior that could not be verified in this environment.
- **Required next action**: re-review the new head or proceed to the PR stage.

Approval applies only to the named commit. It does not approve a later commit, a rebased branch, or an unrecorded edit, except for the narrow documentation-only delta described below.

### 7. Documentation-only follow-up after approval

A change may be approved and then receive ordinary documentation updates during the pre-merge documentation freshness review. Repeating the complete implementation review solely because the README or an architecture description was corrected adds review overhead without adding assurance about the reviewed implementation.

#### Ordinary documentation updates

The following are ordinary documentation updates when they accurately describe the already-reviewed implementation:

- Updating `README.md` to describe reviewed behavior.
- Updating architecture or product descriptions to reflect the reviewed implementation.
- Correcting outdated descriptions, Markdown formatting, links, or typographical errors.
- Updating documentation indexes and routing references without changing the underlying policy.

For a purely ordinary documentation delta:

- Do not request another independent code review.
- Run the applicable documentation validation checks.
- Verify that the documentation accurately describes the reviewed implementation.
- Confirm that no production code, executable configuration, dependency, test, or quality-gate change was introduced.
- Keep the previous review valid for the previous implementation.

Do not fabricate a new review approval for the documentation commit. Record:

- The previously approved implementation SHA.
- The final PR head SHA.
- The documentation-only delta between them.
- The documentation validation result.
- The reason independent code re-review was not required.

Verify the complete delta between the approved implementation and the final head:

```bash
git diff --name-status <approved-sha>..<final-head-sha>
git log --oneline <approved-sha>..<final-head-sha>
git diff <approved-sha>..<final-head-sha>
```

Examining only the latest commit is insufficient. If the delta contains anything outside documentation, or if it changes substantive requirements, return to the normal review procedure for the affected work.

#### Substantive documentation changes

File extension alone does not make a change harmless. A change that modifies any of the following is substantive and needs the appropriate independent review or maintainer decision:

- Engineering requirements or coding rules.
- Security or privacy policy.
- Architecture contracts or accepted decisions.
- Quality-gate, CI, analyzer, or repository policy.
- Issue acceptance criteria or scope.
- Mandatory agent instructions or workflow obligations.

A typo or link correction in a policy document may still be ordinary if it does not change meaning. A substantive edit to the same document is not.

If production code, executable configuration, dependencies, tests, scripts, or quality-gate behavior changes after approval, return to the existing code review procedure. The documentation-only exception must not weaken implementation review requirements.

## Required outputs

- A review report in the [review report template](templates/review-report.md) with the reviewed SHA and decision.
- Acceptance-criteria coverage with evidence.
- The local validation result and the CI state for the reviewed head.
- Blocking and non-blocking findings with stable identifiers.
- Verification performed, the commit it applies to, and unverified areas.
- A clear handoff to remediation when changes are requested.
- For a documentation-only follow-up, the approved implementation SHA, final head, delta, validation result, and reason no re-review was required.

## Exit criteria

- The review approves the exact head commit and has no blocking findings, **or**
- Blocking findings are recorded and handed to [Review remediation](review-remediation.md), **or**
- The implementation is approved, a later delta is proven documentation-only under the exception above, and the required record and validation are complete.

## Prohibited actions

- Reviewing a stale commit, an uncommitted diff, or a summary instead of the actual change.
- Approving a change without checking the acceptance criteria.
- Approving one's own implementation without a fresh independent context.
- Accepting a local result, or a gate reported as left to CI, as complete validation of the reviewed commit.
- Treating a passing build as proof of runtime behavior.
- Hiding a gate change, suppression, or test gap as a style comment.
- Turning a non-blocking preference into a blocking demand without a rule or requirement.
- Treating a `.md` change as documentation-only without inspecting its content and the complete approved-to-final delta.
- Using the documentation-only exception to avoid review of a substantive policy, contract, security, quality-gate, or agent-instruction change.
- Publishing credentials, private data, local absolute paths, or local-only artifact references in the review.

## References

- [Development workflow](development-workflow.md) for the overall sequence.
- [Review report template](templates/review-report.md) for the output format.
- [Implementation](implementation.md) for the preceding stage.
- [Review remediation](review-remediation.md) for the following stage.
- [Coding standards](../../CODING_STANDARDS.md), [architecture](../architecture.md), [ADRs](../adr/), and [quality gates](quality-gates.md) for review criteria.
- [GLOSSARY.md](../../GLOSSARY.md) and [domain guidance](domain.md) for canonical terminology.
- [Development](../development.md#quality-gates) for validation commands and [workflow scripts](../development.md#workflow-scripts) for range and validation entry points.
- [GitHub operations](github-operations.md) for review publication and local-only artifact policy.
