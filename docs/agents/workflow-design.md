# Agent Workflow: Design

Decide what to build and how, on evidence, before writing product code.

```text
requirements ──> questions ──┬─ an outside source can answer ─> research ───┐
     ▲                       ├─ only running it can answer ───> experiment ─┼──> design ──> decisions
     │                       └─ a product decision ───────────> maintainer ─┤
     └───────────────── an answer changes the requirements ─────────────────┘
```

## 1. Requirements

Read the request or the issue with comments, parent and blockers. For review findings, read the verdicts and evidence. For failed CI, start from the cause in its log. List what must change, what stays unchanged and every open question. Check [product scope](../product-scope.md), domain terms in `domain.md` and affected [architecture decisions](../adr/).

**Done when:** each requirement can be checked or waits on a listed question.

## 2. Evidence

- **Research** questions a primary source can answer. Use the research skill with the approved research profile. Check the source yourself and record its limits.
- **Experiment** when only running something can answer. State which result decides the question. Use the diagnosing-bugs or prototype skill and an approved worker for the smallest disposable experiment. Keep it isolated from product files and private account data. Inspect the output yourself.
- **Ask the maintainer** for product decisions, with options and costs. Continue independent work while waiting.

Revise requirements when evidence changes them. If the evidence defeats the purpose of the request, report it and stop. A successful build alone cannot establish Windows behavior or support for a particular sensor, GPU or provider.

**Done when:** every question has an answer with its source or result.

## 3. Design

For unresolved design choices, request a design through BaboJUBus with the approved `architecture-designer` profile. Send requirements, evidence, affected code, the codebase-design skill and both the shared rules in `docs/agents/CODING_STANDARDS.md` and the [Pulse rules](../../CODING_STANDARDS.md). Check the proposal against these inputs and return gaps for correction.

Settle the modules, interfaces, test boundaries, verification for each requirement and exclusions. Keep one design with its reasons and evidence in the `design` folder of `.scratch/`. Transfer durable decisions to the issue or an ADR under `domain.md`. Obtain maintainer approval for effects a revert cannot undo.

**Done when:** someone with the request or issue, repository and design can implement without asking another design question.
