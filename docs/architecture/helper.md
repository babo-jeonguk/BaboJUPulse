# Status line helper

## Features

The [helper executable](../../src/BaboJUPulse.Antigravity.StatusLine/) runs outside the tray process for [legacy passive enrollment](../antigravity-statusline.md). It reads bounded standard input and writes nothing to standard output. It never launches the manual refresh command.

## Relationships

- **[Provider adapters](providers.md)** — Passes standard input and invocation arguments to the Antigravity forwarder, which verifies the enrollment marker and writes a bounded local snapshot.
