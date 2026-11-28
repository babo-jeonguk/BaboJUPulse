# TrafficMonitor reference run (Issue #20)

This directory records a black-box control run of the official TrafficMonitor V1.86 x64 Lite release for [Issue #20](https://github.com/babo-jeonguk/BaboJUPulse/issues/20). It is research evidence, not a BaboJUPulse dependency, not a PoC C, and not production code. No TrafficMonitor source was copied or ported.

## Result summary

On the tested Windows 11 24H2 session, TrafficMonitor displayed a readable CPU/RAM readout inside the actual taskbar. The readout was a child of `Shell_TrayWnd` according to `GetAncestor(GA_PARENT)`; `GetParent` returned its owner, not the taskbar. It recovered after three Explorer restarts and an auto-hide off/on cycle, and it did not overlap taskbar controls in the tested layouts.

Two limitations were observed:

- The readout took foreground once when its taskbar window was first shown. The window has `WS_EX_TOOLWINDOW` but no `WS_EX_NOACTIVATE`, and the source calls `ShowWindow(SW_SHOW)`. Updates did not steal focus after that.
- Windows 11 placement does not reserve taskbar space. The upstream documented overlap when the taskbar is full therefore remains possible; a fully saturated taskbar was not reached in this run.

Windows 10, DPI scales other than 200%, resolution and multi-monitor changes, light theme, and a fully saturated taskbar were not runtime-tested. See the Issue #20 handoff for the scenario matrix, measurements, and comparison with PoC A and PoC B.

## Provenance

- Release: [TrafficMonitor V1.86](https://github.com/zhongyang219/TrafficMonitor/releases/tag/V1.86), asset `TrafficMonitor_V1.86_x64_Lite.zip`.
- Tag commit: [`02a817a`](https://github.com/zhongyang219/TrafficMonitor/commit/02a817a069bac6bf4d263b5209d9c1b07fe2f950).
- Asset SHA-256: `d9774a64268f952b5cb88a1eead399f863f7d4ab64e945f19c096fed89cc1145`.
- Extracted `TrafficMonitor.exe` SHA-256: `6a907d36c3edbef14a4c10d7f6d9ae9585026fe9c361885c9e8fcf2254633c43`.
- License: [Anti 996 License 1.0](https://github.com/zhongyang219/TrafficMonitor/blob/02a817a069bac6bf4d263b5209d9c1b07fe2f950/LICENSE). The release is a reference/control only. Do not copy or redistribute its binary or source in this MIT repository.
- The release binary is unsigned. The GitHub release asset digest reported by the API matched the SHA-256 above.

## Environment

- Windows 11 Pro 24H2, build `26100.9711`, x64, interactive desktop session.
- Standard user, not elevated (`IsAdmin=False`), no UAC prompt.
- One display: 3840x2160 physical, 200% scaling (192 DPI), taskbar at the bottom, dark theme. The taskbar was centered by default and left-aligned only for one scenario; both were restored.
- The release requires the Microsoft Visual C++ 2022 x64 runtime. The test machine had none installed. The x64 runtime DLLs were provisioned app-locally from the official `vc_redist.x64.exe` (file version `14.44.35211.0`, SHA-256 `cc0ff0eb1dc3f5188ae6300faef32bf5beeba4bdd6e8e445a9184072096b713b`). This is environment provisioning, not a modification of the TrafficMonitor binary. No system-wide installation or elevation was used.
- Settings: taskbar window enabled, CPU and memory only (`tbar_display_item=12`), notification icon enabled, main window hidden, update check disabled. Configuration lives at `%APPDATA%\TrafficMonitor\config.ini`. TrafficMonitor forces this location when the program directory is under the Windows temp directory.

## Reproduce

1. Download `TrafficMonitor_V1.86_x64_Lite.zip` from the release link above and verify the SHA-256.
2. Extract it to an ordinary directory. Do not run it from a network share.
3. If the machine has no VC++ 2022 x64 runtime, obtain the x64 runtime DLLs from the official redistributable and place them next to `TrafficMonitor.exe`. Do not install system-wide or elevate for this experiment.
4. Create `%APPDATA%\TrafficMonitor\config.ini`:

   ```ini
   [general]
   check_update_when_start=false

   [config]
   show_task_bar_wnd=true
   show_notify_icon=true
   hide_main_window=true

   [task_bar]
   tbar_display_item=12
   ```

5. Launch `TrafficMonitor.exe` from its directory. The readout should appear inside the taskbar, just left of the notification area, with changing CPU and memory values.
6. For read-only inspection, enumerate the children of `Shell_TrayWnd`, find the `#32770` window titled `TrafficMonitorTaskbarWindow`, and compare `GetAncestor(hwnd, GA_PARENT)` with `GetParent(hwnd)`, the owner from `GetWindow(hwnd, GW_OWNER)`, and the window styles. A `GetParent` check alone does not establish that a popup dialog is not taskbar-hosted.

## Evidence

| Evidence | Observation |
| --- | --- |
| [Centered frame 1](evidence/centered-1.png), [frame 2](evidence/centered-2.png) | The readout changed from `CPU 30% / MEM 78%` to `CPU 36% / MEM 78%` two seconds later, in the centered taskbar layout. |
| [Left-aligned](evidence/left-aligned.png) | The readout remained readable and non-overlapping when the taskbar was left-aligned; TrafficMonitor keeps it on the right side in that layout. |

The crops contain only the readout rectangle. They contain no notification icons, window titles, account data, or desktop content.
