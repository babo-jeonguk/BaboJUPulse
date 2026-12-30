# ADR-0027: One description for each provider

- **Status:** Accepted
- **Date:** 2026-12-27
- **Deciders:** Maintainer
- **Related:** [Issue #154](https://github.com/babo-jeonguk/BaboJUPulse/issues/154), [Issue #149](https://github.com/babo-jeonguk/BaboJUPulse/issues/149), [ADR-0002](0002-static-analysis-and-architecture-enforcement.md), [ADR-0011](0011-concurrent-provider-accounts.md)

## Context

[Architecture](../architecture/architecture.md) says that adding another provider must not require edits to the shared account and presentation modules. The provider compositions follow this. The facts about a provider do not: its names, whether it allows several Accounts, whether Rebind can confirm the same account, its Add account text, its failure sentences, and the Quota Windows of its row. Nine files outside the provider folders decide them by comparing the provider identifier with a text literal. The dependency tests do not see a text comparison.

The popup view model is created before the account manager, and the account manager owns the provider compositions. The view model needs the names and the row rules.

## Decision

- `ProviderDescription` in `BaboJUPulse.Core.Quotas` is an immutable type that holds these facts. It contains data only. It depends on no provider adapter and no WPF type; an icon is a resource key.
- Each provider folder defines its own description, next to its composition.
- The application entry point lists the four descriptions once, in the order of the Add account window, and builds a `ProviderCatalog` from them. It passes the catalog through constructors and parameters. There is no static lookup.
- The catalog answers for an unknown provider too: the identifier is the name, one Account is allowed, and Rebind is not offered.
- The WPF project keeps one explicit mapping from a provider to its editor, because an editor is a WPF type.
- A repository-policy test fails when shared code contains a provider identifier literal.

No behavior, visible text, or stored format changes.

## Consequences

### Positive

- A fact about a provider is stated and changed in that provider's folder.
- Another provider needs its folder, one entry in the description list, one composition, and one editor. The shared modules stay as they are.
- The policy test closes the gap that the dependency tests leave open.

### Negative and accepted risks

- The store, the enrollment reservations, the notification messages, and the view models take one more argument. Many tests create these types and must pass a catalog.
- The entry point has two lists, one of descriptions and one of compositions. A provider that is only in the first list shows "Provider unavailable", which is the existing behavior.
- A provider folder contains sentences for the user. They describe what that provider runs, reads, and stores, so they change together with it.

## Alternatives considered

- **One static table in shared code.** The smallest change, because nothing needs a new argument. Rejected because the facts stay outside the provider folders, every new provider edits the shared table, and the coding standards do not allow global state in place of a dependency.
- **A description property on `IQuotaProviderComposition`.** One list instead of two. Rejected because the view model exists before the compositions, and because names and sentences would then require the objects that start processes and read keys.
- **One optional interface for each fact on the composition.** Rejected because these are constant facts, not behavior that a provider performs.
- **Named constants instead of literals.** Rejected because the decisions would stay in the same nine files.
