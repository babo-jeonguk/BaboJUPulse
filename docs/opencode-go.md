# OpenCode Go

BaboJUPulse shows the usage of an OpenCode Go key.

## Add an account

Enter a separate key for each account. Your consent allows BaboJUPulse to keep the key in Windows Credential Manager and to send it to the two addresses of OpenCode that the window names. [ADR-0025](adr/0025-opencode-go-exact-usage.md) explains why there are two.

## What is shown

- The usage over five hours, seven days and one month, as far as OpenCode reports it.
- The plan, banked resets and the time of the values can be unavailable.
- The alias and the workspace are not verified.

## Replace or remove a key

Replacing a key first removes the account and then starts a new enrollment. If you cancel after the removal, the old account does not come back.

Removing the account does not revoke the key. Revoke a key that you no longer want in OpenCode Console.
