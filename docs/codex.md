# Codex

BaboJUPulse shows the rate limits of a Codex account by asking the local app-server of the Codex that you installed.

## Before you start

- Install Codex for Windows and choose an executable that you trust. A Codex inside WSL is not used.
- Sign in with Codex before you add the account.
- The first account can use the default Codex home. Each further account needs its own existing home that is signed in to the intended subscription. Another executable, or another spelling of the same path, does not separate two accounts.

## What a read does

It asks for the account and its rate limits. Codex handles the sign-in and renews its own tokens. Do not copy its authentication files.

## When the identity changes

The account stops when the home is signed in to another identity. Check which sign-in you want before you rebind the account.
