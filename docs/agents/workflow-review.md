# Agent Workflow: Review

Find what is wrong with a committed change, and decide what to do about every finding. When asked only to review, report the findings with their verdicts to whoever asked, and stop.

```text
            comments on an open pull request
                            │
                            ▼
start ──> review ──> verdicts ──┬─ nothing to fix ──> pull request
            ▲                   └─ to fix ──> design ──> implementation ──┐
            └─────────────────────────────────────────────────────────────┘
```

## 1. Review

Request fresh independent review through BaboJUBus with the approved `code-reviewer` profile, one task per axis of the code-review skill. Send the skill, both coding standards, request or issue, design, evidence and earlier verdicts. The implementer cannot approve their own change.

```bash
scripts/workflow/validate.sh range --base <base-sha> --head <head-sha>
git diff <base-sha>...<head-sha>
git log --oneline <base-sha>..<head-sha>
```

Check the complete change against the specification and engineering rules. Verify claims independently, including tests, unsupported capabilities, privacy and gate integrity. Re-review from the last reviewed commit after fixes, returning to the full range for shared interface or behavior changes. Restart affected review if the head moves.

**Done when:** both axes have reported on the same head. Record the decision and stable finding IDs with the review template `docs/agents/templates/review-report.md`.

## 2. Verdicts

Check each finding against the current code. Keep its ID across rounds. A settled finding returns only with new evidence.

| Verdict            | When                                                                                                                                                                                   | Evidence                                                                  | Next                                                         |
| ------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------- | ------------------------------------------------------------ |
| Fix                | The change misses a requirement, breaks a coding standard, causes or widens a defect, or leaves a security or data-loss risk in code it touches; or a judgement call is worth its cost | The failure reproduced, or the requirement, standard, or benefit at stake | Design, then implementation                                  |
| Refuted            | The finding is wrong, or a judgement call is not worth its cost                                                                                                                        | The code, contract, or run that disproves it, or that cost                | Nothing                                                      |
| Intended           | A requirement or recorded decision calls for it                                                                                                                                        | That requirement or decision                                              | Nothing                                                      |
| Follow-up          | The problem is real but older than the change, and Fix does not apply                                                                                                                  | The same problem at the base commit                                       | Track an authorized follow-up                                              |
| Maintainer decides | The answer is a product decision, or requirements conflict                                                                                                                             | The question no requirement answers, or the requirements that conflict    | Ask the maintainer, with the options and what each one costs |

Record each verdict, evidence and commit in the review record, one file for each branch in the `review` folder of `.scratch/`. When authorized, reply to PR findings on the pull request. Report fixes after independent verification and push. Escalate disputed blockers to the maintainer.

**Done when:** every finding has a verdict and evidence.

## 3. Next round

Group fixes, revisit design where needed, add regression coverage and commit. Validate that clean commit, then return its SHA and every prior ID with its status and evidence for independent re-review. Escalate after two unsuccessful fixes for the same blocker, three inconclusive rounds, or a conflict over requirements, security or gates.

**Done when:** the reviewer approves the exact implementation SHA, all blockers are resolved and no decision is pending.

## Documentation-only follow-up after approval

Inspect the complete delta with `git diff --name-status`, `git log --oneline` and `git diff`, each over `<approved-sha>..<final-sha>`. Only ordinary corrections describing already reviewed behavior may retain the earlier approval. Check their accuracy, run documentation validation and record both SHAs, changed files, evidence and the reason for the exception. Never claim approval of a later commit.

Return code, configuration, dependencies, tests, scripts, gate changes and substantive changes to policy, contracts, scope, architecture or agent instructions to independent review. All final CI checks still apply.
