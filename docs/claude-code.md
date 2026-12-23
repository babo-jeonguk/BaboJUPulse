# Claude Code limits

BaboJUPulse shows the plan limits of a Claude Code **Account** by asking the Claude Code that you installed. For each read it starts `claude.exe`, asks for its usage, and closes it. It sends no message to a model. [ADR-0023](adr/0023-claude-code-direct-usage-read.md) records the decision and the projects that this code comes from.

## Before you start

- Install Claude Code for Windows. BaboJUPulse uses the first `claude` command in `PATH`, then in the folders that the usual installers use. For an npm installation it starts the `claude.exe` that the npm command points to. If the first command is an npm version without a `claude.exe`, Claude Code counts as not found. Claude Code inside WSL is not used.
- Sign in to Claude Code with a Claude subscription. An API key, Bedrock, or Vertex has no plan limits.
- For more than one Account, sign in to each one with its own configuration folder. Claude Code uses the folder that `CLAUDE_CONFIG_DIR` names, or `.claude` in your user folder when that variable is not set.

## Add an account

1. Open the **Tray Popup** and choose **Add account**, then Claude Code.
2. Enter an alias and choose the configuration folder. A folder found on this computer is filled in for you to confirm.
3. Confirm the consent and choose **Add account**. BaboJUPulse reads the limits once. The Account is added only when that read returns limits. Otherwise the window says what is wrong.

There is nothing to paste or set up. Two Accounts cannot use the same folder, even when the path is written in another way.

## What is shown

- The 5-hour and weekly limits, as the percentage used and the reset time.
- Weekly limits for single models, and extra usage, when Claude Code reports them.
- The read time. Claude Code does not say when the provider measured the values.

The limits are read about every ten minutes and when you choose **Refresh**. You do not need to have Claude Code open. A new session or `/clear` changes nothing.

The limits belong to the account that the folder is signed in to at that moment. Claude Code's answer does not name it, so BaboJUPulse cannot tell when you sign in to another one.

## When a read fails

| Message | What to do |
| --- | --- |
| `Sign in to Claude Code with this folder.` | Start Claude Code with this folder and sign in. |
| `Claude Code reports no plan limits.` | Sign in with this folder, using a Claude subscription. |
| `Claude Code was not found.` | Install Claude Code for Windows. |
| `Couldn't read limits from Claude Code.` | Wait for the next read or choose **Refresh**. If it continues, a Claude Code update may have changed the answer. |
| `This folder is not available.` | Restore the folder, or remove the Account. |
| `Another account already uses this folder.` | Choose another folder, or remove the other Account. |
| `Remove this account and add it again to read its limits.` | Do that. The saved record cannot be used. |

Some failures stop the regular reads of that Account. The message then also says to disable and enable monitoring after you fixed the cause.

## What a read does

- It uses a new empty working folder and deletes it afterwards.
- It uses no hooks, MCP servers, settings files, saved session, IDE connection, or self-update.
- It removes environment variables that select another sign-in, such as `ANTHROPIC_API_KEY`. This affects only the started process.
- It is stopped, together with its child processes, when it takes longer than 20 seconds.
- BaboJUPulse itself does not read or write `settings.json`, sign-in data, or transcripts. Claude Code uses its own sign-in, and can renew it as in any other start.
- Only the limits leave the reader. The answer itself, account details, and error text are not shown, stored, or logged.

The usage request is marked experimental by Anthropic. If the answer changes its shape, the read fails; BaboJUPulse does not guess a value.

## Accounts from an earlier version

Earlier versions received the limits through a `statusLine` command in Claude Code's settings. That no longer exists.

1. An Account from an earlier version shows `Re-add account` and is not read. Remove it and add it again. You can use the same alias. Removing it also deletes its old capture files.
2. BaboJUPulse does not edit Claude Code's settings. In the `settings.json` of each folder, delete the `statusLine` entry whose command names `BaboJUPulse.ClaudeCode.StatusLine.exe`. If you had put that command in your own status line script, remove it there instead.
3. Then delete the earlier version's app folder.

## Remove an account

Removing an Account stops its reads and deletes its local record and key. It does not sign you out of Claude Code and does not change the folder.
