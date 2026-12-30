# Triage

Use [issue operations](issue-tracker.md) and the [label definitions](triage-labels.md). Triage applies to incoming issues. A direct maintainer request can enter design without creating an issue.

## Readiness

A maintainer or an explicitly delegated triage agent:

1. Confirms the problem and the affected area.
2. Confirms or changes exactly one work type (a form may pre-apply an unambiguous one) and assigns at least one functional area.
3. Assigns one priority when the issue is ready to schedule.
4. Removes `needs-triage`.
5. Applies `ready-for-agent` when the issue is fully specified for implementation by an agent, or `ready-for-human` when it needs human judgment or manual work.
6. Leaves the issue in `needs-info` or `blocked` when it is not ready.

Readiness requires all of the following:

- One work type, at least one functional area, and one priority label are applied.
- The problem or objective is unambiguous.
- Acceptance criteria are observable and testable.
- Relevant domain terms are canonical, and a material ambiguity is resolved or explicitly blocking.
- Scope and out-of-scope items are explicit.
- Constraints, failure behavior, and important edge cases are stated.
- Dependencies are known and satisfied or explicitly blocking.
- Verification requirements are stated.
- No unresolved question requires a maintainer decision.
- The issue does not depend on inaccessible local artifacts.

An implementation-specification form that is filled in but has unresolved questions remains in triage. Do not apply a ready label merely because a template was completed.

## Reply

Apply the [lifecycle action](issue-tracker.md#lifecycle-handling) and preserve historical classification. Merge a rejection record through a pull request that says `Refs`, not `Closes`, before you link it. Who opened the issue, checked as in [issue operations](issue-tracker.md), decides what you post:

- **A maintainer:** post what the triage skill says.
- **An outside contributor:** keep the skill's brief or notes in the `triage` folder of `.scratch/`. In their place post only the matching comment, below the skill's AI disclaimer. Fill it in with plain words, for a reader who does not know this workflow. For an outcome without a comment here, explain it in the same way.

```text
ready-for-agent, ready-for-human
  @<author> Thank you for opening this! We accept it and plan to <what will change>. <What is left out and why, when anything is.>

needs-info
  @<author> Thank you for opening this! To continue, we need your answer to:
  - <question>

wontfix, already implemented
  @<author> Thank you for opening this! The project already does this: <where it is and how to use it>. If your case is different, reply here.

wontfix, rejected
  @<author> Thank you for opening this! We decided not to do this because <reason>. <Link to the rejection record, when the skill writes one.> If your case is different, reply here.
```

**Done when:** the issue has a justified disposition or a clear next action and the appropriate lifecycle label, if any.
