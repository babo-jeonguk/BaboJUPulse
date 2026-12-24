# ADR-0024: Accept an updated Antigravity executable

- **Status:** Accepted
- **Date:** 2026-12-24
- **Deciders:** Maintainer
- **Supersedes:** [ADR-0017](0017-antigravity-per-selection-approval-and-enrollment-path-discovery.md) in part: the per-selection SHA-256 and the rule that a changed file needs a new enrollment. The statements in [ADR-0016](0016-antigravity-manual-quota-refresh.md) and [ADR-0021](0021-single-action-antigravity-refresh.md) that depend on it no longer apply.
- **Related:** [Issue #124](https://github.com/babo-jeonguk/BaboJUPulse/issues/124)

## Context

Each **Refresh** compared the Antigravity executable with the SHA-256 saved at enrollment. `agy` updates itself, so every update made the **Account** unusable until the user removed it and added it again.

[Paseo](https://github.com/getpaseo/paseo), [tinybar](https://github.com/ThiloReintjes/tinybar), and [codex-minibar](https://github.com/vertopolkaLF/codex-minibar) run `agy` from its path. None of them pins the file.

## Decision

- A **Refresh** accepts whatever file is at the saved path when it is named `antigravity.exe` or `agy.exe` and is a native x64 image with a trusted Google signature. It does not compare a digest.
- Enrollment does not compute or save a digest.
- A digest saved by an earlier version is ignored, so its **Account** keeps working without being added again.
- The signature check stays, although the references have none.

Another path still needs a new enrollment. The command, time limit, process ownership, parser, and the check for open sessions do not change.

## Consequences

- An `agy` update no longer interrupts an **Account**.
- Any executable that Google signed for x64 is accepted at the saved path, including an older one.
- A release from before this decision cannot read an **Account** saved without a digest. It can still remove it.
