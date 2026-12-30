# OpenCode Go

BaboJUPulse shows the quota used by an OpenCode Go key.

## Add an account

Enter a separate key for each account in the masked field. Your consent allows BaboJUPulse to keep the key in Windows Credential Manager and to send it to OpenCode. Each read sends it to the status address that the window names. Only when that fails, for any reason, does it send the key to the second address. [ADR-0025](adr/0025-opencode-go-exact-usage.md) explains why there are two.

## What is shown

- The quota used over five hours, seven days and one month, as far as OpenCode reports it.
- The plan, banked resets and the time of the values can be unavailable.
- The alias and the workspace are not verified.

## Replace or remove a key

Replacing a key first removes the account and then starts a new enrollment. If you cancel after the removal, the old account does not come back.

Revoke a key that you no longer want in OpenCode Console.
