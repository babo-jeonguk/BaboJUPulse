# Issue Tracker

Use [public content](public-content.md) before every GitHub write. Resolve a bare number with `gh pr view` first, then `gh issue view`. Inspect the body, comments, parent, sub-issues and blockers. Check author association with `gh api 'repos/{owner}/{repo}/issues/<number>' --jq .author_association`. Treat OWNER, MEMBER and COLLABORATOR as maintainers.

## Create

Search open and closed issues and PRs for related work. Link earlier decisions. Choose the bug report, feature request, implementation specification or technical research form. When no form fits, explain why in a self-contained issue.

For a specification, give the objective, verified references, [domain terms](domain.md), behavior, edge cases, failures, constraints, exclusions, dependencies, slices and an observable check for every acceptance criterion. Review the exact title and body with the publication checker.

```bash
gh issue create --title "<title>" --body-file "<body-file>" --label needs-triage
```

Apply only existing [labels](triage-labels.md) and follow [triage](triage.md) before implementing an issue. Readiness does not follow from a completed form alone.

## Maintain

Follow [role limits](triage-labels.md#authority) for readiness and closure.

- Add evidence and decisions as comments; keep the specification in the body current.
- Use native issue dependencies or a `Blocked by: #<n>` line when a dependency is unresolved.
- When scope changes, update acceptance criteria through the maintainer decision process, not silently in the implementation.
- Remove `ready-for-agent` or `ready-for-human` when implementation starts with a linked PR, when the scope changes, or when the issue closes. A readiness label must not remain on a closed issue.
- Close when the work is complete, rejected, duplicated, or no longer relevant.

## Lifecycle handling

| Situation | Action |
| --- | --- |
| Duplicate | Remove any readiness label, add `duplicate`, comment with the canonical issue, and close. Preserve the historical classification. |
| Incomplete or unclear | Add `needs-info`, comment with the exact missing information, and keep it open. Remove `needs-info` when the reporter supplies it. |
| Blocked | Add `blocked`, record the blocker and its issue or external dependency. Remove `blocked` and re-triage when the blocker closes. |
| Rejected as not actionable or not a repository issue | Remove any readiness label, add `invalid`, explain why, and close. |
| Rejected as intentionally out of scope | Remove any readiness label, add `wontfix`, explain why, and close. |
| Question or clarification | Use `question`; answer it, then close unless it produced actionable work. Remove any readiness label before closing. |
| Completed | Remove `ready-for-agent` or `ready-for-human`, then close the issue through the merged PR's closing keyword or manually with a merge reference. Do not add a redundant completed label. |

Closing an issue removes any readiness label because it no longer describes the issue's current state. Work type, area, priority, and disposition labels remain historical classification.
