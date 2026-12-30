# ADR-0014: Opt-in current-user startup registration for the unpackaged Alpha

- **Status:** Accepted
- **Date:** 2026-12-07
- **Deciders:** Maintainer
- **Supersedes:** none
- **Related:** [Issue #64](https://github.com/babo-jeonguk/BaboJUPulse/issues/64), [ADR-0001](0001-windows-desktop-stack.md), [ADR-0003](0003-taskbar-integration-strategy.md), [ADR-0011](0011-concurrent-provider-accounts.md)

## Context

The tray-first Alpha is an unpackaged Windows-native .NET WPF executable. It has no installer, no background service, no elevated task, and no packaged identity. A user may want the normal tray process to start at Windows sign-in without opening a main window. The feature must be reversible, opt-in, and independent of display preferences and provider accounts.

Microsoft documents `Run` and `RunOnce` under `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion` and states that the data value is a command line no longer than 260 characters. Windows may delay startup programs and may let the user or policy disable them. The Startup Apps control in Windows Settings and Task Manager is the supported way for a user to manage startup behavior.

The existing application-lifetime **Account Collection** owner is the only exclusive application owner. Startup registration must remain under that owner so it cannot outlive the application's owned work or race a second instance.

## Decision

### Registration contract

- Use only `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.
- Use one fixed product-owned value name: `BaboJUPulse`.
- Store one `REG_SZ` command line: the exact quoted absolute path of the running `BaboJUPulse.exe` apphost. There are no arguments, shell, scripts, environment expansion, RunOnce, scheduled task, HKLM entry, startup-folder duplicate, service, or elevation.
- Accept only a local drive-letter absolute apphost path. Reject a target that is missing, not an absolute Windows path, not the expected apphost file name, UNC or device-namespace, contains a stream or reserved device name, contains an empty or `.`/`..` segment, contains invalid filename characters, contains a trailing dot or space, or whose quoted command line exceeds 260 characters. Never truncate or substitute `dotnet` or another launcher.
- Use the default registry view. The current-user `Run` key is a shared per-user location, not the per-architecture HKLM `Software` redirection. The contract does not depend on process architecture.
- Read with the non-expanding option and accept only `REG_SZ`. `REG_EXPAND_SZ`, another value kind, unreadable content, or an unrecognized command is preserved as conflicting or malformed and is not eligible for automatic repair.

### State and user action

- The registry value is the source of truth. There is no second enabled boolean in `display-preferences.json` or `accounts.json`.
- Read-only inspection never creates or modifies the key or value. The observable states are absent, matching registration, stale app-owned registration, conflicting or malformed registration, and unavailable/error.
- A matching entry means registered, not effective: Windows may delay or disable it, policy may prevent launch, and the user may have disabled it in Windows Settings or Task Manager. BaboJUPulse does not read or write undocumented `StartupApproved` data, override a Windows/user disable, rewrite on launch or refresh, or claim effective enabled status.
- A missing value is off. Only an explicit user action in the small secondary Startup surface enables or disables registration.
- Enable creates the value only when absent. Disable deletes only the exact matching value. Repair rewrites a stale app-owned value only after explicit confirmation. Remove deletes a stale app-owned value only after explicit confirmation. A conflicting, foreign, or malformed value is preserved with manual-resolution guidance.
- Re-read the state when the surface opens and before and after a mutation. The operation host compares the expected observable state before acting, including the exact currently registered stale command, and rejects a changed value so the user must review the refreshed state. Registry APIs do not provide an atomic compare-and-swap promise; the contract records observed final state and distinguishes a durable mutation from failed verification.
- Startup actions are separate from display-preference Apply, Cancel, and Reset. A preference reset never changes the registry, and a startup action never commits display changes.
- Moving, copying, or upgrading the executable can leave a stale value. BaboJUPulse does not repair it automatically; the user explicitly repairs or removes it.
- Reverting the Git change does not remove an OS startup entry that was already created. Disable or remove only the verified owned entry before reverting, uninstalling, or deleting the executable. Removing the executable first leaves a stale value that the supported UI may no longer be able to repair because the new executable path is different; manual removal is then the recovery path.

### Ownership, lifecycle, and duplicate launch

- The application acquires the existing exclusive **Account Collection** owner before it exposes a **Tray Icon** or starts metric sampling.
- Confirmed collection contention means another BaboJUPulse process for the same user is already running. The new process exits without creating a second tray, metric host, or account runtime. A permission or other storage failure is not reported as another instance; it keeps the ordinary tray-first failure presentation and does not authorize Account work.
- Startup registration reads and mutations run under that owner. Mutations are serialized, shutdown stops admission, admitted work is canceled, and a result that finishes after teardown is not published to the closing UI. Ownership is retained until admitted startup and account work actually ends, or the process terminates.
- A startup registration failure cannot disable metric or quota monitoring. Startup registration does not change provider settings, credentials, account records, or display preferences.

### Packaging direction

This decision applies only to the unpackaged Alpha. A future packaged distribution should use the platform-appropriate packaged startup mechanism and remove the Run value during a documented migration. No packaged `StartupTask` migration, installer, or update channel is implemented here.

## Alternatives considered

### HKLM Run, RunOnce, Startup folder, scheduled task, or service

Rejected. They either require elevation or machine-wide state, add a second registration path, or exceed the current product boundary. RunOnce is transient, and a service is explicitly out of scope.

### A boolean in display preferences or the account collection

Rejected. It would duplicate the OS state, drift after an external change, and couple startup to unrelated preference or account lifecycle guarantees.

### Automatic repair or launch-time rewriting

Rejected. A rewrite could overwrite a conflicting or foreign value, hide a deliberate Windows/user disable, or violate the requirement that no mutation occurs merely because the application starts.

### Reading or writing undocumented `StartupApproved` data

Rejected. It is not a documented contract, and the product must respect supported Windows and user controls.

### Claiming atomic compare-and-swap

Rejected. The Windows registry API does not provide that guarantee. The implementation uses conservative read/decide/write/verify behavior and reports verification failure instead of claiming atomicity.

## Consequences

### Positive

- One documented, reversible, current-user registration path with no elevation or packaging dependency.
- Registry state is the single source of truth and remains consistent with Windows Settings and Task Manager.
- Foreign or ambiguous values are preserved.
- The exclusive owner prevents a second tray or monitoring host during sign-in/manual-launch overlap.

### Negative

- Windows acceptance, including actual sign-in launch and Windows Startup Apps visibility, remains a separate runtime gate. It cannot be proven by Linux build or synthetic tests.
- The 260-character limit is a real constraint for deeply nested executable paths.
- A moved executable leaves a stale entry until the user repairs or removes it.
- The Run value is not removed by a source revert or by deleting the build output.

### Risks and limits

- There is no atomic compare-and-swap. A concurrent external registry change between the observation and mutation can be overwritten or preserved differently; observed final state is reported.
- The fixed product value name plus a valid-shaped `BaboJUPulse.exe` path is the ownership proof for stale repair or removal. A foreign application that deliberately writes the same value name and a valid-shaped `BaboJUPulse.exe` path is indistinguishable from an older copy of BaboJUPulse; this is an accepted residual assumption.
- Windows may delay or suppress launch even when the value matches.
- The unpackaged registration is not a packaged StartupTask and does not migrate to one automatically.
- Registry access and policy failures are reported as typed, sanitized failures; the product does not attempt an undocumented bypass.

## References

- [Issue #64](https://github.com/babo-jeonguk/BaboJUPulse/issues/64).
- Microsoft: [Run and RunOnce registry keys](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys) and [Startup apps](https://learn.microsoft.com/en-us/windows/win32/w8cookbook/startup-apps).
- Microsoft: [Registry redirection on WOW64](https://learn.microsoft.com/en-us/windows/win32/winprog64/example-of-registry-reflection-and-redirection-on-wow64).
- [Architecture](../architecture/architecture.md), [Product scope](../product-scope.md), and [GLOSSARY.md](../../GLOSSARY.md).
