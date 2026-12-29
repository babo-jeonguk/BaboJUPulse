# ADR-0028: Folders depend one way

- **Status:** Accepted
- **Date:** 2026-12-29
- **Deciders:** Maintainer
- **Related:** [Issue #186](https://github.com/babo-jeonguk/BaboJUPulse/issues/186), [Issue #167](https://github.com/babo-jeonguk/BaboJUPulse/issues/167), [ADR-0002](0002-static-analysis-and-architecture-enforcement.md)

## Context

The folders of `BaboJUPulse.Core` and `BaboJUPulse` group files by feature. [Issue #167](https://github.com/babo-jeonguk/BaboJUPulse/issues/167) gave each folder a level and removed the references that did not fit. Almost nothing kept this state. The cycle test reads only Core and accepts a use in one direction. `TrayFolderTests` covers only the folders of `Tray`. A new use of a sibling folder passed every gate.

## Decision

### The rule

1. Sibling folders never use each other, in either direction.
2. The only exception is a shared folder, one for each level, whose name starts with `Shared`. Its siblings may use it, and it uses none of them. Inside a shared folder the same rule applies again.
3. A parent folder assembles its children and may use them. A child does not use its parent.
4. What one folder uses lives in that folder. What two or more use goes to the shared folder.

The rule applies inside `BaboJUPulse.Core` and inside `BaboJUPulse`. The root folder of a project is the parent of all its folders. References between assemblies stay as they are: the app may use everything in Core.

An exception needs the maintainer and a change of this ADR.

### The tool

[NsDepCop](https://github.com/realvizu/NsDepCop) 3.4.0 checks the rule during the build of both projects. It is an analyzer inside the C# compiler. Its finding is a warning, and warnings are errors in this repository.

- `config.nsdepcop` beside each project file lists what is allowed: `System` and `Microsoft`, in the app also `BaboJUPulse.Core`, and one rule for each shared folder. The option `ParentCanDependOnChildImplicitly` allows a parent to use what lies below it. Everything else is forbidden, so a new folder is restricted without a new rule.
- The rule of a shared folder allows its use by the parent and by everything else below that parent.
- The license is GPL-2.0-only. The package contains the analyzers and their build files, and no library for the app. Both projects reference it with `PrivateAssets` set to `all`, and the published app contains no file of it. It is a build tool and is not distributed.

### The tests

- `FolderRuleTests` derives the expected rules from the tracked folders and compares them with each configuration as a whole. It fails for a missing or additional rule, for any other option, for a second shared folder on one level, and for another `*.nsdepcop` file. It also fails for a folder that would get the namespace of another one: a folder with a dot in its name, or a folder `Core` directly in the app, whose namespace every folder of the app may use. Each project must reference the package directly in an `ItemGroup` of the project, without a condition.
- `FolderNamespaceTests` requires that a C# file declares everything directly in one namespace, that of its folder. A file that declares nothing, such as `AssemblyInfo.cs`, needs no namespace. The test rejects every `#if`, because the compiler could then see another namespace than the test.

These tests stay, because they see what the tool does not:

- `DependencyBoundaryTests` keeps Windows UI and interop out of Core. The configuration allows all of `System`, which includes them. Its rules for cycles and for the provider adapters read the compiled assembly and do not depend on the configuration.
- `TrayFolderTests` also reads the XAML files of `Tray`.
- `XamlResourcePathTests` checks that each resource path names a tracked file.

## Consequences

### Positive

- A forbidden reference fails the build in both projects, also when it is only a constant, which the compiler copies into the using code.
- The place of a file shows who may use it.
- The configuration cannot allow more than the rule without a failing test.

### Negative and accepted risks

- NsDepCop does not read XAML. For the four folders directly below `Tray`, `TrayFolderTests` does. No check covers the direction of a use in other XAML files.
- It compares namespaces and not folders. `FolderNamespaceTests` closes this gap, together with the check of folder names in `FolderRuleTests`. The sources of both projects therefore cannot use `#if`.
- It does not see a dependency through reflection or through text, such as a type name or a resource path in a string.
- The normal build does not read links in documentation comments, because the projects generate no documentation file. `dotnet format` and editors do read them. A link to a forbidden folder therefore passes the build and fails the format gate.
- The environment variable `DisableNsDepCop`, set to `true` or `1`, switches the tool off for that machine, and the build then passes without a warning. CI does not set it, so a pull request is still checked.
- NsDepCop stops at a maximum number of findings, by default 100, and reports `NSDEPCOP02`. The build still fails, but the list can be incomplete.
- The time limit for one pattern is 100 ms, with a second attempt of 1 second. After that the tool reports `NSDEPCOP08`, so an overloaded computer can fail a correct build. A new run is then enough.
- The build and the format gate take longer, by about a tenth. In three builds of both projects on Linux with eight processors, the compiler reported 10 to 15 percent of its analyzer time for NsDepCop (`-p:ReportAnalyzer=true`). Three runs before and three after, in turns, used on average 6 percent more processor time for the build and 12 percent more for `dotnet format`. Other work ran on the computer and single runs overlapped, so these numbers are only an estimate.
- A new shared folder needs one new rule in the configuration. `FolderRuleTests` prints the missing rule.
- It is one more analyzer to keep compatible with new SDKs, and one author wrote most of it.

## Alternatives considered

- **ArchUnitNET for all folders.** The repository already uses it. Rejected because it reads compiled code. It does not see a use of a constant, it reports only in the tests, and the tests load only Core, because the app targets Windows and the suite also runs on Linux.
- **BannedApiAnalyzers.** The repository already uses it. Rejected because a banned symbol applies to the whole project. It has no rule that depends on the folder of the using code.
- **An own Roslyn analyzer.** Rejected because it is more code to write, test, and maintain for something that an existing tool does.
- **One assembly for each folder.** The compiler would enforce the direction. Rejected because it needs many projects and makes internal types public or visible to other assemblies.
- **Permitted one-way references between siblings.** This needs fewer shared folders. The maintainer rejected it: sibling folders never use each other.
