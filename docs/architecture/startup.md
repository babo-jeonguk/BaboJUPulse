# Startup registration

## Features

[Startup registration](../../src/BaboJUPulse.Core/SharedDomain/Startup/) treats the current-user Run value as the only persisted setting. Read-only inspection never creates a registry key. Distinguish absent, matching, stale app-owned, conflicting and unavailable values.

Only an explicit user action can enable, disable, repair or remove a stale registration. Recheck ownership before writing and verify the resulting value. Leave conflicting commands intact. Registration establishes neither successful launch nor permission to override Windows policy.

See [registration ownership](../adr/0014-windows-sign-in-startup-registration.md).

## Relationships

- **[Tray](tray.md)** — Uses the registry adapter to inspect or update the owned value and returns a sanitized outcome for Settings.
