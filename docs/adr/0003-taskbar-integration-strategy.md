# ADR-0003: Taskbar integration strategy

- **Status:** Accepted
- **Date:** 2026-11-29
- **Deciders:** Maintainer

## Context

The final product goal includes a persistent **Taskbar Readout** alongside the **Tray Icon** and **Tray Popup**. The taskbar is the primary surface in the long term, but the product also has to ship an initial Application Walking Skeleton without depending on an unproven taskbar hosting technique. This ADR accepts the deferral of taskbar technical selection and the tray-first path. It does not accept a taskbar technique.

The taskbar feasibility research in [#20](https://github.com/babo-jeonguk/BaboJUPulse/issues/20) tested four bounded approaches on one interactive Windows 11 Pro 24H2 session (build `26100.9711`, x64, standard user, one 3840x2160 display at 200% scaling, dark theme, centered bottom taskbar). The results are reported observations, not universal compatibility proof:

- **PoC A** ([handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/20#issuecomment-7233745649), commit [`4e4dcf7d30276c51a7d7098fc602da9018fd1cde`](https://github.com/babo-jeonguk/BaboJUPulse/commit/4e4dcf7d30276c51a7d7098fc602da9018fd1cde)) used `Deskband11Lib.Wpf` 1.5.1 to reparent a WPF window into the taskbar. It produced a visible readout when attachment succeeded, but the package targets `net10.0-windows10.0.26100.0` and cannot be consumed from the product's `net10.0-windows10.0.19041.0` target. Relaunch and Explorer reattachment also failed after the shell rejected `SetParent` with error 87; the upstream sample reproduced the failure in the same session. The technique depends on an undocumented shell contract.
- **PoC B** ([handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/20#issuecomment-7235046006), commit [`f18a6b0222a182e34272377fbc713ab72fc3ec53`](https://github.com/babo-jeonguk/BaboJUPulse/commit/f18a6b0222a182e34272377fbc713ab72fc3ec53)) used an app-owned, non-activating, topmost WPF overlay over a pixel-derived free gap. It rendered a readable, updating readout in the clean state, survived five cold launches and three Explorer restart cycles, and degraded to the tray when space or visibility was uncertain. It did not remain reliably persistent: clicking an application button raised the taskbar above the ordinary topmost window, and recovering from an auto-hide transition required an Explorer restart. Its free-space detection is a heuristic over undocumented taskbar class names and rendered pixels, and it cannot reserve taskbar space.
- **TrafficMonitor V1.86** ([handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/20#issuecomment-7242321969), reference commit [`13320b41800606b35a0a0f3b9acb9ca09841302c`](https://github.com/babo-jeonguk/BaboJUPulse/commit/13320b41800606b35a0a0f3b9acb9ca09841302c)) was run unmodified as a black-box control. It uses a child HWND under `Shell_TrayWnd` and showed the strongest observed persistence: three Explorer restart cycles, auto-hide recovery, and usable Start, application-button, notification-area, and flyout interactions. It also stole focus on its first show, does not reserve taskbar space on the tested Windows 11 path (upstream documents overlap when the taskbar is full), and is licensed under the custom Anti 996 License rather than an OSI license. It is a reference, not an adoptable dependency or code source.
- **PoC C** ([handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/20#issuecomment-7244733400), commit [`6d8b0fb6acab61eaf711f05f509a70c3e4a946b5`](https://github.com/babo-jeonguk/BaboJUPulse/commit/6d8b0fb6acab61eaf711f05f509a70c3e4a946b5)) used direct Win32 `SetParent` hosting with native and WPF renderers. `SetParent` returned success and `GetAncestor(GA_PARENT)` reported the taskbar for both popup and child variants, but no captured frame showed a visible readout for the native layered, native GDI, or WPF `HwndSource` paths. UI Automation occupancy scans ranged from roughly 100-210 ms to stalls beyond 15 seconds, and periodic scanning could change the taskbar composition state. The experiment did not establish the internal cause of the missing composition; the precise boundary is the undocumented taskbar composition and rendering contract, not a proven root cause.

The research identified no Microsoft-documented, supported extension point for embedding arbitrary application content in the Windows 11 taskbar. The public Win32 APIs used by the experiments are documented, but the taskbar window classes, layout, child-hosting relationship, and composition behavior are not a supported extension contract. API documentation is not runtime verification, and all reported results remain limited to the tested environment. Windows 10 runtime, DPI scales other than 200%, resolution and multi-monitor changes, light theme, taskbar edges, and full taskbar saturation were not verified.

The product cannot adopt a surface that silently loses its readout, steals focus, overlaps controls, requires elevation, or depends on shell injection or an unmaintainable third-party technique. It also cannot wait for an open-ended taskbar research program before building the rest of the application. The tray surface is supported by the notification-area API and can carry the initial walking skeleton while the final taskbar requirement stays intact.

## Decision

### Accept the deferral, not a technique

Defer the taskbar hosting technique. No candidate from the current research is accepted for production. The final **Taskbar Readout** requirement remains part of the product goal, and taskbar integration must still use a supported or explicitly accepted technique before it ships.

### Build the initial surface tray-first

The initial Application Walking Skeleton and the initial Alpha use the Windows notification area:

- A **Tray Icon** created with the supported notification-area API.
- A compact WPF **Tray Popup** opened from the **Tray Icon**, not a standalone main window, dashboard, or cross-platform UI.
- No taskbar implementation and no experimental taskbar readout are promised for the initial Alpha.

Closing the **Tray Popup** must not stop **Metric** sampling, discard application state, or terminate the process. Domain and application state and scheduling remain independent of the host surface.

### Keep the existing platform baseline

The existing stack and OS target remain unchanged: C# on .NET 10 LTS with WPF, targeting `net10.0-windows10.0.19041.0`, Windows 10 version 2004 (build 19041) or later, and normal-user operation without elevation. This ADR does not claim runtime coverage for any configuration.

### Avoid speculative taskbar architecture

Do not introduce a speculative taskbar interface, abstraction, framework, or host layer while the technique is undecided. The tray host, application scheduling, and metric collection must not depend on a future taskbar implementation. When a technique is selected, record a new ADR that supersedes this decision rather than rewriting this record.

### Re-entry conditions for technical selection

Reopen taskbar technical selection only with a bounded, evidence-backed hypothesis that explains the observed failure and has a concrete verification plan. Before adoption, the candidate must demonstrate all of the following on the target environments:

- **Visible persistence:** the readout remains visible and legible through normal shell use, including Start, application buttons, the notification area and flyouts, auto-hide transitions, and fullscreen or maximized applications. Handle, hit-test, or attachment evidence alone is insufficient.
- **Non-activation:** showing and updating the readout does not steal focus, create a taskbar button, or add an Alt-Tab entry. Any interactive control is tested separately.
- **Layout safety:** the readout uses a verified safe region rather than a fixed rectangle, does not cover taskbar controls, and hides or recovers safely when space or visibility is uncertain. It does not resize shell windows to claim support.
- **Normal-user execution:** no elevation, no kernel driver, no Explorer injection or patching, and no undocumented window-band dependency without an explicit maintainer decision accepting the support risk.
- **Lifecycle recovery:** the process survives Explorer restarts and transient taskbar unavailability, rediscovers the taskbar, reattaches or degrades safely, never leaves a stale or orphaned readout, and releases its native resources.
- **Target-environment verification:** each supported OS version, DPI scale, display topology, theme, and taskbar configuration is either verified or explicitly marked unsupported. Windows 11 success is not Windows 10 proof.

A future decision must also establish licensing, maintenance cost, and a support contract that the project can sustain.

## Alternatives considered

### Adopt PoC A or `Deskband11Lib.Wpf`

Rejected. The package targets a newer Windows build than the product, so it cannot be consumed without changing the target framework or dropping Windows 10 support. Relaunch and reattachment were unreliable in the tested session, and the approach depends on undocumented shell hosting.

### Adopt PoC B's independent overlay

Rejected as the production technique. It is readable and safe-hiding in the clean state, but the taskbar can outrank an ordinary topmost window during normal interactions, and auto-hide recovery was not reliable without an Explorer restart. Its pixel scanner and taskbar class assumptions are not a supported contract.

### Adopt the TrafficMonitor pattern or dependency

Rejected. TrafficMonitor showed the strongest observed persistence, but its focus behavior, lack of Windows 11 space reservation, custom license, and undocumented shell dependency make it unsuitable as a dependency or as copied code. The observed child-hosting pattern remains a research lead, not an accepted technique.

### Adopt PoC C direct child hosting

Rejected on the current evidence. A correct parent relationship and hit-testable child did not produce a visible readout, and the UI Automation occupancy path was too slow and state-sensitive to be a layout dependency. The experiment did not establish a fixable internal cause, so it does not justify an open-ended continuation.

### Use the documented AppBar API

Rejected for this surface. `SHAppBarMessage` is a documented Win32 shell API, but an AppBar reserves a screen-edge work area outside the taskbar. It changes the desktop working area instead of placing a readout inside the taskbar, which is the wrong user experience and not the requested surface.

### Require further blocking research before any UI work

Rejected. The research has produced four bounded experiments and a control without a candidate that satisfies the requirements. Blocking the walking skeleton on another open-ended proof would delay unrelated application work and still provide no guarantee. A bounded follow-up remains allowed under the re-entry conditions above.

### Add a standalone dashboard or main window

Rejected. It contradicts the product invariant that the taskbar and tray are the product UI and would create a surface the product does not intend to keep.

## Consequences

### Positive

- CPU/RAM application work and the tray-first walking skeleton can proceed without settling an unproven taskbar technique.
- The initial surface uses a supported notification-area API and normal-user execution instead of undocumented shell hosting.
- The final **Taskbar Readout** goal and the supported-technique constraint are preserved rather than silently dropped.
- Domain and application state remain host-independent, so a closed **Tray Popup** does not stop sampling.
- The research evidence is pinned to immutable commits and can be re-evaluated without rewriting history.

### Negative

- The initial Alpha has no taskbar readout, so a core part of the long-term ambient experience is delayed.
- A future taskbar technique may still fail, require a newer OS target, or cost more than the current research suggests.
- The tray surface is less continuously visible than a taskbar readout and may require its own lifecycle handling for Explorer restarts.
- Keeping the final goal without a proven technique leaves a product-level risk that cannot be closed by this ADR.

### Risks and limits

- The research covers one Windows 11 environment. It does not establish Windows 10, other DPI scales, multi-monitor, light theme, taskbar edges, or fully saturated taskbars.
- The notification-area API is supported, but its own behavior and lifecycle still need implementation and runtime verification.
- This ADR is a documentation decision. It does not claim that a tray host or any collector exists.

## Follow-up

- Implement the tray-first walking skeleton under a separate implementation issue, using the supported notification-area API and the existing stack and OS target.
- Reopen taskbar technical selection only with a bounded hypothesis that satisfies the re-entry conditions. Record adoption in a new ADR that supersedes this one.
- Keep [#20](https://github.com/babo-jeonguk/BaboJUPulse/issues/20) open until this ADR's pull request is verified merged. The maintainer closes it after checking the merge.
- Preserve the research branch `chore/taskbar-integration-poc` and its experimental commits. Do not merge, rewrite, force-push, or delete them as part of this decision.
- Record any future Windows runtime verification separately; do not infer it from this document.

## References

- [Issue #20: taskbar feasibility research](https://github.com/babo-jeonguk/BaboJUPulse/issues/20) and its [PoC A handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/20#issuecomment-7233745649), [PoC B handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/20#issuecomment-7235046006), [TrafficMonitor handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/20#issuecomment-7242321969), and [PoC C handoff](https://github.com/babo-jeonguk/BaboJUPulse/issues/20#issuecomment-7244733400).
- Immutable experiment commits: [PoC A](https://github.com/babo-jeonguk/BaboJUPulse/commit/4e4dcf7d30276c51a7d7098fc602da9018fd1cde), [PoC B](https://github.com/babo-jeonguk/BaboJUPulse/commit/f18a6b0222a182e34272377fbc713ab72fc3ec53), [TrafficMonitor control](https://github.com/babo-jeonguk/BaboJUPulse/commit/13320b41800606b35a0a0f3b9acb9ca09841302c), and [PoC C](https://github.com/babo-jeonguk/BaboJUPulse/commit/6d8b0fb6acab61eaf711f05f509a70c3e4a946b5).
- Microsoft: [`Shell_NotifyIconW`](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shell_notifyiconw) for the supported notification-area API.
- Microsoft: [`SHAppBarMessage`](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shappbarmessage) for the documented AppBar alternative and its work-area behavior.
- [Architecture](../architecture.md), [Product scope](../product-scope.md), and [GLOSSARY](../../GLOSSARY.md) for the current boundaries and product language.
- [ADR-0001](0001-windows-desktop-stack.md) for the stack and OS target, and [ADR-0002](0002-static-analysis-and-architecture-enforcement.md) for the quality-gate baseline.
