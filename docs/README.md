# Documentation map

Each document has one authoritative responsibility.

| Document | Responsible for |
| --- | --- |
| [README](../README.md) | User-facing overview, requirements, and build entry point |
| [CONTRIBUTING](../CONTRIBUTING.md) | External contributor path, requirements, and review expectations |
| [AGENTS](../AGENTS.md) | Agent entry point: invariants and task routing |
| [GLOSSARY](../GLOSSARY.md) | Authoritative product-domain vocabulary |
| [Product scope](product-scope.md) | Intended capabilities, constraints, and non-goals |
| [Architecture](architecture.md) | Module responsibilities, runtime relationships and source boundaries |
| [Development](development.md) | Setup, build/run, test execution, documentation validation commands, and troubleshooting |
| [Claude Code limits](claude-code.md) | Adding an account, what a read does, failures, and accounts from an earlier version |
| [Antigravity manual refresh](antigravity-manual-refresh.md) | New-enrollment manual CLI selection, single-action refresh, child-only CLI update suppression, executable check, bounded process contract, states, and rollback |
| [Antigravity status line](antigravity-statusline.md) | Legacy passive forwarding-helper installation, email confirmation, coexistence, freshness wording, and removal |
| [Coding standards](../CODING_STANDARDS.md) | Acceptable code, architectural constraints, and prohibited practices |
| [Agent operations](agents/README.md) | Map of agent operating procedures |
| [Domain guidance](agents/domain.md) | Discovering, using, and maintaining the product vocabulary |
| [Design](agents/workflow-design.md) | Requirements, research, experiments and decisions |
| [Implementation](agents/workflow-implementation.md) | Branches, worktrees, test-first slices and local handoff |
| [Review](agents/workflow-review.md) and [report](agents/templates/review-report.md) | Independent findings, verdicts and re-review |
| [Pull request](agents/workflow-pull-request.md) | Draft, CI, approval, merge and cleanup |
| [Issue tracker](agents/issue-tracker.md), [triage](agents/triage.md) and [labels](agents/triage-labels.md) | Issue operations, readiness and disposition |
| [Public content](agents/public-content.md) | Publication, commits, branches and repository settings |
| [Documentation](agents/documentation.md) | Document ownership and writing conventions |
| [Shared coding standards](agents/CODING_STANDARDS.md) | Design and review principles |
| [Verification](agents/verification.md) | Checks for each change |
| [Quality gates](agents/quality-gates.md) | Verification, documentation validation, analyzer enforcement, suppressions, and limitations |
| [ADRs](adr/) | Accepted decisions and their rationale |
| [Security](../SECURITY.md) | Vulnerability reporting and secret handling |

## Reading rule

Start at [AGENTS.md](../AGENTS.md) and read only the routed document for the current task. `docs/agents/` holds operating procedures; `GLOSSARY.md` defines product terminology; `CODING_STANDARDS.md` defines acceptable code; `docs/development.md` defines environment, commands, and workflow scripts; `docs/architecture.md` and the ADRs explain boundaries and decisions. External contributors start at [CONTRIBUTING.md](../CONTRIBUTING.md). Do not duplicate a rule across documents.
