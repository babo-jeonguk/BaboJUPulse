# Temperature metrics research probe

Read-only diagnostic for [Issue #30](https://github.com/babo-jeonguk/BaboJUPulse/issues/30): establish whether documented, normal-user CPU and GPU temperature sources are usable without elevation, a driver installation, or a service. It is research tooling, not product code. It does not reference the product assemblies, is not part of the solution, and is not wired into the tray application.

## Scope and assumptions

- Windows 10 version 2004 (build 19041) or later, or Windows 11, x64.
- .NET 10 SDK for build and publish.
- Normal user. The probe does not request elevation.
- No new runtime package, driver, service, WPF dependency, or product wiring.
- The probe does not initialize LibreHardwareMonitor or PawnIO, read MSRs, install or load a kernel driver, change thermal limits, fan settings, clocks, voltage, or power policy, or use WMI/CLI as a polling path.
- The only vendor runtime exercised is an already-installed Intel Level Zero loader. NVIDIA NVML and AMD ADLX are detected by file presence only; they are not loaded when absent.

## What the probe reads

### ACPI thermal zone through PDH

The probe opens the English counters:

- `\Thermal Zone Information(*)\Temperature`
- `\Thermal Zone Information(*)\High Precision Temperature`
- `\Thermal Zone Information(*)\% Passive Limit`
- `\Thermal Zone Information(*)\Throttle Reasons`

`Temperature` is documented by Microsoft as the temperature of the thermal zone in degrees Kelvin. `High Precision Temperature` is printed raw and converted as tenths Kelvin because the tested system returned exactly ten times the Kelvin value; the reviewed Microsoft page does not explicitly state that high-precision unit. The counter is an ACPI thermal zone. It is not automatically a CPU package sensor and the probe never labels it as one.

### Intel Level Zero Sysman

When `ze_loader.dll` is installed, the probe resolves the documented Level Zero entry points with `NativeLibrary.Load` and `NativeLibrary.TryGetExport`, initializes Level Zero, enumerates devices, and calls `zesDeviceEnumTemperatureSensors`, `zesTemperatureGetProperties`, and `zesTemperatureGetState`. The latter returns degrees Celsius. Sensor types are reported as documented by the Level Zero Sysman specification: `GLOBAL`, `GPU`, `MEMORY`, min/board/regulator/composite variants, and so on. In particular, `ZES_TEMP_SENSORS_GPU` means the maximum across all GPU sensors, not necessarily the core edge temperature.

The installed Level Zero loader may predate `zesInit`. For the legacy loader, the probe sets the process-local `ZES_ENABLE_SYSMAN=1` environment variable before `zeInit`. The specification describes that variable as deprecated, but it is the available normal-user path on the tested driver. The probe does not set a user or machine environment variable.

### NVIDIA NVML and AMD ADLX

The probe reports whether `nvml.dll` and `amdadlx64.dll` are present in their documented install locations. It does not load or initialize them. Source review of their documented temperature and identity behavior is in the Issue #30 handoff; runtime coverage is not claimed without the matching hardware and runtime.

## Build and standalone checks

From the repository root:

```bash
dotnet restore experiments/temperature-metrics/TemperatureMetricsProbe.csproj
dotnet format experiments/temperature-metrics/TemperatureMetricsProbe.csproj --verify-no-changes --no-restore
dotnet build experiments/temperature-metrics/TemperatureMetricsProbe.csproj -c Release --no-restore -warnaserror
dotnet publish experiments/temperature-metrics/TemperatureMetricsProbe.csproj -c Release -r win-x64 --self-contained true -o <publish-directory>
```

Copy the publish output to a Windows-local directory before running it. The self-contained output includes the .NET runtime, so a Windows .NET installation is not required.

## Run

```powershell
TemperatureMetricsProbe.exe --self-test
TemperatureMetricsProbe.exe --samples 6 --interval-ms 3000
TemperatureMetricsProbe.exe --samples 6 --interval-ms 3000 --workload-seconds 12 --recovery-samples 2
```

The workload option starts `Environment.ProcessorCount` bounded integer loops for the requested duration. It does not change system settings. A thermal-zone reading at or above 90 degrees Celsius stops further workload samples; the probe continues with recovery samples and reports the safety stop.

## Options

| Option | Meaning |
| --- | --- |
| `--samples <n>` | Baseline samples before any workload. Default 6. Range 1 to 60. |
| `--interval-ms <n>` | Sampling interval in milliseconds. Default 3000. Range 100 to 60000. |
| `--workload-seconds <n>` | Bounded CPU workload duration. Default 0 (disabled). Range 0 to 60. |
| `--recovery-samples <n>` | Samples after the workload. Default 2. Range 0 to 20. |
| `--self-test` | Check native structure layouts and pure Celsius conversions, then exit. |
| `--help` | Show usage. |

## Output interpretation

- `thermalZone.counter=available` means the PDH counter set and at least the `Temperature` counter opened. A later `thermal=unavailable` sample preserves the PDH failure text.
- `zone name=...` is an ACPI thermal zone instance. It is not a CPU package, core, die, Tctl, or Tdie reading.
- `temperature=...K/...C` converts the documented Kelvin counter. `highPrecision=...tenthsK/...C` converts the observed tenths-Kelvin high-precision counter.
- `passive=...%` and `throttle=...` are the documented passive-limit and throttle-reason counters. They describe the thermal zone, not a CPU package sensor.
- `levelZero.runtime=available` means the Level Zero loader initialized. `levelZero.device[n] ... temperatureSensors=0` means the runtime exposed no temperature sensor for that device; it is an unsupported capability, not a zero temperature.
- `levelZero.sensor[n] ... type=...` is a documented Sysman sensor type. A hotspot, memory, board, or composite reading must not be presented as GPU core temperature.
- `summary ... readLatencyMs=...` measures the PDH read path per sample. `processCpuMs` and `workingSetDeltaBytes` describe the probe process for the whole run; the workload dominates the CPU value.

## Evidence and limits

Sanitized runtime observations are in [evidence/runtime-evidence.txt](evidence/runtime-evidence.txt). The tested environment was one Intel UHD Graphics iGPU on an Intel Core i7-10510U laptop, Windows 11 24H2 x64, normal user, with Intel graphics driver 30.0.101.1338 and Level Zero loader 1.7.4. NVIDIA and AMD runtimes and hardware were absent.

The ACPI thermal zone changed in response to a bounded CPU workload, but that observation does not prove that the zone is a CPU package sensor. `MSAcpi_ThermalZoneTemperature` had no instances, and `Win32_TemperatureProbe` had no instances; Microsoft documents that WMI does not populate `Win32_TemperatureProbe.CurrentReading`. No independent CPU package or GPU core reference was available.

Intel Level Zero enumerated the expected Intel device (`0x8086`/`0x9B41`) but reported zero temperature sensors, and also zero frequency, power, engine, and memory Sysman components. The result is specific to the installed driver and hardware, not a claim about all Intel systems.

The same PDH provider can be queried through `Get-Counter`; that is a same-source consistency check, not independent verification.

## Safety, privacy, and cleanup

- The probe runs as a normal user and does not request elevation.
- It does not install, load, or unload a driver or service. The Level Zero loader is an already-installed vendor runtime.
- It does not change thermal, fan, clock, voltage, or power settings.
- It does not print a user name, machine name, adapter LUID, device UUID, serial number, process inventory, or local absolute path.
- The PDH query is closed on disposal. Level Zero has no shutdown API in the exercised path; the loader stays loaded until the probe process exits. No registry or file changes are made.
- The `ZES_ENABLE_SYSMAN` setting is process-local and is not persisted.

## References

- Microsoft: [Examples, requirements, and diagnostics](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/examples--requirements-and-diagnostics) — thermal-zone performance counters and temperature in degrees Kelvin.
- Microsoft: [Using the PDH functions to consume counter data](https://learn.microsoft.com/en-us/windows/win32/perfctrs/using-the-pdh-functions-to-consume-counter-data).
- Microsoft: [`Win32_TemperatureProbe`](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-temperatureprobe) — current implementations do not populate `CurrentReading`.
- Intel: [Level Zero Sysman temperature](https://oneapi-src.github.io/level-zero-spec/level-zero/latest/sysman/api/apis/temperature.html) — `zesTemperatureGetState` returns degrees Celsius and documents the sensor types.
- Intel: [oneAPI Level Zero loader](https://github.com/oneapi-src/level-zero) — MIT-licensed loader.
- LibreHardwareMonitor: [repository](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) — source review only; the CPU package path uses a PawnIO kernel driver and was not executed.
- NVIDIA: [NVML API Reference Guide](https://docs.nvidia.com/deploy/nvml-api/index.html).
- AMD: [ADLX performance monitoring](https://gpuopen.com/manuals/adlx/adlx-sdk-references/adlx-interfaces/performance-monitoring/).
- [Issue #30](https://github.com/babo-jeonguk/BaboJUPulse/issues/30) and the current [system metric ADRs](../../docs/adr/0004-system-metric-sources.md).
