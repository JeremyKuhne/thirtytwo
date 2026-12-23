# CPU Monitor: Native AOT graph validation

This Windows x64 sample displays real aggregate CPU utilization and Intel CPU
package temperature in separate Direct2D graphs, alongside compact previews.
Temperature requires an already installed, running
[PawnIO driver](https://pawnio.eu) and suitable privileges. The application never
installs a driver, starts a driver service, or substitutes synthetic temperatures
for missing measurements.

**Real package-temperature collection is validated on the test machine.**
After installation through official PawnIO 2.2.0 setup, the elevated published
probe read 36 C on the Intel Core Ultra 7 270K Plus. The unelevated probe reported
`ElevationRequired`. Other hardware and driver configurations still require
their own validation.

## Build and publish

From the repository root:

```powershell
pwsh -File eng\Get-CpuMonitorSensorModule.ps1
dotnet publish src\samples\CpuMonitor\CpuMonitor.csproj --configuration Release --framework net11.0-windows --runtime win-x64 --output artifacts\publish\CpuMonitor
.\artifacts\publish\CpuMonitor\CpuMonitor.exe
```

The sample targets both `net10.0-windows` and `net11.0-windows`, so publishing
requires an explicit `--framework`. If the Native AOT link step reports that
`vswhere.exe` is not recognized, add
`%ProgramFiles(x86)%\Microsoft Visual Studio\Installer` to `PATH`.

The acquisition script verifies the official module-release archive's pinned
SHA-256 digest. It downloads the signed module, its license, and corresponding
source, **not the kernel driver or an installer**.
Ordinary solution builds do not require these downloads; publishing this sample
requires all three sensor-module artifacts.

Keep the published files together:

- `CpuMonitor.exe`: self-contained Native AOT application.
- `IntelMSR.bin`: separately replaceable, signed PawnIO module.
- `PawnIO-Modules-COPYING.txt`: module license.
- `PawnIO-Modules-Source.zip`: corresponding module source.

The sample uses normal culture support, not invariant globalization.

## Live telemetry and temperature prerequisites

- Utilization uses Windows `GetSystemTimes` across processor groups. Kernel
  time already includes idle time; utilization subtracts idle from the measured
  kernel-plus-user interval. The first reading is explicitly unavailable until
  a complete interval exists.
- Temperature uses read-only `DeviceIoControl` requests to PawnIO, loading the
  official signed `IntelMSR` module. There is no managed monitoring SDK dependency.
- The provider currently supports Intel CPUs advertising package thermal
  management in CPUID leaf 6. CPUID detects support; it does not read temperature.
- The reader pins its worker temporarily to group 0, logical processor 0 and
  restores the prior affinity in `finally`. On multi-socket machines this is
  that processor's package, not the maximum across every package.
- It reads `IA32_TEMPERATURE_TARGET` (`0x1A2`) and
  `IA32_PACKAGE_THERM_STATUS` (`0x1B1`). Temperature is the reported TjMax minus
  the digital thermal readout. Invalid readings and a missing TjMax produce
  explicit unavailable/error status; no assumed 100 C default is used.
- Only those two MSR addresses and the fixed `ioctl_read_msr` function are
  exposed by the sample. No register-write operation is implemented.

Missing driver, missing module, access denial, unsupported hardware, and read
failures have distinct visible status. Utilization keeps working independently.
After a prerequisite changes, select **Retry live sensors**.

The **Relaunch as administrator** button explains the request and invokes the
Windows UAC flow. It does not install PawnIO. Canceling consent or failing startup
leaves the original open. The confirmation works only when the elevated process
runs as the same user; if UAC asks for a different administrator's credentials,
the replacement can't confirm and the original stays open. The elevated process preserves mode, theme, culture,
custom colors, and sampling state. The original closes only after the actual
replacement process confirms startup over a random, current-user-only named pipe.
An already elevated instance cannot enter a relaunch loop.

## Graph validation

The mode selector separates real measurements from explicitly labeled synthetic
and replay data:

- Synthetic live values, with stop/resume sampling.
- Static timestamped history and evenly spaced samples.
- Overlapping series and translucent areas.
- Stacked areas.
- Logarithmic scaling.
- Missing samples and broken lines/areas.

Theme, culture, and custom-color changes preserve retained history. Hover is
enabled, current values are visible, and both full and compact graphs are shown.
High Contrast follows Windows settings; the sample does not change those settings.

To check High Contrast:

1. Start the sample with `--mode MultiSeries --custom-colors`.
2. Press Left Alt+Left Shift+Print Screen and confirm the Windows prompt, or
   choose a theme in Settings > Accessibility > Contrast themes.
3. Check that lines, text, grid, and hover are readable in the theme's colors and
   that dash styles still tell the series apart.
4. Turn the contrast theme off and check that the custom colors return without
   losing history.

## Bounded diagnostics

These commands produce new JSON files; an existing report is not overwritten.
Run them from the repository root:

```powershell
.\artifacts\publish\CpuMonitor\CpuMonitor.exe --probe --report artifacts\cpu-probe.json
.\artifacts\publish\CpuMonitor\CpuMonitor.exe --smoke-test --report artifacts\cpu-smoke.json
.\artifacts\publish\CpuMonitor\CpuMonitor.exe --run-seconds 3 --report artifacts\cpu-live.json
```

`--probe` reads actual utilization and attempts real temperature without opening
the UI. `--smoke-test` paints every deterministic mode in the published binary,
switches application themes, changes culture/colors without discarding history,
and queries graph metadata through a native accessibility client.
Neither mode captures the desktop.

`--run-seconds` runs the real UI/message loop, collection, dispatcher updates,
rendering, and bounded shutdown. It accepts 2 through 60 seconds. Optional
`--mode`, `--theme`, `--culture`, `--custom-colors`, and `--paused` select the
initial interactive state. The culture selector supports `en-US`, `fr-FR`,
and `de-DE`.

## Validation evidence and limits

On an Intel Core Ultra 7 270K Plus / Windows build 26300:

- Release Native AOT publishing completed without warnings.
- The published probe measured real utilization after an unavailable baseline.
- All seven deterministic graph modes and native accessibility queries passed.
- A three-second published live run collected three frames and exited cleanly.
- Before driver installation, temperature reported `DriverMissing`.
- After the user completed official PawnIO 2.2.0 setup, the driver was running
  with a valid Microsoft Windows Hardware Compatibility Publisher signature.
- The unelevated probe reported `ElevationRequired`. After UAC approval, the
  elevated published probe reported an actual 36 C package temperature:
  TjMax 105 C minus digital readout 69 C.
- Unit tests cover counter arithmetic, temperature decoding, request framing,
  configuration preservation, canceled/failed process launch, and readiness
  message/process verification without requesting UAC.

Commands executed:

```powershell
# Passed: Native AOT publish, no warnings.
dotnet publish src\samples\CpuMonitor\CpuMonitor.csproj --configuration Release --framework net11.0-windows --runtime win-x64 --output artifacts\publish\CpuMonitor

# Passed: 190 focused tests on each target framework.
dotnet test --project src\thirtytwo_tests\thirtytwo_tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~Windows.Controls.CpuMonitor|FullyQualifiedName~Windows.Controls.Graph" --report-trx

# On each target framework: 765 passed, 1 manual skip, 6 existing desktop-capture failures.
dotnet test --project src\thirtytwo_tests\thirtytwo_tests.csproj --configuration Release --no-build --no-restore --report-trx
```

The interactive relaunch-button/readiness-handshake flow, clean-machine execution
without an installed .NET SDK/runtime, and multi-monitor/High Contrast visual checks
remain unverified. The
[specification](../../../docs/graph-control-specification.md) has the performance
measurements and accepted exceptions. The elevated probe
was launched directly through Windows UAC, not through the sample's relaunch button.
Desktop screenshot-based tests elsewhere in the repository may fail when RDP is
disconnected; they are not used as evidence for this sample's graph output.

## Third-party component

The sample's original code is MIT-licensed. `IntelMSR.bin` is from
[PawnIO.Modules 0.2.11](https://github.com/namazso/PawnIO.Modules/releases/tag/0.2.11),
copyright namazso and contributors, licensed under LGPL-2.1-or-later.
Its full source archive and license accompany published output. The signed
module is not embedded in or statically linked into the executable.

PawnIO itself is an independently installed kernel component with its own
[license and device-IO-control exception](https://github.com/namazso/PawnIO).
No PawnIO driver or CPUID SDK binary is distributed by this sample.
