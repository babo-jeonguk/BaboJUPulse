# ADR-0007: Account identity and credential ownership

- **Status:** Accepted
- **Date:** 2026-11-30
- **Deciders:** Maintainer

## Context

Provider quota monitoring needs a stable local account model without turning BaboJUPulse into a credential broker. The provider already owns its login, refresh, and credential storage. The application still needs to know which local account record it is refreshing, bind that record to the subscription it verified, and detect a changed or missing binding. [Issue #31](https://github.com/babo-jeonguk/BaboJUPulse/issues/31) compared delegated provider-managed login with user-supplied keys in Windows Credential Manager or DPAPI.

The canonical terms are in [GLOSSARY.md](../../GLOSSARY.md). An **Account** is a provider subscription identity configured in BaboJUPulse, not a Windows user account. An **Account Alias** is a user-chosen label, not identity. A **Quota Snapshot** belongs to exactly one **Account**.

## Decision

### Four separate concepts

These are distinct in the model, the persisted configuration, and the user interface:

1. **Local account identity:** an opaque, locally generated UUID that identifies one local account record. It is stable and non-secret. It is never derived from an email address, provider key, token, or provider account identifier.
2. **Provider subscription identity:** what the provider reports, such as a ChatGPT user identifier, backend account/workspace identifier, plan, or workspace name. It is account data. It is held in memory for verification and is not persisted raw or published.
3. **Authorization context:** who authorized access. For this slice, it is delegated provider-managed CLI login. A future user-supplied key for another provider would be a different authorization context.
4. **User-facing label:** the **Account Alias**. It is freely renameable and is never used as an identity or lookup key.

### Delegated authentication first

Provider-owned login and refresh remain with the provider CLI. BaboJUPulse does not:

- Copy, read, parse, or store `auth.json`, credential files, cookies, access tokens, or refresh tokens.
- Scan Windows Credential Manager for provider entries.
- Implement provider login, logout, token refresh, or account switching.
- Delegate a provider token to another process.

The Codex adapter starts the explicitly selected CLI executable and uses its documented local app-server read surface. The account is read-only from BaboJUPulse's perspective.

### Local account configuration

The application persists one versioned, non-secret configuration under the current user's local application data directory. It is intentionally outside roaming profiles and is excluded from any future sync feature. The current configuration contains only:

- Schema version.
- Local account UUID.
- Provider identifier.
- Account Alias.
- Enabled state.
- Explicitly selected executable path and, when the user chooses one, the intended Codex home/configuration context.
- Authorization kind.
- A keyed binding fingerprint, not a raw provider identifier.
- Last successful verification time.

The file is written atomically through a temporary file in the same directory and an atomic replace/move. A missing, corrupt, unsupported-version, or unreadable configuration is not repaired by guessing. It leaves quota monitoring disabled and requires explicit re-confirmation before binding again.

The application does not store emails, user identifiers, backend account identifiers, workspace names, tokens, cookies, or raw provider responses in configuration, logs, tooltips, or public artifacts. Display labels such as a plan are provider data and are shown only from a verified observation.

### Binding

Before an account is enabled, the adapter performs a full read that establishes ChatGPT subscription authorization and the provider identity. The binding uses both the provider user identity and the backend subscription/workspace identity when the provider supplies both. They are not assumed to be equal, and neither replaces the local account UUID.

A per-account random HMAC key is generated with a cryptographic random source and stored in a Windows Credential Manager `CRED_TYPE_GENERIC` entry named in the application's namespace. The key is non-roaming and scoped to the current Windows user and machine (`CRED_PERSIST_LOCAL_MACHINE`). The configuration stores only an HMAC-SHA-256 fingerprint over a canonical encoding of the verified provider binding. Raw identifiers remain in memory only.

On every read, the adapter checks that the active provider identity matches the stored binding. A missing key, missing fingerprint, identity mismatch, missing identity, or ambiguity produces an explicit account-mismatch or re-confirmation state. Polling is suspended until the user explicitly rebinds or removes the account. No automatic rebind, silent account adoption, or cross-account snapshot retention is allowed.

The initial binding read and every refresh check identity before and after the quota read. An account-change notification during the read rejects the result. A late result from a stopped or replaced account generation is suppressed rather than published.

### Deletion and rebinding

Deleting an account stops its refresh, removes the local configuration record, and deletes its namespaced credential entry. A deleted local account UUID is not reused. The user is told to revoke provider-side access or log out with the provider's own CLI when appropriate; BaboJUPulse does not perform that action.

Rebinding is explicit. It repeats the full authorization and identity read, rotates the HMAC key, writes the new credential first, and then replaces the fingerprint and re-enables the account. A failed rebind leaves the previous state disabled or unchanged rather than guessing.

Changing only the **Account Alias** does not read the provider and does not change the binding.

### Credential storage for future owned secrets

This slice owns no provider secret. When a future provider requires a user-supplied key, the accepted default is a Windows Credential Manager generic entry scoped to the local user/machine, with a namespaced target such as `BaboJUPulse/<provider>/<local-account-id>`. DPAPI `CryptProtectData` without `CRYPTPROTECT_LOCAL_MACHINE` is an alternative if a credential-manager entry is unsuitable. Machine-scope DPAPI encryption is rejected because any user on the machine could decrypt it.

No credential-entry UI, general secret abstraction, or future-provider key flow is implemented in this slice. Adding one needs its own provider-specific work and review.

### Related decision: Antigravity manual source

[ADR-0016](0016-antigravity-manual-quota-refresh.md) records a provider-specific exception for new Antigravity enrollment. The result is an **Unverified Current CLI Sign-in Context**, not a verified subscription binding, and the existing passive email comparison marker cannot authenticate it. It does not change delegated login, binding, credential storage, rebinding, or removal rules for Codex, OpenCode Go, Claude Code, or legacy passive Antigravity records.

### Threat model and limits

Windows Credential Manager and a user-scoped local file protect at rest against another local user, offline disk access, ordinary backup inspection, and casual disclosure. They do not protect against:

- Malware, a debugger, or process injection running as the same Windows user.
- An administrator.
- The provider's own backend or another authorized client for the same account.
- A user who deliberately copies or backs up the local profile.
- A backup or sync product that ignores the local-data location and indexes the file.

Protection at rest is not a substitute for provider-side revocation, least privilege, or the provider's own session expiry. The application does not claim stronger isolation than the Windows user boundary.

## Alternatives considered

### Store raw provider identifiers in configuration

Rejected. A provider user or workspace identifier is account data, can change, and is not needed for display. A keyed fingerprint supports mismatch detection without persisting the identifier.

### Use an email address, plan, or alias as identity

Rejected. Email addresses and plans can change or be shared, and an alias is a user label. None is a safe account key.

### Read the provider's credential files directly

Rejected. It would make BaboJUPulse a credential consumer, couple it to undocumented file formats, and duplicate the provider's authentication and refresh behavior.

### Token delegation

Rejected. It would make BaboJUPulse a token owner and is not the intended local monitoring boundary.

### DPAPI machine scope

Rejected outright. It permits decryption by other users on the same machine.

### One stored secret shared by all accounts

Rejected. A per-account key limits the effect of a single missing or leaked key and keeps binding fingerprints independent.

### Automatic rebind when identity changes

Rejected. A provider account change is not consent to attach the previous local alias and history to a different subscription. The user must confirm explicitly.

## Consequences

### Positive

- The first provider needs no BaboJUPulse-owned provider secret.
- Local account identity, provider identity, authorization context, and display label cannot silently collapse into one value.
- A changed or missing binding fails closed instead of showing another account's quota.
- Deletion has a clear local record and credential cleanup path.
- Future owned-secret work has a recorded storage boundary without an unused implementation.

### Negative

- Binding depends on provider identity fields being present and stable; an ambiguous provider response blocks the account.
- The user must re-confirm after a corrupt or missing local key.
- Same-user malware and administrators remain outside the protection boundary.
- The local configuration and Credential Manager entry are Windows-specific.

### Risks and limits

- A provider can change or omit identity fields in a future version; the adapter must fail closed rather than guess.
- A copied local profile can carry the configuration and credential entry to another machine in ways the application cannot prevent.
- The selected executable path is trusted user input. The application validates it but does not sign or attest the executable.
- A local user can run the CLI outside BaboJUPulse; local binding does not prevent that.

### Follow-up

- Verify one authorized Windows-native binding and read before claiming live coverage.
- Record a separate decision and threat model for a future provider that needs a user-supplied key.
- Revisit provider-side revocation guidance when a key-owning provider is implemented.

## References

- [Issue #31 research handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/31#issuecomment-7273434761).
- Microsoft: [Handling Passwords](https://learn.microsoft.com/en-us/windows/win32/secbp/handling-passwords).
- Microsoft: [`CryptProtectData`](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata).
- Microsoft: [`CredWrite`](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-credwritew), [`CredRead`](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-credreadw), and [`CredDelete`](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-creddeletew).
- [ADR-0006](0006-provider-quota-sources.md), [GLOSSARY](../../GLOSSARY.md), and [Architecture](../architecture/architecture.md).
