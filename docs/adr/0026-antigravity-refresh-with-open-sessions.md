# ADR-0026: Refresh Antigravity while its sessions are open

- **Status:** Accepted
- **Date:** 2026-12-24
- **Deciders:** Maintainer
- **Supersedes:** [ADR-0016](0016-antigravity-manual-quota-refresh.md) in part: the check for an existing Antigravity process and the rule that sessions must be closed. The statements in [ADR-0021](0021-single-action-antigravity-refresh.md) and [ADR-0024](0024-antigravity-updated-executable.md) that keep this check no longer apply.
- **Related:** [Issue #138](https://github.com/babo-jeonguk/BaboJUPulse/issues/138)

## Context

A **Refresh** was refused while any Antigravity process was running. ADR-0016 added this because of [antigravity-cli #1884](https://github.com/google-antigravity/antigravity-cli/issues/1884). A second `agy` start, including `agy -p "/usage"`, could resume a conversation that another process was still running and send model requests for it. ADR-0016 asked for separate evidence before a read runs next to an open session.

That evidence exists now:

- The [CLI changelog](https://github.com/google-antigravity/antigravity-cli/blob/main/CHANGELOG.md) for 1.5.24 says that interactive and print-mode (`-p`) starts no longer resume unrelated interrupted conversations. Only the headless server modes still do.
- A reporter who had reproduced the problem with `agy -p "/usage"` on 1.5.18 and 1.5.21 could not reproduce the automatic resume on 1.6.0, on Linux. Issue #1884 stays open for two clients that explicitly resume the same conversation. BaboJUPulse never resumes one.
- [Paseo](https://github.com/getpaseo/paseo) runs the same command without a check for open sessions.

## Decision

- A **Refresh** does not look for other Antigravity processes. The `Close sessions` state is removed.
- The guide names CLI 1.5.24 as the first suitable version. The app has no version check. The executable has no version resource, and asking the CLI for its version would be one more start.

The command, time limit, ownership of the started process tree, signature check, and parser do not change.

## Consequences

- The user can read the quota without closing their work.
- With a CLI before 1.5.24, a **Refresh** next to a running conversation can disturb it and spend quota. The CLI updates itself by default, which makes such a version unlikely.
- A later CLI version could bring the problem back. BaboJUPulse would not notice it.
