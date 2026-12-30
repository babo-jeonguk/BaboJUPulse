# Documentation

Where to write something down, and how to write it.

## Where it goes

```text
What do you have to write down?
├─ how a piece of code works, or a setting ──> the code or config itself
├─ a plan or unfinished work ────────────────> an issue
├─ what one change did ──────────────────────> its commit and pull request
└─ anything else ────────────────────────────> the document below that owns it
```

Each line names a document, its reader, and what it owns.

```text
│ README.md                          product users: what the product does today, how to install and use it
│ CLAUDE.md                          Claude Code: the import of AGENTS.md, nothing else
│ AGENTS.md                          agents, every session: what every task needs, and when to read the rest
│ CONTRIBUTING.md                    outside contributors: from reporting a problem to a merged pull request
│ docs/agents/*.md                   agents and maintainers, for one kind of task: one procedure or rule set per file
│ SECURITY.md                        people who found a vulnerability: where to report it, and which versions get fixes
│ CODING_STANDARDS.md               contributors: C#, WPF, Windows and repository rules
│ docs/development.md               developers: setup, commands, tests and Windows verification
│ docs/product-scope.md             maintainers: intended capabilities and limits
│ docs/architecture.md              developers: module responsibilities and dependencies
│ docs/adr/                         anyone revisiting a decision: what was decided and why
▼ GLOSSARY.md                       anyone naming a concept: canonical terms and unresolved relationships
```

Link to the owner of a fact. Keep the routing in AGENTS.md and the index in docs/README.md current.

When no document owns a topic, add `docs/<topic>.md` and link it from the document that should send readers there. When a topic is gone, delete its document and the links to it.

## How to write it

- **One topic per document.** Move anything else to the document that owns it.
- **Once.** State each fact only in its owner. A higher document that needs it links to it.
- **Integrate, don't append.** Rewrite the part that is now wrong.
- **Principles, not examples.** State the rule and the action it requires.
- **In English, for a reader who has only this repository and no earlier context.** Include what they need to act correctly. Cut a sentence when they would do the same without it.
- **As a script when a machine can do it.** Put repeatable steps and checkable rules in `scripts/`. The owner document states the purpose or the rule in one line, with the command.
- **As an ASCII graph** for structure, order, and flow, in a `text` code block, instead of prose.

## Pulse conventions

- Keep [AGENTS.md](../../AGENTS.md) short. Route each action to one procedure. Use the writing-for-agents skill when available.
- Put common design and review principles in [shared coding standards](CODING_STANDARDS.md). Changes to enforced rules follow the [approval policy](quality-gates.md#suppression-policy).
- Use [domain guidance](domain.md) for glossary entries and ADRs. Preserve historical ADRs and record a superseding decision separately.
- Distinguish product intent from implemented behavior. Verify support claims against the code and evidence, especially on Windows.

## Done

Run both [documentation checks](../development.md#documentation-validation). Search for old names, paths and behavior across tracked files and inspect the affected documents against the diff. Record what you inspected, updated, left unchanged and still need to resolve in the PR.
