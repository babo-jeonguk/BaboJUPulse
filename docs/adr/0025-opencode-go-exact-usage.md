# ADR-0025: OpenCode Go exact usage

- **Status:** Accepted
- **Date:** 2026-12-24
- **Deciders:** Maintainer
- **Supersedes:** [ADR-0008](0008-user-supplied-key-enrollment.md) in part: the rule that only the usage endpoint is called. Key storage, binding, transport limits, and the mapping of the usage endpoint stay.
- **Related:** [Issue #125](https://github.com/babo-jeonguk/BaboJUPulse/issues/125)

## Context

The documented OpenCode Go usage endpoint rounds each percentage down to a whole number. The OpenCode Console's own Go page reads another address that returns the used and total amounts. [Paseo](https://github.com/getpaseo/paseo) reads that address first and uses the documented endpoint when it fails.

## Decision

This ports Paseo's `readKey` and `readConsoleGo`.

- A read first sends `GET https://opencode.ai/console/api/go/status` with the same key and a three-second limit.
- The answer counts only when it names a Go product (`go`, `go-plus`, or `go-teams`), has access, and has at least one readable meter. The consumed percentage is used divided by limit, at most 100. A meter that cannot be read is left out.
- After any failure, including a refused key, the read continues with `GET https://opencode.ai/inference/go/v1/usage`. That answer alone decides what an error of the key means.
- Both requests follow the transport rules of ADR-0008: no redirects, cookies, or proxy, a 64 KiB response limit, and cancellation.
- Add account names both addresses before the user consents.
- An account added before this decision also uses both addresses, without a new consent. The host, the provider, and the purpose stay the same.

Paseo sends the second request to `https://opencode.ai/zen/go/v1/usage`. BaboJUPulse keeps the address in the [OpenCode Go documentation](https://opencode.ai/docs/console/go/).

## Consequences

- Percentages can show a decimal instead of a value up to one point too low.
- The Console address is not publicly documented and can change. A read then costs one more request of at most three seconds and shows the rounded values.
- The key goes to two addresses of the same host.
