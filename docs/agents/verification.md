# Verification

Choose checks by the behavior and files that changed. [Quality gates](quality-gates.md) owns enforcement, suppression approval and CI coverage. [Development](../development.md#workflow-scripts) owns commands and prerequisites.

- Product behavior needs deterministic [tests](../development.md#tests). Reproduce a bug with a failing regression test before fixing it. Exercise failure and missing capability paths without real accounts or hardware.
- For Windows integration, use the relevant [manual checks](../development.md#windows-specific-validation). Mark anything not exercised on Windows unverified.
- For documentation run both [documentation checks](../development.md#documentation-validation). For workflow scripts run ShellCheck and the synthetic tests through `scripts/workflow/validate.sh targeted --workflow`.
- For dependencies follow the [dependency rules](../../CODING_STANDARDS.md#dependencies) and verify restore and audit. For analyzer or gate changes stop for [approval](quality-gates.md#suppression-policy).

Run `scripts/workflow/validate.sh changed` without options on the clean commit before each push or local handoff. Record the commit, selected gates and `deferred_to_ci`. The optional full run cannot replace CI. Fix failures at their cause and rerun. Report unavailable checks and any concurrent changes that invalidate the evidence.

**Done when:** required local checks pass on the handed-off commit. Before merge verify all [final checks](workflow-pull-request.md#entry-criteria).
