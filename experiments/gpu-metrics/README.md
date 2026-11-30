# GPU metrics research probe

Read-only diagnostic for [Issue #27](https://github.com/babo-jeonguk/BaboJUPulse/issues/27): validate whether documented Windows PDH counters and DXGI can provide trustworthy system-wide, per-adapter GPU utilization and dedicated VRAM usage under normal-user execution.

This is research tooling, not product code. It is not part of the solution, does not reference the product assemblies, and is not wired into the tray application. It exists to produce reproducible evidence and controlled aggregation examples for the ADR-0004 follow-up decision.

## Scope and assumptions

- Windows 10 version 2004 (build 19041) or later, or Windows 11, x64.
- .NET 10 SDK for build and publish.
- Normal user. The probe does not request elevation.
- No new runtime package, driver, WPF dependency, or product wiring.
- The probe reads:
  - `\GPU Engine(*)\Utilization Percentage`
  - `\GPU Adapter Memory(*)\Dedicated Usage`
  - `\GPU Adapter Memory(*)\Shared Usage`
- Adapter identity is the DXGI adapter LUID joined to the PDH instance LUID. Adapter enumeration order, display name, process ID, and engine type are not used as physical-adapter identity.
- Utilization is the busiest physical engine per adapter. Per-process values on the same physical engine are summed; different engines and different adapters are not summed or merged.
- A failed or missing instance is unavailable, not zero. A valid zero remains available zero.
- The first collection of a rate counter is a baseline. The probe reports the first rate array as invalid and does not treat it as zero.
- Dedicated and shared memory are reported separately. Shared memory is never added to dedicated memory.
- Summed engine utilization within a small measurement tolerance above 100 is retained as a raw saturated value. It is not silently clamped. Values clearly outside the tolerance are unavailable.

## Build and standalone checks

From the repository root:

```bash
dotnet restore experiments/gpu-metrics/GpuMetricsProbe.csproj
dotnet format experiments/gpu-metrics/GpuMetricsProbe.csproj --verify-no-changes --no-restore
dotnet build experiments/gpu-metrics/GpuMetricsProbe.csproj -c Release --no-restore -warnaserror
dotnet publish experiments/gpu-metrics/GpuMetricsProbe.csproj -c Release -r win-x64 --self-contained true -o <publish-directory>
```

Copy the publish output to a Windows-local directory before running it. The self-contained output includes the .NET runtime, so a Windows .NET installation is not required.

## Run

```powershell
GpuMetricsProbe.exe --self-test
GpuMetricsProbe.exe --samples 6 --interval-ms 2000
GpuMetricsProbe.exe --samples 12 --interval-ms 2000 --workload-seconds 8 --workload-warmup-samples 2
```

The workload mode starts headless Microsoft Edge with [Workload.html](Workload.html), a bounded WebGL2 fragment-shader workload that also allocates two 4096x4096 textures. It uses a temporary Edge profile and kills that process tree and profile after the requested duration. It does not change the user's Edge profile or Windows settings.

To compare two processes sharing one physical engine, start two headless Edge instances with the same workload page before running the probe without `--workload-seconds`. Example shape (use a Windows-local copy of the publish output):

```powershell
$edge = Join-Path ${env:ProgramFiles(x86)} "Microsoft\Edge\Application\msedge.exe"
$page = (Resolve-Path .\Workload.html).Path
$profile = Join-Path $env:TEMP ("gpu-probe-" + [guid]::NewGuid().ToString("N"))
Start-Process $edge -ArgumentList @(
  "--headless=new", "--disable-gpu-sandbox", "--enable-gpu",
  "--use-angle=d3d11", "--disable-software-rasterizer", "--no-first-run",
  "--window-size=1280,720", "--user-data-dir=$profile", ([System.Uri]::new($page)).AbsoluteUri
)
# Repeat with a second profile, then run GpuMetricsProbe.exe --samples 12 --interval-ms 2000.
```

Stop only the Edge processes you started and remove their temporary profiles afterward.

## Options

| Option | Meaning |
| --- | --- |
| `--samples <n>` | Number of samples. Default 5. |
| `--interval-ms <n>` | Sampling interval in milliseconds. Default 2000. |
| `--workload-seconds <n>` | Run the bounded headless Edge workload for n seconds. |
| `--workload-warmup-samples <n>` | Samples before starting the workload. Default 2. |
| `--raw-ids` | Print raw LUIDs and process IDs. Local debugging only; do not publish this output. |
| `--self-test` | Run the controlled aggregation examples and exit. |
| `--help` | Show help. |

## Output interpretation

- `adapter[n]` lines come from DXGI `IDXGIFactory1::EnumAdapters1` and `IDXGIAdapter1::GetDesc1`. Software adapters are printed with `software=True` and excluded from metrics.
- `schema.*` lines describe counter availability, the first-collection baseline, wildcard instance counts, localization behavior, and invalid-path statuses.
- `sample[n]` lines describe one collection. `engineItems`/`memoryItems` are the current dynamic instance counts. `engineInvalid` counts instances whose PDH `CStatus` is not valid data or new data.
- `utilization` is the busiest physical engine's summed process utilization. `contributors` is the number of distinct process IDs on that engine; `maxProcess` is the largest single process contribution. A large gap between `utilization` and `maxProcess` is evidence that processes share the engine.
- `dedicatedUsedBytes` and `sharedUsedBytes` are bytes. `dedicatedPercent` is computed only when dedicated capacity is positive and usage does not exceed capacity. A zero dedicated usage with zero capacity or software exclusion is not a percentage.
- `summary.latencyMs` is the measured `PdhCollectQueryData` and `PdhGetFormattedCounterArrayW` time. `summary.process` is approximate probe-process CPU, working set, and private bytes; it is an observation, not a benchmark.
- `--raw-ids` output is for local diagnosis. The default output uses sanitized session-local identifiers.

## Evidence and limits

Sanitized runtime observations are in [evidence/runtime-evidence.txt](evidence/runtime-evidence.txt). The tested environment was one Intel UHD Graphics iGPU with one software adapter. Multi-GPU, discrete-GPU, Windows 10, non-Korean locales with localized-only counter names, device changes, and reboot/LUID persistence were not tested. Task Manager parity was blocked because an elevated Task Manager instance was already running; the normal-user probe did not elevate, capture, or control it. The Windows Performance counter values were cross-checked through the WMI performance provider, which is the same underlying provider and not an independent source.

See [ADR-0004](../../docs/adr/0004-system-metric-sources.md) for the deferred GPU/VRAM decision and [AGENTS.md](../../AGENTS.md) for repository rules.
