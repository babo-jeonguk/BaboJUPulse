# Development

## Prerequisites

- Windows 10 version 2004 (build 19041) or later, or Windows 11.
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). The repository pins `10.0.404` in `global.json`; newer patches in the same feature band are accepted.
- Git for Windows, or Git in WSL.
- Bash 4 or newer for the documentation checker. Git for Windows and WSL provide Bash 5.
- [ShellCheck](https://github.com/koalaman/shellcheck) 0.11.0 for workflow-script validation; 0.9.0 or newer is accepted. The CI documentation job installs the pinned 0.11.0 release.
- Optional: Visual Studio 2022 17.14+ with the **.NET desktop development** workload, or JetBrains Rider.

Linux and WSL can compile the Windows-targeted projects because `EnableWindowsTargeting` is enabled. They cannot run the WPF executable. Runtime checks require Windows.

## First setup

Windows PowerShell:

```powershell
./scripts/setup-dev.ps1
```

WSL or Linux:

```bash
./scripts/setup-dev.sh
```

Both scripts set `core.hooksPath` to `.githooks` and restore the solution. The hook enforces the commit convention and checks commit messages for local-only references. It is a local convenience, not a server-side guarantee: a contributor who has not run setup, or who uses `--no-verify`, is not stopped by it.

## Build and run

```powershell
dotnet build BaboJUPulse.slnx -c Release
dotnet run --project src/BaboJUPulse -c Release
```

On Windows, find the [Tray Icon](../README.md) in the notification area or its overflow. Use **Exit** to end the process.

### Legacy Antigravity helper

The Antigravity forwarding helper is a separate silent console program. Publish it self-contained for Windows:

```powershell
dotnet publish src/BaboJUPulse.Antigravity.StatusLine/BaboJUPulse.Antigravity.StatusLine.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

See [installation and coexistence](antigravity-statusline.md).

## Quality gates

Before every push, run one command from the clean worktree in Git Bash, WSL, or another Bash environment:

```bash
scripts/workflow/validate.sh changed
```

It runs the gates that your changes need and names the ones it leaves to CI. The selection rules are in [Quality gates](agents/quality-gates.md#local-validation-before-a-push). CI runs every gate on every pull request. These are the individual .NET commands behind the gates:

```powershell
dotnet restore BaboJUPulse.slnx
dotnet format BaboJUPulse.slnx --verify-no-changes --no-restore
dotnet build BaboJUPulse.slnx -c Release --no-restore -warnaserror
dotnet test BaboJUPulse.slnx -c Release --no-build
```

Format only the files you changed and inspect the diff. See [quality gates](agents/quality-gates.md) for CI coverage and approval requirements.

## Workflow scripts

Use Bash and Git. GitHub operations also need `gh`. A missing prerequisite fails validation.

| Script | Use |
| --- | --- |
| `scripts/workflow/validate.sh changed` | Run the local gates that the changed paths need, name the gates left to CI, and record the verified commit. Required before every push. `--dry-run` prints the plan; `--base <ref>` compares with another base. |
| `scripts/workflow/validate.sh targeted` | Run selected gates for iteration, for example `--format --build --test`, `--docs`, `--policy`, or `--workflow`. Build prerequisites are added automatically. |
| `scripts/workflow/validate.sh full` | Optionally run restore, format, build, tests, repository-policy tests, documentation, public content, workflow ShellCheck, and workflow-script tests from a clean committed worktree. |
| `scripts/workflow/validate.sh docs` | Run documentation and public-content checks only. |
| `scripts/workflow/validate.sh range` | Verify and print a base-to-head review range, commit count, and diffstat. |
| `scripts/workflow/merge.sh inspect` | Read-only merge-readiness inspection against an explicit verified SHA. |
| `scripts/workflow/merge.sh execute` | Merge only after inspection passes, using the original verified SHA as `--match-head-commit`. It never deletes a branch. |

Run either script with `--help` for its options. Exit status 3 from validation means the worktree changed during the run. Verify the state and repeat the check.

Look at the plan first when you are unsure what a change selects:

```bash
scripts/workflow/validate.sh changed --dry-run
```

Run the scoped static check and the workflow-script tests directly:

```bash
bash scripts/check-workflow-shell.sh
bash scripts/test-workflow.sh
```

## Documentation validation

Run the documentation checks directly when you change Markdown, links, contributor guidance, or workflow documentation. They do not build the application:

```bash
bash scripts/test-check-documentation.sh
bash scripts/check-documentation.sh
```

The [documentation policy](agents/quality-gates.md#documentation-validation) defines coverage and limitations.

## Tests

| Suite | Coverage |
| --- | --- |
| [Core](../tests/BaboJUPulse.Core.Tests/) | Portable behavior with deterministic clocks, controlled child processes and synthetic inputs |
| [Architecture](../tests/BaboJUPulse.ArchitectureTests/) | Source boundaries, analyzer configuration, repository policy and documentation |
| [Antigravity native](../tests/BaboJUPulse.Antigravity.NativeTests/) | Windows process behavior with a controlled child |

Run one test class while iterating:

```powershell
dotnet test tests/BaboJUPulse.ArchitectureTests -c Release --filter FullyQualifiedName~ProjectPolicyTests
```

Run the repository-policy subset used by the dedicated CI step:

```powershell
dotnet test tests/BaboJUPulse.ArchitectureTests/BaboJUPulse.ArchitectureTests.csproj -c Release --no-build --filter "Category=RepositoryPolicy" -- RunConfiguration.TreatNoTestsAsError=true
```

CI treats a test run with no matching tests as an error, so removing the policy tests cannot turn the gate into a silent pass.

Run the public-content checker and its synthetic tests directly:

```bash
bash scripts/test-public-content.sh
bash scripts/check-public-content.sh --tracked
```

The checker reports only a rule identifier, safe file label, and line number. It never prints the matching text.

## Windows-specific validation

Select the relevant checklists. Record each observed result and each unverified case. A build or synthetic test cannot establish native behavior.

- [Tray, metrics, startup and notifications](validation/windows.md)
- [Settings and accessibility](validation/settings.md)
- [Account enrollment and consent](validation/enrollment.md)
- [Live provider checks and authorization](validation/providers.md)

## Troubleshooting

| Symptom | Cause | Fix |
| --- | --- | --- |
| `NETSDK1100` on Linux/WSL | Windows targeting is disabled | Confirm `EnableWindowsTargeting` is `true` in `Directory.Build.props` |
| The app exits immediately | Tray initialization failed or the process is shutting down | Read the startup message; do not replace a visible failure with an inaccessible background process |
| `dotnet format` reports changes | Code does not match `.editorconfig` | Format only the changed files, review the diff, and commit the formatting |
| Commit rejected by `commit-msg` | Invalid Conventional Commit, too-long subject, or local-only reference | Fix the message; do not use `--no-verify` |
| CI cannot find the SDK | `global.json` pins an unavailable patch | Update `global.json` in a dedicated PR |
| Repository-policy test fails | A source suppression, nested config, disabled analyzer, weakened threshold, conditional CI step, or null-forgiving operator was introduced | Fix the code/configuration or request maintainer approval under [Quality gates](agents/quality-gates.md) |
| Startup registration is unavailable or denied | Windows policy or permission prevents reading or changing the current-user Run value | Read the sanitized Start with Windows message in Settings, check the current user's Windows permissions and Startup Apps policy, then reopen Settings. Do not edit another user's or application's registry value. |
| Documentation checker rejects a file | A relative link or fragment is broken, a target is Git-ignored or local, a table has inconsistent columns, or a fence is unclosed | Use the reported rule and line to fix the document; rerun `bash scripts/check-documentation.sh` |
| Public-content checker rejects text | A concrete local-only artifact path, local absolute path, or obvious secret pattern matched | Use the reported rule and line to fix the text locally; do not paste the matching value into a comment |
| `check-workflow-shell.sh` fails with `required command is unavailable: shellcheck` | ShellCheck is not installed or not on `PATH` | Install ShellCheck 0.11.0, or any 0.9.0+ release |

## Releases

No release process exists yet. Packaging, signing, update channels, and versioning will be decided in an ADR before the first distributable build.
