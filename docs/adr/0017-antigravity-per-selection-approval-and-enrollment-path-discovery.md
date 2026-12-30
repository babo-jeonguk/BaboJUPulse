# ADR-0017: Antigravity per-selection approval and bounded enrollment path discovery

- **Status:** Accepted
- **Date:** 2026-12-19
- **Deciders:** Maintainer
- **Superseded in part by:** [ADR-0024](0024-antigravity-updated-executable.md): the saved SHA-256 and the new enrollment after a file change.
- **Supersedes:** [ADR-0016](0016-antigravity-manual-quota-refresh.md) in part: the fixed 1.5.27 release/digest mapping, required version metadata, and manual-only enrollment path selection. ADR-0016 remains authoritative for the manual acquisition contract, process containment, parser, identity limits, notification exclusion, and passive coexistence.
- **Related:** [Issue #94](https://github.com/babo-jeonguk/BaboJUPulse/issues/94), [Issue #79](https://github.com/babo-jeonguk/BaboJUPulse/issues/79), [ADR-0006](0006-provider-quota-sources.md), [ADR-0009](0009-claude-code-passive-capture.md), [ADR-0013](0013-claude-code-independent-capture-contexts.md), [ADR-0016](0016-antigravity-manual-quota-refresh.md)

## Context

ADR-0016 accepted a manual Antigravity source but limited executable eligibility to one tested official Windows x64 1.5.27 binary identified by a compiled-in digest-to-release mapping. That restriction rejected other signed native Antigravity CLIs and made version metadata an eligibility signal instead of descriptive provenance. Enrollment for Codex, Claude Code, and Antigravity also required users to find executables or configuration directories without bounded help, while the available Windows `where` search includes the current directory and can follow untrusted reparse redirects.

The publisher signature proves only that the signer signed the selected file. It does not prove product identity, subscription identity, backend compatibility, or parser compatibility, and it is not an authorization for automatic reads, a release catalog, or background polling.

## Decision

### Per-selection Antigravity executable approval

- New manual Antigravity approval requires explicit user consent and a non-executing inspection of an explicitly selected Windows x64 native executable named `antigravity.exe` or `agy.exe` with a trusted Google Authenticode signer and a readable SHA-256 digest. Malformed images, wrong architecture, scripts, shims, invalid or untrusted signatures, unreadable required metadata, and missing files fail closed without starting the candidate or invoking `--version`, `--help`, install, or update.
- Eligibility is independent of the release version. Unknown, absent, unreadable, or arbitrary version metadata is descriptive only and never a release allowlist. There is no release catalog or compiled-in digest-to-version mapping. A valid signature and digest do not establish parser compatibility.
- Persistence records the explicit path and the exact per-selection SHA-256 only for change detection. New approval does not store a release-version requirement. Legacy manual records carrying the older `cliVersion` setting remain readable, executable under the same per-selection digest check, and removable without migration or startup rewrite. Inert downgrade cleanup references and passive records remain unchanged.
- Before every manual Refresh attempt the adapter rechecks the non-executing native-image, trusted-signer, path, and exact approved-digest gate. A changed path or binary fails closed with an executable rejection and requires explicit removal and re-enrollment to grant renewed approval. It is never silently reapproved, rebound, or reconciled.
- The manual-only Refresh confirmation, fixed argument list, 18-second bounded owned-process contract, strict response parser, in-memory observation, unverified identity label, notification exclusion, and passive-record coexistence from ADR-0016 are preserved. [ADR-0021](0021-single-action-antigravity-refresh.md) supersedes the per-acquisition Refresh confirmation only; the remaining contract stays in force.

### Bounded read-only enrollment path discovery

- Discovery runs behind a small portable read-only source seam with a bounded Windows metadata implementation. It reads environment variables and file attributes on bounded asynchronous work with cancellation. It never launches a candidate, opens an executable or directory for contents, reads credentials, settings, transcripts, or provider responses, or writes local state.
- Codex executable discovery checks explicit local absolute `PATH` entries for the exact file name `codex.exe`. Antigravity executable discovery checks the same local entries for exact `antigravity.exe` and `agy.exe`. Candidate names are not wrappers, scripts, or shims.
- Claude Code configuration-directory discovery uses an explicit `CLAUDE_CONFIG_DIR` when nonempty, otherwise the default `.claude` directory below the user profile. It checks only that the declared directory exists as a local non-reparse directory; it does not read settings, credentials, or contents, and directory identity/collision policy remains the existing Claude Code context policy.
- Discovery excludes empty, relative, and current-directory `PATH` entries, UNC/network and mapped-network targets, reparse points along any path component, wrappers, and non-exact names. Current-directory exclusion and `PATH` directory deduplication compare reliable physical directory identity from Windows directory-handle `FileIdInfo` metadata (64-bit volume serial number plus full 128-bit file ID), not path spelling; aliases that resolve to the current directory or an already-inspected directory are excluded. If the current directory or a usable `PATH` directory cannot supply reliable identity, discovery is incomplete with no prefill and manual Browse remains available. PATH entries, candidates, path length, and path components are bounded; cancellation stops awaiting results; missing locations are skipped, while inaccessible or failed locations mark the result partial so the UI keeps manual selection.
- Codex home is independent and is never discovered or prefilled. OpenCode Go remains key-only. Existing Rebind, Replace-key, Repair, and non-Add flows are unchanged; in Add Codex only, changing Codex home by typing, Browse, or clearing invalidates previously checked consent.

### Add account integration

- Only untouched Add enrollment target fields start discovery. One complete unique candidate may prefill the target field for explicit user confirmation. Multiple complete candidates are shown as an explicit choice and are never auto-selected. Zero candidates, partial results, and failures leave the field to manual entry or Browse. Browse remains available in every dialog.
- Manual edits and Browse selections override discovery and are never overwritten by a late result. Switching provider, Cancel, Close, Confirm, and teardown cancel pending discovery and suppress late publication. Switching providers discards the outgoing draft and consent so re-entry starts with a fresh form, subject to the target-change rule below.
- Any effective change to the discovery target (unique prefill, explicit candidate choice, manual edit, or Browse selection) invalidates a previously checked consent checkbox so the user must consent to the selected target again. In Add Codex, any Codex home text change including clearing also invalidates consent. Alias and other independent fields do not gain discovery behavior.
- The change adds no provider, automatic quota request, WSL integration, automatic settings or credential edit, or background service. Guidance and decision records are updated to match this contract. Native Windows dialog behavior and live Antigravity acquisition remain separately authorized verification; synthetic tests prove the portable policy, bounds, and UI contracts only.

## Alternatives considered

### Keep a fixed release catalog

Rejected. A compiled-in digest/release allowlist conflates publisher trust with compatibility and rejects signed native CLIs outside one tested release. Eligibility now requires signer, architecture, expected name, and exact per-selection approval, while a changed binary still fails closed until renewed approval.

### Probe candidates with `--version`, `--help`, or another child launch

Rejected. Every launch is another provider interaction and can disturb an unresolved session-recovery path. Discovery and enrollment inspect metadata only.

### Use `where` or search the current directory and reparse redirects

Rejected. Windows `where` searches the current directory and may return a network or redirected target. Discovery enumerates only explicit local absolute `PATH` entries with bounded metadata checks that reject current-directory, network, and reparse paths.

### Prefill multiple candidates, overwrite edits, or auto-select on missing results

Rejected. Multiple matching paths are ambiguous, late results can race user intent, and failed or partial discovery cannot justify guessing. One unique candidate is only a confirmation convenience, and manual entry or Browse always remains available.

### Discover Codex home or OpenCode Go keys

Rejected. Codex home is a distinct account context that must remain independent, and OpenCode Go is key-only with no local path target.

## Consequences

### Positive

- Signed native Antigravity executables are approved per selection without a version allowlist or release catalog.
- Legacy manual records keep working and remain removable without migration.
- Users receive bounded local help for executable and Claude Code directory selection without automatic launching or credential reads.
- Ambiguous, changed, partial, canceled, or failed paths stay explicit and manual.

### Negative and limits

- A valid publisher signature and readable digest do not prove product identity, parser compatibility, or that a future CLI response will remain accepted; execution still fails closed on changed binaries and invalid responses.
- Discovery offers path candidates only; enrollment still performs the authoritative non-executing signature and image check, and a file can change between inspection and process creation.
- Discovery is Windows-native only, has no WSL or network support, and does not inspect contents.
- Native Windows dialog layout/DPI/accessibility and live provider behavior remain runtime verification items outside synthetic tests.

## References

- [Issue #94](https://github.com/babo-jeonguk/BaboJUPulse/issues/94), [Issue #79](https://github.com/babo-jeonguk/BaboJUPulse/issues/79), and [Windows `where`](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/where).
- [ADR-0016](0016-antigravity-manual-quota-refresh.md), [Architecture](../architecture/architecture.md), [Product scope](../product-scope.md), [Antigravity manual refresh](../antigravity-manual-refresh.md), [Verification](../agents/verification.md), and [GLOSSARY](../../GLOSSARY.md).
