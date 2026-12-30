# Architecture tests

Run the [repository-policy subset](../../docs/development.md#tests) to check source and configuration rules. Run the full suite for compiled dependencies. See [quality gates](../../docs/agents/quality-gates.md#automated-integrity-checks) for the enforced policies.

## What the tests can see

- [DependencyBoundaryTests](DependencyBoundaryTests.cs) inspects the compiled Core assembly with ArchUnitNET. It checks cycles, provider isolation and references to prohibited Windows UI and interop namespaces visible to the analyzer. It does not load the WPF app or establish that every Core path runs on every platform. See the [boundary rules](../../CODING_STANDARDS.md#architecture-and-separation-of-concerns).
- Folder and namespace tests compare tracked paths with the compiler rules. XAML checks cover references outside the C# dependency graph. [ADR-0028](../../docs/adr/0028-folder-dependencies.md) explains why these checks complement NsDepCop.
- The documentation test invokes the [shared checker](../../docs/development.md#documentation-validation). Run it directly when editing Markdown.
