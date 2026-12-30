# Accounts

## Features

[AccountManager](../../src/BaboJUPulse.Core/SharedDomain/Accounts/) owns one runtime per QuotaAccountId. A display alias, list position or executable path never identifies an account. The per-user owner lives until runtimes and the store finish.

## Persistence

Reserve capacity before provider work. Under the write lease, recheck the expected binding and provider reservation before replacing the collection with a validated temporary file. Preserve other accounts. Disabled and cleanup-incomplete records still reserve their slots.

The version-3 envelope holds individual account records. Corrupt input, duplicate account IDs and conflicting capture generations require [read-only recovery](../account-recovery.md). Preserve the original file and block activation and mutation. Retain cleanup targets across restart until removal succeeds.

## Refresh

[Quota coordination](../../src/BaboJUPulse.Core/SharedDomain/SharedInputs/Quotas/) admits one read per account. Automatic sources use jitter, bounded backoff and provider retry hints. Authentication, unsupported and identity failures suspend polling. Manual-only sources require explicit admission.

```text
admit -> read -> check current generation -> publish observation or failure
                      +-- retired --------> discard result and finish cleanup
```

Retiring a runtime closes publication immediately. If an old read is still active after the bounded wait, defer replacement activation. Sibling accounts and metric sampling continue independently.

See [credential ownership](../adr/0007-account-identity-and-credential-ownership.md) and [concurrent accounts](../adr/0011-concurrent-provider-accounts.md).

## Relationships

- **[Provider adapters](providers.md)** — Passes opaque enrollment settings and account-scoped read requests through the composition contract. Checks the result against the owning generation.
