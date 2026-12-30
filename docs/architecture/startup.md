# Startup registration

## Features

- Tells whether BaboJUPulse starts when the current Windows user signs in: off, on, left by an earlier location, in conflict, or unknown.
- Turns the registration on or off, repairs it or removes it, only when the user asks.
- Leaves an entry alone that it does not own.
- Does not claim that Windows will start the program, because Windows can still block or delay it.

Decision: [registration ownership](../adr/0014-windows-sign-in-startup-registration.md).

## Relationships

- **Tray**: a read or change of the owned registry value, and the outcome for Settings.
