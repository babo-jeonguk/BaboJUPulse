# Architecture tests

What these tests check in the source, the configuration and the compiled Core assembly.

## What the tests can see

- [DependencyBoundaryTests](DependencyBoundaryTests.cs) inspects the compiled Core assembly with ArchUnitNET. It checks cycles, provider isolation and references to prohibited Windows UI and interop namespaces visible to the analyzer. It does not load the WPF app or establish that every Core path runs on every platform. See the [boundary rules](../../CODING_STANDARDS.md#architecture-and-separation-of-concerns).
- Folder and namespace tests compare tracked paths with the compiler rules. XAML checks cover references outside the C# dependency graph. [ADR-0028](../../docs/adr/0028-folder-dependencies.md) explains why these checks complement NsDepCop.

## What the policy tests reject

CI also runs these tests as a separate step with `Category=RepositoryPolicy`. A run without a matching test is an error, so removing the tests cannot turn the gate into a silent pass. They cover active configuration, not merely text presence.

| Check | Detects |
| --- | --- |
| Source policy | `#pragma warning disable`, `#nullable disable`, `SuppressMessage`, and `UnconditionalSuppressMessage` in tracked handwritten `.cs` files; tracked generated-file suffixes and `GeneratedCode` markers are rejected |
| Comment policy | In tracked `.cs` files, a run of comments with more than three lines, where a long line counts once per 120 characters and a line of only XML documentation tags counts as zero; an issue or PR number, a review round, or a link to an issue or PR of this repository in a comment. `owner/repo#1` of another repository is allowed |
| Null-forgiving policy | Every postfix `!` null-forgiving operator in tracked handwritten C#, including inactive preprocessor branches; a comment is not an exception |
| Project policy | `NoWarn`, `WarningsNotAsErrors`, false `TreatWarningsAsErrors`/`EnableNETAnalyzers`/`RunAnalyzers*`/`CodeAnalysisTreatWarningsAsErrors`/`EnableDefaultCompileItems`, lowered `AnalysisLevel`, `AnalysisMode=None/Minimum`, disabled nullable, `Compile Remove`, `AutoGen` source exclusion, or `DefaultItemExcludes` for C# |
| Nested configuration | Nested `.editorconfig`, `.globalconfig`, `Directory.Build.props`, or `Directory.Build.targets` overrides |
| Folder rules | A `config.nsdepcop` that differs from the tracked shared folders in any rule or option, a second shared folder on one level, one of the two projects without a direct, unconditional reference to NsDepCop 3.4.0, another `*.nsdepcop` file, a folder that would get the namespace of another folder or of Core, a C# file that does not declare everything directly in the one namespace of its folder, or an `#if` in the sources of the two projects |
| Banned symbols | Every active entry is required; removing or commenting out any entry fails the policy test |
| Coupling thresholds | `CA1506(Type) <= 40` and `CA1506(Method) <= 20` |
| CI policy | Mandatory steps exist, are unconditional, are not `continue-on-error`, and do not contain `\|\| true`, `\|\| exit 0`, `set +e`, or `exit 0`; required commands and the policy step are present; no-test runs fail; checkout uses full history; `build` always runs and requires every other job; PR edits rerun `pr-text` and not `build` |
| Documentation | Broken relative links and heading fragments, Git-ignored and local absolute targets, table columns, fenced-code closure, and public content, through `scripts/check-documentation.sh`. Run it directly when editing Markdown |
| Public content | Concrete local-only artifact references, local absolute paths, and obvious secrets. A failure prints only the rule, a safe file label and the line number. `docs/agents/public-content.md` lists what is allowed and the limits |

The null-forgiving policy test matches the Roslyn `SuppressNullableWarningExpression` syntax node. A self-written justification comment has no effect. Fix the invariant with explicit null checks, sound type modeling, or another non-suppressing implementation; a genuine exception is a maintainer-approved policy change, not an agent-authored annotation.
