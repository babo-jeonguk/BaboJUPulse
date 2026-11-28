# Native taskbar host PoC (PoC C)

This directory contains the third bounded research experiment for [Issue #20](https://github.com/babo-jeonguk/BaboJUPulse/issues/20). It tests whether a minimal app-owned native window can be child-hosted in the Windows taskbar with documented Win32 APIs, remain non-activating, host WPF content, and recover safely without covering taskbar controls.

It is experimental code on the `chore/taskbar-integration-poc` branch. It is not part of `BaboJUPulse.slnx`, is not production code, and does not implement real collectors, quota providers, settings, startup registration, or production host architecture. PoC A (`experiments/taskbar-integration/`), PoC B (`experiments/taskbar-overlay/`), and the TrafficMonitor control (`experiments/taskbar-trafficmonitor/`) are unchanged.

Runtime results, the native-versus-WPF comparison, and the recommendation are recorded in the Issue #20 handoff. This guide only makes the experiment reproducible.

## Result summary

The tested Windows 11 session produced a **negative display result**:

- `SetParent` succeeded from the app-owned host to `Shell_TrayWnd` for both the owned-popup and child-style variants. `GA_PARENT` returned the taskbar, the expected styles and DPI context were present, the host was visible by `IsWindowVisible`, and `WindowFromPoint` returned the host or its WPF child at the placed slot.
- The readout was **not visually composited above the taskbar's XAML content** in any tested variant: native layered `UpdateLayeredWindow`, native GDI color-key painting, and the WPF `HwndSource` child. The taskbar content remained above the child window even when the child was first in sibling z-order.
- The WPF `HwndSource` variant could additionally leave the process unresponsive after showing, so it is not a usable WPF hosting path in this configuration.
- The TrafficMonitor control remained visible in the same session, so the taskbar can display a child-hosted readout. That control uses a different rendering stack (D2D/DComposition or its GDI color-key path) and is a reference, not a dependency to copy.
- Periodic UI Automation occupancy scans changed the taskbar composition state and could make an already-present child readout invisible. The experiment therefore does not claim a safe, non-disruptive layout source.
- The lifecycle machinery worked: three Explorer restart cycles recreated the host under the new taskbar, the tray icon returned, and auto-hide hide/show transitions were observed. Those mechanics do not compensate for the missing visible readout.

The result does **not** justify direct child hosting for the product. The blocker is the undocumented taskbar composition contract, not the `SetParent` call alone. See the Issue #20 handoff for the scenario matrix and recommendation.

## Technique

The experiment creates one app-owned native host window, then reparents it to the primary taskbar with `SetParent`. It supports two controlled host variants:

- `popup` (default): `WS_POPUP` with a hidden owner, matching the shape observed in TrafficMonitor. `GetParent` returns the owner after attachment; `GetAncestor(GA_PARENT)` returns `Shell_TrayWnd`, and the popup does not acquire `WS_CHILD`.
- `child`: `WS_CHILD` with the hidden owner as the creation parent, following the documented style for a child before reparenting. `GetParent` and `GA_PARENT` both return `Shell_TrayWnd`.

Both variants use `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`, `ShowWindow(SW_SHOWNOACTIVATE)`, `SetWindowPos` with `SWP_NOACTIVATE`, and `WM_MOUSEACTIVATE` returning `MA_NOACTIVATE`. The native host never becomes the foreground window by design.

Content has three tested renderers:

- `native`: an opaque per-pixel layered surface updated with `UpdateLayeredWindow`. This is one control.
- `native-gdi`: GDI text painted to a `WS_EX_LAYERED` window with a color key, matching the control's GDI fallback shape.
- `wpf` / `wpf-hwnd`: a `HwndSource` child of the native host, with a minimal `Border`/`TextBlock` visual. The native host keeps the same taskbar parenting contract, so the renderer is the only variable. This variant was not visible and could leave the process unresponsive after showing.

All three variants produced the same occluded result in the tested session. The experiment records the creation sequence, `SetParent` return and last-error value, `GetParent`, `GA_PARENT`, `GA_ROOT`, `GA_ROOTOWNER`, owner, window styles, rectangle, DPI and DPI-awareness context, foreground window, and a `WindowFromPoint` hit test at every decisive transition.


Layout uses UI Automation button rectangles plus known shell child rectangles (`TrayNotifyWnd`, `ReBarWindow32`, `Start`) as occupied regions. The scan runs on a background thread, at most one scan is in flight, and the bitmap of the taskbar is never captured. The pure rule in `TaskbarNativeHostPoc.Core` chooses the rightmost gap that fits with margins or reports no slot. If occupancy is unavailable, the readout hides and keeps the tray fallback. The class names and child-hosting relationship are undocumented shell internals, not a supported extension contract.

No elevation, injection, hooking, shell patching, taskbar resizing, AppBar registration, registry workaround, or third-party dependency is used.

## Build

From the repository root:

```bash
dotnet restore experiments/taskbar-native-host/TaskbarNativeHostPoc.slnx
dotnet format experiments/taskbar-native-host/TaskbarNativeHostPoc.slnx --verify-no-changes
dotnet build experiments/taskbar-native-host/TaskbarNativeHostPoc.slnx -c Release --no-restore -warnaserror
dotnet test experiments/taskbar-native-host/TaskbarNativeHostPoc.Core.Tests/TaskbarNativeHostPoc.Core.Tests.csproj -c Release --no-build
```

The WPF project can be built from Linux/WSL because `Directory.Build.props` enables Windows targeting, but it only runs on an interactive Windows desktop. Publish a self-contained `win-x64` build when the Windows machine has no .NET desktop runtime:

```bash
dotnet publish experiments/taskbar-native-host/TaskbarNativeHostPoc/TaskbarNativeHostPoc.csproj \
  -c Release \
  -r win-x64 \
  --self-contained true \
  -o <publish-directory>
```

Run the published executable from an interactive Windows session, not a service or headless CI agent:

```powershell
.\BaboJUPulse.TaskbarNativeHostPoc.exe
```

## Options

```powershell
# Default: native GDI color-key control.
.\BaboJUPulse.TaskbarNativeHostPoc.exe

# Native layered update control.
.\BaboJUPulse.TaskbarNativeHostPoc.exe --renderer native

# WPF HwndSource variant. It was not visible in the tested session and could
# leave the process unresponsive after showing; use a short exit timer.
.\BaboJUPulse.TaskbarNativeHostPoc.exe --renderer wpf --exit-after-seconds 10

# Compare the documented child style with the owned-popup variant.
.\BaboJUPulse.TaskbarNativeHostPoc.exe --host-style child

# Write lifecycle and geometry diagnostics to %TEMP%\BaboJUPulse.TaskbarNativeHostPoc.log.
.\BaboJUPulse.TaskbarNativeHostPoc.exe --diagnostic-log

# Change the layout/occupancy polling interval (default 2 seconds).
.\BaboJUPulse.TaskbarNativeHostPoc.exe --layout-interval-seconds 30

# Exit automatically after 15 seconds.
.\BaboJUPulse.TaskbarNativeHostPoc.exe --exit-after-seconds 15

# Fail the first attachment attempt, then recover on the next layout tick.
.\BaboJUPulse.TaskbarNativeHostPoc.exe --simulate-attach-failure

# Fail the first occupancy scan, then recover.
.\BaboJUPulse.TaskbarNativeHostPoc.exe --simulate-discovery-failure

# Fail one placement decision, then recover.
.\BaboJUPulse.TaskbarNativeHostPoc.exe --simulate-no-slot-once

# Keep the readout hidden to measure the tray fallback.
.\BaboJUPulse.TaskbarNativeHostPoc.exe --simulate-no-slot
```

Exit through the tray icon. The readout is deliberately passive; it does not require or provide focus.

## Manual verification

Use the same interactive Windows session as the earlier experiments where available. Record the OS/build, architecture, privilege, display and DPI, shell state, exact command, and the final commit. Confirm behavior rather than inferring it from the source:

- Five cold launches and exits. Confirm the readout appears, values change, the process exits, and no child window remains.
- Foreground stability before launch, after launch, and during metric updates. Click the readout and confirm the foreground app does not change and the taskbar control beneath it is not activated.
- Start, app buttons, notification area, clock, and flyouts. Confirm the readout is not obstructing controls.
- Three Explorer restart cycles. Confirm the process survives, the tray icon returns, a new host attaches to the new `Shell_TrayWnd`, and recovery time is recorded.
- Auto-hide enable and disable, with at least 30 seconds of observation after disabling. Restore the setting.
- Simulated attachment and occupancy failures. Confirm the tray fallback works and recovery happens without restarting Explorer.
- Centered and left-aligned taskbars, a crowded taskbar, full saturation where feasible, fullscreen and maximized windows, supported DPI scales, resolution and multi-monitor changes, light and dark themes, and supported taskbar edges. Mark unavailable cases `NOT TESTED`; do not infer them from the target framework.
- Approximate CPU and working set for visible and fallback states with the same process sampling method used by PoCs A and B.

Restore any system settings changed for a scenario. Stop the test process and any temporary windows afterward.

## Evidence

The Issue #20 handoff contains the scenario matrix, diagnostics summary, measurements, A/B/TrafficMonitor/C comparison, limitations, and recommendation. Only sanitized readout crops and derived measurements belong in tracked evidence; do not publish desktop captures, notification icons, window titles, raw logs, or third-party binaries.

The tracked [occluded-slot crop](evidence/wpf-slot-occluded.png) shows the tested slot after a successful attachment and hit test; the C readout is not visible there. It contains only the taskbar background and no notification icons, window titles, or account data. No positive C readout crop exists for the final build, so none is claimed.
