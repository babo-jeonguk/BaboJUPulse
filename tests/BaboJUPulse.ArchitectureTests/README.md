# Architecture tests

This project protects **repository policy invariants**:

- The app targets Windows/WPF and has no startup window.
- Quality-gate settings in `Directory.Build.props` remain enabled.
- Handwritten source contains no unapproved suppressions or generated-code markers.
- Project and nested analyzer configuration cannot silently disable analysis.
- Banned symbols remain active and coupling thresholds remain strict.
- The CI workflow keeps the required, unconditional Windows gates and no-test runs fail.
- Documentation validation (relative links, heading fragments, Git-ignored and local-only targets, table shape, fence closure, and public-content policy) runs through the shared checker.
- `.scratch/` remains ignored.
- The pure Core assembly does not depend on Windows UI or interop, and its namespaces are free of cycles.

The walking skeleton introduced a second production assembly, which triggers [ADR-0002](../../docs/adr/0002-static-analysis-and-architecture-enforcement.md)'s [ArchUnitNET](https://github.com/TNG/ArchUnitNET) dependency tests. `DependencyBoundaryTests` verifies the inward dependency direction for the Core assembly. Windows hosts and native adapters remain in the app assembly; they are not loaded by these tests because the suite runs on Linux and Windows CI.
