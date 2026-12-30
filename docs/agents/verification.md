# Verification

What a change needs before it can merge, and how to check it. `quality-gates.md` owns the approval for changing or bypassing a check.

## What each change needs

- **Product behavior:** deterministic tests. Reproduce a bug with a failing regression test before fixing it. Exercise failure and missing capability paths without real accounts or hardware.
- **Windows integration:** the matching [manual checks](#windows-checks). A build or synthetic test cannot establish native behavior. Mark anything not exercised on Windows unverified.
- **Documentation:** both [documentation checks](#single-checks).
- **Workflow scripts:** test coverage for the change, ShellCheck and the synthetic tests, through `scripts/workflow/validate.sh targeted --workflow`.
- **Dependencies:** the [dependency rules](../../CODING_STANDARDS.md#dependencies), restore and audit. Change the SDK version in `global.json` in its own pull request.
- **Analyzers and gates:** stop for approval, as `quality-gates.md` describes.

## Local validation

Run focused tests while working. Before the review, every push and every local handoff, commit and pass this command without options from the clean worktree:

```bash
scripts/workflow/validate.sh changed
```

It selects the gates from the changed paths. A mixed change runs the union.

| Changed paths | Local gates | Left to CI |
| --- | --- | --- |
| C#, XAML, and other application sources | restore, format, build, Core tests, Architecture tests without `DocumentationValidationTests` | Antigravity native tests, `DocumentationValidationTests` |
| Build, analyzer, dependency, or CI configuration | restore, format, build, repository-policy tests without `DocumentationValidationTests` | Core tests, the other Architecture tests, and the gates above |
| Documentation, issue forms, and the documentation or public-content scripts | documentation checks | every .NET gate |
| Workflow scripts and their tests | ShellCheck, workflow-script tests | every .NET gate |
| Any path that no rule recognizes, such as `config.nsdepcop` | all of the local gates above | Antigravity native tests, `DocumentationValidationTests` |

Public-content checks always run, because a push publishes the content.

- The selection follows path patterns, not dependencies. Add an affected check when you know of one.
- Record the commit, the selected gates and `deferred_to_ci`. A deferred gate has not run; do not report it as passed.
- Do not edit the worktree during the run. Exit status 3 means that it changed and the evidence is invalid: report the change, verify the state and repeat the check.
- `--dry-run` prints the plan. A run with `--base <ref>` looks at another range and is not evidence for a push.
- When a gate fails, fix the cause and rerun. Do not suppress the diagnostic or narrow the gate independently. A missing tool is a failure, not a skipped check.

`scripts/workflow/validate.sh --help` lists the other modes. A full local run is optional and never replaces CI. [ADR-0019](../adr/0019-change-scoped-local-validation.md) and [ADR-0031](../adr/0031-review-before-pull-request.md) record the reasons.

## Single checks

The .NET gates:

```powershell
dotnet restore BaboJUPulse.slnx
dotnet format BaboJUPulse.slnx --verify-no-changes --no-restore
dotnet build BaboJUPulse.slnx -c Release --no-restore -warnaserror
dotnet test BaboJUPulse.slnx -c Release --no-build
```

Format only the files you changed and inspect the diff.

| Test suite | Coverage |
| --- | --- |
| [Core](../../tests/BaboJUPulse.Core.Tests/) | Portable behavior with deterministic clocks, controlled child processes and synthetic inputs |
| [Architecture](../../tests/BaboJUPulse.ArchitectureTests/README.md) | Source boundaries, analyzer configuration, repository policy and documentation. Run the full suite for compiled dependencies; the policy tests do not cover them |
| [Antigravity native](../../tests/BaboJUPulse.Antigravity.NativeTests/) | Windows process behavior with a controlled child |

One test class, and the repository-policy tests:

```powershell
dotnet test tests/BaboJUPulse.ArchitectureTests -c Release --filter FullyQualifiedName~ProjectPolicyTests
dotnet test tests/BaboJUPulse.ArchitectureTests -c Release --no-build --filter "Category=RepositoryPolicy" -- RunConfiguration.TreatNoTestsAsError=true
```

Documentation, public content and workflow scripts, each with its synthetic tests:

```bash
bash scripts/test-check-documentation.sh
bash scripts/check-documentation.sh
bash scripts/test-public-content.sh
bash scripts/check-public-content.sh --tracked
bash scripts/check-workflow-shell.sh
bash scripts/test-workflow.sh
```

## Windows checks

Select the relevant checklists. Record each observed result and each unverified case.

- [Tray, metrics, startup and notifications](../validation/windows.md)
- [Settings and accessibility](../validation/settings.md)
- [Account enrollment and consent](../validation/enrollment.md)
- [Live provider checks and authorization](../validation/providers.md)

## CI

CI runs every gate on every pull request. Its result on the final head is the merge evidence, also after a documentation-only commit. `quality-gates.md` names the checks that a merge needs.

| Check | Runs | When |
| --- | --- | --- |
| `build` | `checks` and `test` on Windows: restore, format, build, all tests, repository policy, public content | Pull requests and pushes to `main` |
| `documentation` | Documentation, public content and workflow scripts | Pull requests and pushes to `main` |
| `pr-text` | Public content of the title and body | Pull requests, again after each edit of the text |
| CodeQL | C# security analysis, advisory | Pull requests, pushes to `main`, and weekly |
| Dependency review | Vulnerabilities and licenses of new dependencies, advisory | Pull requests |

[ADR-0022](../adr/0022-parallel-ci-jobs-and-separate-text-check.md) records why `build` has two jobs and the text has its own check.

## What the checks do not see

| Area | Automated now | Remaining manual or deferred |
| --- | --- | --- |
| Formatting, style, naming | `dotnet format` and IDE analyzers | Judgment about whether a name or layout is clear |
| Nullability and type safety | Compiler nullable analysis and the prohibition on null-forgiving operators | Avoiding `dynamic`, reflection, and dishonest annotations |
| Blocking waits and selected unsafe APIs | `BannedApiAnalyzers` with `BannedSymbols.txt` | Synchronous I/O that is not in the banned list |
| Async correctness | `CA1849`, `CA2012`, `CA2016`, banned blocking waits | `async void`, fire-and-forget, and ownership of background work |
| Resource ownership | `CA1001`, `CA1063`, `CA1816`, `CA2000`, `CA2213` | Event unsubscription and native handle lifetime |
| Exception handling | `CA1031`, `CA2201` | Error-message quality and the correct boundary for a failure |
| Complexity and coupling | `CA1502` and configured `CA1506` thresholds | God classes, method length, and whether an abstraction earns its keep |
| Architecture boundaries and cycles | NsDepCop for references between folders of Core and of the app, under [ADR-0028](../adr/0028-folder-dependencies.md); ArchUnitNET tests for Windows-free Core, namespace cycles, and provider boundaries; `TrayFolderTests` for the XAML of `Tray`; compiler rejects project-reference cycles | Directions in other XAML files; dependencies through reflection or text |
| Duplication | None | Review; introduce a focused analyzer only after a recurring failure |
| Workflow shell correctness | ShellCheck with source following and SC2312 masked-status checks; SC2310 evaluated but not enabled | Whether a script's external command contract and filesystem assumptions are correct |
| Security | CodeQL, NuGet audit, dependency review, secret scanning, banned TLS/process APIs | Threat modeling, credential handling, and data-flow review |

The table records coverage, not permission to ignore a manual rule.

- **Documentation:** the checker covers relative links, heading fragments, ignored and local targets, table shape, fence closure and public content. It does not follow external links, render Mermaid or lint Markdown style. External sites fail for unrelated reasons, and the tools for the other two need Node.js or a browser. Reconsider a linter only when a concrete class of defects justifies the dependency. It does not resolve reference-style links, so prefer inline links or verify the others by hand. It skips blocks indented by four spaces and can misread blocks indented by tabs, so check those by hand too.
- **ShellCheck:** it covers `scripts/workflow/*.sh` and `scripts/test-workflow.sh` only. SC2310 stays off, because conditions call the helpers and the helpers return explicit statuses.
- **Folder references:** `DisableNsDepCop` switches the tool off on one machine; CI does not set it. The build does not read links in documentation comments; the format gate does.
- **Comments and nullability:** the comment check does not read inactive preprocessor branches, scripts or project files, and cannot tell whether a comment is needed. The null-forgiving check does not prove that other annotations are honest.

**Done when:** the required local checks pass on the handed-off commit, and unavailable checks are reported. Before a merge, the entry criteria in `workflow-pull-request.md` also hold.
