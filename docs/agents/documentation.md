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
│ CONTRIBUTING.md                    outside contributors: from reporting a problem to a merged pull request, with setup and build
│ docs/agents/*.md                   agents and maintainers, for one kind of task: one procedure or rule set per file
│ SECURITY.md                        people who found a vulnerability: where to report it, and which versions get fixes
│ tests/<suite>/README.md            developers: what one test suite checks and what it cannot see
│ CODING_STANDARDS.md                contributors: C#, WPF, Windows and repository rules
│ docs/validation/*.md               anyone checking a change on Windows: the manual checks of one area
│ docs/product-scope.md              maintainers: intended capabilities and limits
│ docs/architecture/architecture.md  anyone learning the system: its modules and which ones connect
│ docs/architecture/<module>.md      the same readers: one module, as seen from outside it
│ docs/accounts.md                   product users: what every account has in common
│ docs/<topic>.md                    product users: one provider or task in detail
│ docs/adr/                          anyone reopening a decision: what was decided and why
▼ GLOSSARY.md                        anyone naming a concept: each term, its meaning, and the synonyms to avoid
```

Link only to a document on a lower line, so that links never form a cycle. When the fact belongs to a higher line, leave it out. If the reader could miss it, link it from the document that sends them here. A name in backticks is not a link.

When no document owns a topic, add `docs/<topic>.md` and link it from the document that should send readers there. When a topic is gone, delete its document and the links to it.

## How to write it

- **One topic per document.** Move anything else to the document that owns it.
- **Once.** State each fact only in its owner. A higher document that needs it links to it.
- **Integrate, don't append.** Rewrite the part that is now wrong.
- **Principles, not examples.** State the rule and the action it requires.
- **In English, for a reader who has only this repository and no earlier context.** Include what they need to act correctly. Cut a sentence when they would do the same without it.
- **As a script when a machine can do it.** Put repeatable steps and checkable rules in `scripts/`. The owner document states the purpose or the rule in one line, with the command.
- **As an ASCII graph** for structure, order, and flow, in a `text` code block, instead of prose.

## Rules for one document

**AGENTS.md**: write it with the writing-for-agents skill when available. Every line costs context on every task. Add a rule only when agents have made the same mistake twice. Before editing, read the guides from [Anthropic](https://code.claude.com/docs/en/memory) and [OpenAI](https://learn.chatgpt.com/docs/agent-configuration/agents-md).

**docs/agents/**: write these with the writing-for-agents skill when available. `docs/agents/CODING_STANDARDS.md` holds only principles that code design, lint, and typecheck cannot enforce. A specific banned pattern goes to the linter, after the approval that `quality-gates.md` describes. The common workflow comes from [BaboJUGitInit at cbd4a09](https://github.com/babo-jeonguk/BaboJUGitInit/tree/cbd4a09a80fd2d448aaec667f7b368a396f0fc01/templates/%7B%7Bcommon%7D%7D).

**docs/architecture/architecture.md**: one table row per module, `| [Module](module.md) | What it is responsible for, in one sentence |`, and one ASCII graph with an unlabelled arrow from sender to receiver. The sender's document says what it sends:

```markdown
# Module

## Features

- What the module can do.

## Relationships

- **Receiving module**: what this module sends to it.
```

Name the ADRs behind a module in one line after its features.

**docs/product-scope.md, docs/validation/**: distinguish product intent from implemented behavior. Verify a support claim against the code and evidence, especially on Windows.

**docs/adr/, GLOSSARY.md**: `domain.md` owns the conditions for adding an entry. Record a superseding decision in a new ADR.

## Done

The documentation checks in `verification.md` pass, and a search of the documents for each name or behavior you changed finds no statement that is now wrong. ADRs are history and keep their original text, except a link to a document that moved. Record in the pull request what you inspected, updated, left unchanged and still need to resolve.
