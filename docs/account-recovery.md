# Account collection recovery

This guide covers **Read-Only Recovery** for the local **Account Collection**. It is intentionally non-destructive: BaboJUPulse never guesses which record owns a protected credential or passive capture generation.

## What the state means

BaboJUPulse reports that the saved account collection needs recovery when the file cannot be read safely. Examples include:

- invalid JSON, an unsupported envelope version, or duplicate JSON properties;
- an invalid or unreadable account record;
- two records with the same local **QuotaAccountId**;
- two Claude Code or Antigravity records for the same **Provider**;
- two records that name the same provider-local **Capture Generation**; or
- more than 32 configured or recoverable records.

In this state BaboJUPulse does not start a provider read, delete a credential or capture target, rewrite the file, or accept a new enrollment. System metrics continue to work.

## Exclusive use

Only one BaboJUPulse process can own the current user's account collection at a time. If a second process starts, it reports that the collection is already owned and does not read, activate, or change any Account. Close the other process and try again. A leftover `accounts.json.owner` file is not a lock; the operating system releases ownership when the process ends, including after a crash.

## Recovery steps

1. Exit every BaboJUPulse process from the **Tray Icon** menu. Do not edit the file while the application is running.
2. Make a copy of the account collection file before changing anything. The file is `accounts.json` under the current user's local application data directory for BaboJUPulse. Do not publish or share that file; it contains opaque account and provider routing metadata even though it does not contain raw credentials.
3. Review the copy for the problem described by the application. Keep every record you still need and preserve its `accountId`, binding fields, provider settings, protected-secret reference, pending cleanup targets, and capture generation.
4. Correct or remove only the offending record. Do not merge records, invent a missing binding, or copy protected references from another account. If you cannot identify the offending record safely, preserve the file and ask the maintainer for recovery guidance instead of guessing.
5. Restart BaboJUPulse and confirm that each intended account appears with its own status.

If a record was intentionally discarded, protected entries that it named may remain in Windows Credential Manager. Remove only entries you can attribute to that discarded account; BaboJUPulse does not scan or delete unrelated entries.

## Downgrading after multiple Accounts

A build before [ADR-0012](adr/0012-staged-same-provider-accounts.md) reads a collection with repeated Codex or OpenCode Go records, or more than four configured Accounts, as **Read-Only Recovery**. Reverting the application is therefore not a transparent downgrade, even though the version-3 envelope is unchanged.

Before downgrading, use the current build to remove Accounts you do not need and keep a copy of the collection. If a downgraded build already reports Read-Only Recovery, follow the recovery steps above on a copy; do not assume that reinstalling the newer build restores deleted protected entries.

## What not to do

- Do not delete an unnamed capture generation or credential target to make the warning disappear.
- Do not hand-edit a record to point at another account's binding or capture state.
- Do not infer that a provider subscription, workspace, or passive capture context is the same because two records share a path, alias, email marker, or key reference.
- Do not use recovery to bypass the Codex home collision check or the single-account limit for Claude Code and Antigravity.
- Do not assume that two Codex homes or two OpenCode Go keys prove distinct subscriptions. Each remains a separate local Account binding.

## Related limits

The collection schema supports repeated Provider identifiers. The Codex and OpenCode Go multi-account policy, the Claude Code and Antigravity single-account rule, the Codex home collision check, and the 32-record total are stage policy, not provider entitlements. Same-provider passive capture remains a later stage that must define independent forwarding contexts, attribution, and removal semantics.
