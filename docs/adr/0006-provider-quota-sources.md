# ADR-0006: Provider quota sources

- **Status:** Accepted
- **Date:** 2026-11-30
- **Deciders:** Maintainer

## Context

[Issue #31](https://github.com/babo-jeonguk/BaboJUPulse/issues/31) researched supported, read-only quota interfaces for Codex, Claude Code, Antigravity, and OpenCode Go. [ADR-0004](0004-system-metric-sources.md) and [ADR-0005](0005-gpu-and-vram-metric-sources.md) established the **Metric Sample** availability and freshness contract, and they defer CPU and GPU temperatures. The product now needs a first **Provider** walking skeleton without turning one provider's protocol into the shared model.

The product language is defined in [GLOSSARY.md](../../GLOSSARY.md). A **Provider** is an external AI coding subscription service. An **Account** is one subscription identity configured in BaboJUPulse. A **Quota Snapshot** is the observed quota state of one **Account** at a point in time. **Quota Windows**, **Quota Resets**, and **Banked Resets** are provider-defined and are not assumed to share a schedule, unit, or relationship.

The research was conditional. It verified current primary documentation and the installed WSL Codex CLI 0.172.0 generated schema, but no live provider account was queried and no Windows-native runtime was verified. This ADR records a source decision, not live proof of any provider's response.

## Decision

### First provider

Codex is the first **Provider**, through an owned `codex app-server` child process using JSON-RPC over stdio. The integration is local-only monitoring for a normal-user Windows desktop application. It delegates authentication to the provider's own CLI login; BaboJUPulse does not own or copy a Codex credential in this slice.

Only an explicitly configured account is monitored. The account is disabled by default until the user selects a trusted Windows-native Codex executable and consents to starting the app server. Starting the process can contact the provider through the CLI's existing login.

### Supported Codex operations

BaboJUPulse uses only the documented read operations needed to establish identity and quota:

- `initialize`, followed by the `initialized` notification.
- `account/read` with `refreshToken` false or omitted.
- `account/rateLimits/read`, with `excludeResetCreditDetails` enabled for background refreshes and omitted for the initial binding read.

No login, logout, account switch, inference request, reset redemption, plan change, token delegation, experimental opt-in, undocumented endpoint, proxy attachment, or arbitrary shell command is used. The adapter never calls `account/rateLimitResetCredit/consume` or `accountSession/switch`.

The adapter owns the process, handshake, message bounds, request identifiers, response matching, notifications, unexpected server requests, version compatibility, identity checks, parsing, window and banked-reset mapping, error translation, and child cleanup. A new short-lived child is used for each refresh. It is never attached to a user's running app server or a local control socket.

The child starts as `codex -s read-only -a never app-server --listen stdio://` ([Issue #126](https://github.com/babo-jeonguk/BaboJUPulse/issues/126)). The read-only sandbox and no-approval options come from published usage readers, such as [CodexBar](https://github.com/steipete/CodexBar). They restrict the child further and do not change the quota answer.

The protocol is treated as version-dependent. The installed executable must support the required methods and response shapes. An unsupported method or platform, a signed-out session, an API-key or other non-subscription login, or an ambiguous identity is an explicit failure, not a guessed account.

### Account and quota semantics

- Subscription authorization and account identity are verified with `account/read` and the full `account/rateLimits/read` response before binding.
- ChatGPT user identity (`userId`) and backend subscription/workspace identity (`accountId`) are distinct and both are part of the binding when available.
- Identity is checked before and after a quota read. An account-change notification or an identity mismatch rejects the result.
- The keyed `rateLimitsByLimitId` view is preferred when present, including an empty map. The legacy `rateLimits` mirror is used only when the keyed view is absent or null.
- Provider bucket keys remain opaque. Primary and secondary window identity is retained. No universal five-hour or weekly schedule is assumed.
- `usedPercent` is a consumed percentage. Remaining percentage is shown only as an explicitly derived complement of a valid consumed percentage for a percentage window. Amounts and percentages are never converted into each other.
- A valid zero is valid data. A missing window or field is unavailable, not zero.
- `windowDurationMins` and `resetsAt` are optional. Invalid optional values are omitted without discarding otherwise valid data.
- `rateLimitResetCredits.availableCount` is the authoritative **Banked Reset** count. An absent summary is unavailable and zero is valid. Detail rows are not needed for the count.
- The read is read-only. BaboJUPulse never consumes or redeems a reset and never infers that a reset happened from a percentage or timestamp.
- The source observation time is used when the provider supplies one; otherwise the actual acquisition time is recorded. A receipt time is not presented as a backend observation time.
- Unknown response fields are ignored for forward compatibility. Missing or contradictory critical identity fails closed.

### Common provider contract

The application owns a small pure provider port. It returns an account-scoped quota observation or an explicit failure with source and acquisition timing. A Codex response DTO, JSON document, credential, process handle, HTTP status, or provider request field does not cross that port. The port's read operation means "obtain the best available observation"; it does not require every future provider to perform a network refresh. Passive providers may retain an older source time or report unavailable data.

Account consent, binding, and removal stay explicit at a narrow enrollment seam. Codex-specific configuration and binding inputs remain behind the Codex adapter. The application selects one provider through composition and owns refresh scheduling, cancellation, per-account generation, retention, backoff, and publication. Presentation renders shared quota fields and generic status without switching on a provider type.

Future providers are candidates, not approved implementations:

- **Claude Code:** passive status-line delivery during an active session. It has no account identity in the payload and cannot be asked for a fresh server value. [ADR-0023](0023-claude-code-direct-usage-read.md) later accepts a direct read.
- **Antigravity:** passive status-line buckets. It carries provider-defined bucket identifiers and requires coexistence with the user's single status-line command. [ADR-0010](0010-antigravity-passive-capture.md) records the accepted passive source; [ADR-0016](0016-antigravity-manual-quota-refresh.md) later accepts a manual-only source for new enrollment, which is not implemented.
- **OpenCode Go:** a documented key-based HTTPS usage endpoint. It requires a user-supplied key and does not expose an identity endpoint.

No second production adapter, provider registry, plugin loader, authentication framework, HTTP/stdio abstraction, or placeholder adapter is introduced by this decision.

### Runtime scope

Only a Windows-native executable and configuration context are supported. `wsl.exe`, distro discovery, Linux filesystem paths, WSL shims, and dual-platform provider abstractions are out of scope and are not a planned follow-up. If the selected executable cannot be launched safely without an arbitrary shell command, the account is reported unsupported.

### Deferred temperature work

The temperature deferral from [Issue #30](https://github.com/babo-jeonguk/BaboJUPulse/issues/30) is unchanged. CPU and GPU temperatures remain deferred candidates, not removed from product scope. [ADR-0004](0004-system-metric-sources.md) and [ADR-0005](0005-gpu-and-vram-metric-sources.md) are historical records and are not rewritten.

## Alternatives considered

### A provider-specific quota API surface in the shared model

Rejected. It would make Codex protocol fields, bucket assumptions, and reset semantics leak into refresh orchestration and presentation, and it would block a passive provider that cannot perform an on-demand read.

### Claude Code or Antigravity first

Rejected for this slice. Both are passive during an interactive session, neither offers a documented scriptable refresh, and Antigravity needs a single status-line slot. They are weaker first walking skeletons than an on-demand, identity-bearing Codex read that requires no BaboJUPulse-owned secret.

### OpenCode Go first

Rejected for this slice. It is the cleanest on-demand HTTP source, but it requires BaboJUPulse to own a user-supplied key before the account and credential boundary is implemented, and its minimum key scope is not established.

### Token delegation or direct credential-file ingestion

Rejected. The provider CLI remains the owner of login, refresh, and credential storage. Reading provider auth files, cookies, or tokens would widen the credential boundary and create a second authentication implementation.

### WSL transport

Rejected. The product is a Windows desktop utility. Reaching into a Linux distribution would introduce a second filesystem, executable, and credential context that is not the product target.

### Attaching to a running app server

Rejected. A refresh owns a short-lived child. Attaching to a user's running server or control socket would make lifetime, authorization, and cleanup depend on another process.

## Consequences

### Positive

- The first provider can be added without a BaboJUPulse-owned provider secret.
- The common contract is shaped by an on-demand, multi-window provider but does not assume those properties.
- Read-only operations, identity checks, bounded process ownership, and explicit failure states are fixed before production code.
- A future provider can be added primarily behind the port and composition.

### Negative

- The integration depends on a documented but evolving app-server protocol and on an installed Codex CLI.
- The Windows-native runtime and live account read remain unverified until an authorized environment exists.
- The first provider does not exercise a passive source, a user-supplied key, or an HTTP source.
- Banked-reset ownership per window remains provider-specific and is not inferred.

### Risks and limits

- Starting the app server can contact the provider and may perform workspace-routing discovery with the CLI's saved login.
- Provider terms and the app-server authentication boundary can change.
- A running CLI account can change underneath a reader; the adapter rejects a detected race but cannot prevent an external change.
- A local user who can run the same account can also run the CLI outside BaboJUPulse; this decision does not provide provider-side access control.

### Follow-up

- Verify the installed Windows-native Codex version and one authorized real read before claiming live coverage.
- Record separate provider-specific work for Claude Code, Antigravity, OpenCode Go, and banked-reset ownership per window.
- Keep temperature sources deferred until their licensing, normal-user access, and semantics are established.

## References

- [Issue #31 research handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/31#issuecomment-7273434761).
- [Codex App Server documentation](https://developers.openai.com/codex/app-server).
- [Codex app-server protocol notes](https://github.com/openai/codex/blob/main/codex-rs/app-server/README.md).
- [Codex account rate-limit response schema](https://github.com/openai/codex/blob/main/codex-rs/app-server-protocol/schema/json/v2/GetAccountRateLimitsResponse.json).
- [Claude Code status line](https://code.claude.com/docs/en/statusline).
- [Antigravity status line](https://antigravity.google/docs/cli/statusline).
- [OpenCode Go](https://opencode.ai/docs/console/go/) and [Console API](https://opencode.ai/docs/console/api/).
- [ADR-0004](0004-system-metric-sources.md), [ADR-0005](0005-gpu-and-vram-metric-sources.md), [GLOSSARY](../../GLOSSARY.md), and [Architecture](../architecture/architecture.md).
