# GraphControl specification

Status: agreed feature requirements and design, with the implementation status
and performance measurements so far. Not every acceptance check is complete.

## Implementation status

The control, presentation layer, and basic accessibility metadata are implemented:

- [GraphOptions](../src/thirtytwo/Controls/Graph/GraphOptions.cs),
  [GraphRange](../src/thirtytwo/Controls/Graph/GraphRange.cs), and
  [GraphFrame](../src/thirtytwo/Controls/Graph/GraphFrame.cs) define history and
  axis contracts.
- Internal [GraphHistory](../src/thirtytwo/Controls/Graph/GraphHistory.cs) owns
  copied circular storage with atomic input validation and reconfiguration.
- Internal [GraphMapping](../src/thirtytwo/Controls/Graph/GraphMapping.cs)
  implements viewport positioning, visible-domain range resolution, and
  finite linear/logarithmic normalization.
- [GraphControl](../src/thirtytwo/Controls/Graph/GraphControl.cs) exposes configure,
  append, replace, clear, settings snapshots, and current values. It enforces
  creating-thread access before and after message-loop startup.
- [GraphSeriesOptions](../src/thirtytwo/Controls/Graph/GraphSeriesOptions.cs)
  supplies stable series keys, names, line/fill visibility, colors, opacity,
  stroke widths, dash styles, units, and value formatting.
- [GraphGeometry](../src/thirtytwo/Controls/Graph/GraphGeometry.cs) reduces
  aligned frames by physical pixel, preserves extrema and gaps, and clips in
  double precision before converting coordinates for Direct2D.
- [Native rendering](../src/thirtytwo/Controls/Graph/GraphControl.Rendering.cs)
  caches line/area paths, draws overlapping and stacked plots, handles DPI and
  target recreation, follows theme changes, and suppresses fills in High Contrast.
  Data refresh requests coalesce with a one-shot deferred repaint.
- [Presentation](../src/thirtytwo/Controls/Graph/GraphControl.Presentation.cs)
  caches DirectWrite layouts for optional titles, captions, range/tick labels,
  horizontal endpoints, legends, and current values. Small controls suppress
  optional bands before shrinking the plot. Elision preserves Unicode text
  elements, and GDI font metrics are converted from physical pixels to DIPs.
- [GraphFormatting](../src/thirtytwo/Controls/Graph/GraphFormatting.cs) applies
  culture, units, time zones, custom formatters, and explicit missing/domain
  status consistently. [GraphTicks](../src/thirtytwo/Controls/Graph/GraphTicks.cs)
  supplies finite linear and logarithmic major ticks to labels and the grid.
- [Hover inspection](../src/thirtytwo/Controls/Graph/GraphControl.Hover.cs)
  uses binary searches over raw retained frames, favors newer frames on ties,
  and recomputes after rollover. Its cached, non-activating popup stays within
  the pointer monitor's work area and follows that monitor's DPI.
- [Accessibility](../src/thirtytwo/Controls/Graph/GraphControl.Accessibility.cs)
  exposes name, description, and read-only chart semantics through an MSAA
  provider. Native accessibility-client tests verify the returned metadata and
  unavailable state after disposal; no live values or historical point tree is
  exposed.
- Tests cover the foundation, geometry, theme colors, real HWND painting, target
  recreation, native input validation, parent destruction, and deferred updates.
  [Offscreen rasterization tests](../src/thirtytwo_tests/Controls/GraphRasterizationTests.cs)
  check actual Direct2D software-rendered pixels for strokes, translucent fills,
  and missing-data gaps without desktop screenshot capture.

The [Native AOT CPU-monitor sample](../src/samples/CpuMonitor/README.md) is
implemented with real utilization, native read-only PawnIO Intel package
temperature interop, explicit elevated relaunch, and seven deterministic
validation modes. Publishing and the published binary's graph/accessibility
smoke checks and bounded live sampling run have succeeded.

Real package-temperature collection has succeeded on the Intel Core Ultra 7
270K Plus / Windows build 26300 after the user installed signed PawnIO through
official 2.2.0 setup. The unelevated probe reported `ElevationRequired`; the
UAC-elevated published probe read 36 C (TjMax 105 C minus digital readout 69 C).
The interactive relaunch-button/readiness flow, clean-machine runtime
independence, and native High Contrast/multi-monitor visual checks remain pending.
Performance is accepted with the exceptions listed under
[Performance targets](#performance-targets); the paint pauses described there
still need to be checked outside Remote Desktop. This is not a completed V1 feature.

## Purpose and scope

Add a native HWND-based `Windows.GraphControl` to the core thirtytwo library.
It renders live telemetry and static numeric history with Direct2D, using the
Task Manager Performance graph as its visual reference: a thin line, translucent
area, subdued grid, rectangular border, and newest data at the right.

The control supports:

- Timestamped and evenly spaced sample-based horizontal axes.
- Multiple overlapping lines, optional area fills, and stacked areas.
- Fixed or automatic linear and base-10 logarithmic vertical scales.
- Optional titles, axis labels, legend, and current values.
- Full-size graphs and compact sidebar sparklines.
- Runtime application/system theme changes, High Contrast, and DPI changes.
- Optional hover inspection without editing or navigation.
- Culture-aware formatting and caller-defined units.

The screenshot establishes visual direction, not a pixel-identical contract.
The control does not reproduce Task Manager's sidebar, statistics panel,
hardware discovery, or performance counters.

### Out of scope for version 1

WinUI hosting, data collection inside the control, background producer queues, shared external data
models, disk persistence, pan/zoom, pause/resume, selection, editing, clickable
legends, clipboard/export, graph-image export, smoothing, step interpolation,
multiple vertical axes, signed stacks, logarithmic stacking, percentage-normalized
stacks, and per-point keyboard or screen-reader navigation.

There is no sampling timer or continuous scrolling animation. Applications own
sampling and dispatch updates to the control's UI thread.
The V1 validation sample owns real CPU utilization and temperature collection,
including an explicit elevated-relaunch flow when temperature access requires it.

## Repository integration

The implementation must build on existing mechanisms rather than introduce a
second window, dispatch, or theme framework:

| Concern | Existing integration point |
| --- | --- |
| Native custom child control | [CustomControl](../src/thirtytwo/Controls/CustomControl.cs) |
| Direct2D activation | [Window.Features.EnableDirect2d](../src/thirtytwo/Window.Features.cs) |
| Paint, resize, target recreation, DPI callbacks | [Window](../src/thirtytwo/Window.cs) |
| Direct2D drawing and native error handling | [RenderTarget](../src/thirtytwo/Win32/Graphics/Direct2D/RenderTarget.cs) |
| DirectWrite text and theme-aware brush precedent | [TextLabelControl](../src/thirtytwo/Controls/TextLabelControl.cs) |
| Resolved theme and semantic palette | [ApplicationColorState](../src/thirtytwo/ApplicationColorState.cs), [ApplicationColorPalette](../src/thirtytwo/ApplicationColorPalette.cs) |
| UI-thread updates | [Dispatcher contract](dispatching.md) |
| Accessibility foundations | [Accessibility](../src/thirtytwo/Accessibility) |

Target the repository's existing `net10.0-windows`, `net11.0-windows`, and x64
configuration. Preserve
the core library's trimming and Native AOT compatibility. No WinUI or third-party
charting dependency is required.

## Defaults and presentation

The default configuration is:

| Setting | Default |
| --- | --- |
| Horizontal mode | Timestamped |
| Visible time | 60 seconds |
| Visible sample slots in sample mode | 60 |
| Storage capacity | 600 frames |
| Series | One cyan solid line with translucent fill |
| Plot mode | Overlapping series |
| Vertical scale | Linear, fixed 0 through 100 |
| Presentation | Full |
| Annotations | Hidden until configured |
| Hover inspection | Off |
| Input focus | No tab stop; hover does not acquire focus |
| Culture | Current culture, unless explicitly supplied |

`Full` enables the grid and border. `Compact` disables grid and annotations by
default, retaining the line, optional fill, and border. Presets select initial
settings; they do not prevent subsequent explicit customization.

Titles, axis labels, legend, and current values are independently optional.
All series share one vertical axis and must have compatible units. A title
occupies the top band; an axis caption/range can occupy the band above the plot;
horizontal endpoint labels appear below it; the legend/current values follow
below those labels. Hidden bands consume no space.

The default line is 1 DIP wide with 20% fill opacity. Full-mode grid divisions
target approximately 48 DIPs horizontally and 40 DIPs vertically, adapting to
available space. Render a quiet grid with a more prominent border and series.
Line segments are straight; do not generate spline overshoot.

Layout uses device-independent sizes internally, converting the HWND's physical
client bounds at the boundary. Align thin grid/border strokes to device pixels.
Text follows the control's font, not a hardcoded Task Manager font.

When space is insufficient, elide titles/legend text and suppress colliding tick
labels before shrinking the plot. A zero-sized plot draws no geometry and does
not throw. Do not silently hide series because the control is small.

## Data contract

### Ownership and updates

The control owns bounded in-memory history. All public instance access, except
inherited members explicitly documented as thread-safe, belongs to its owning UI
thread. Check affinity even before a Dispatcher has been associated; requiring
an active message loop must not prevent construction-time configuration.
Wrong-thread graph access throws `InvalidOperationException`. `Dispose` is the
exception: from another thread it waits for the UI thread to destroy the window.

Background collectors batch updates and use the existing Dispatcher. The control
does not add a queue, retain caller-owned arrays, or take ownership of collectors.
Single-frame and batch append operations copy values before returning.

A frame contains one horizontal position and one nullable `double` per configured
series, in series order. This shared frame boundary makes stacks deterministic.
Applications align independently sampled sources; the graph does not resample
them automatically.

### Horizontal positions

- **Time mode:** every frame supplies a `DateTimeOffset`. Compare instants in UTC;
  timestamps must strictly increase across and within append operations.
  Duplicate or out-of-order instants are rejected. Formatting may use the selected
  culture/time-zone policy without changing position calculations.
- **Sample mode:** timestamps are absent; the control assigns increasing logical
  indices starting at zero. Each frame occupies one equally spaced slot.
  Clearing or replacing data resets those indices.
- Mode changes require empty history. Changing series count/order also requires
  empty history. Styling and names may change without discarding history.

In time mode, the newest frame anchors the right edge, and the left edge is
`newest - VisibleDuration`. In sample mode, the newest frame anchors the final
slot, and the left edge is `newestIndex - (VisibleSampleCount - 1)`.
Require a positive duration and at least two visible sample slots.

Partial history leaves empty space at the left; it is not stretched to fill the
plot. Static replacement uses the same viewport rules. Applications select the
duration/count needed to show their static dataset.

Only arriving data advances the viewport. If sampling stops, the graph remains
stationary. Changing layout, scale, or viewport settings can redraw existing data
but does not advance its time anchor.

### Retention and replacement

- Capacity is a positive frame count, independent of the visible duration/count.
- Appending beyond capacity discards the oldest complete frames, not individual
  series values. A batch larger than capacity retains its newest frames, after
  validating the entire batch.
- Reducing capacity immediately retains only the newest frames.
- Replacement validates the entire input, copies the newest capacity frames, and
  atomically replaces history. An empty replacement clears it.
- Validation failure leaves history, current values, indices, and viewport
  unchanged. Empty append batches are no-ops.
- No on-disk retention or unbounded update backlog is permitted.

### Values, gaps, and invalid input

`null` means missing. It breaks a line and its fill; it never becomes zero.
Reject NaN and positive/negative infinity, mismatched series counts, invalid
ranges, nonpositive capacity/duration, and nonfinite style parameters.

Unstacked linear graphs accept signed finite values. Filled areas extend to zero,
clamped to the visible vertical range. Fixed ranges clip geometry, not stored
values; hover and current-value labels still report original values.

For logarithmic graphs, finite zero/negative values are retained but rendered as
gaps and excluded from auto-ranging. Hover/current-value labels report the raw
value with an indication that it is outside the logarithmic domain. Use the
visible lower bound as the fill baseline, never zero.

Stacks accept only nonnegative finite values or nulls, and require a linear
axis. A missing member breaks the entire stack at that frame. Stack order is
series order, bottom to top; hover/current labels show individual values, not
cumulative heights. Include the total in stack hover feedback.

Reject cumulative stack overflow before accepting a frame. Validate arithmetic
used for lengths, capacities, positions, and allocation sizes. Finite extreme
values must not produce nonfinite device coordinates or undefined native calls.
Do not treat arithmetic overflow as an empty graph.

## Vertical scales

Fixed ranges require finite `minimum < maximum`; logarithmic bounds must also be
positive. Auto-ranging considers visible, renderable raw values, not downsampled
geometry. Include boundary-crossing line segments when determining the visible
extent.

- Linear auto-range includes zero and rounds outward to 1/2/5 times a power of
  ten. A wholly zero or empty domain uses 0 through 1.
- Stacked auto-range considers cumulative totals, starting at zero.
- Logarithmic auto-range rounds outward to powers of ten. A single exact power
  of ten receives a decade on either side where representable. An empty valid
  domain uses 1 through 10 and displays a no-plottable-data state.
- For extreme finite inputs where rounded bounds are not representable, use
  finite enclosing bounds without outward rounding.

Auto-range expands on the update that introduces an extremum and contracts when
that extremum leaves the visible domain or is removed. No smoothing, delay,
animated transitions, or retained offscreen extrema.

Linear ticks follow the rounded intervals; logarithmic major ticks are powers
of ten. Suppress overlapping labels. Enabling stacking and logarithmic scaling
together is a configuration error, not an implicit mode switch.

## Formatting and annotations

Provide a control-level culture and per-series display name, unit, numeric format,
and optional value formatter. Provide horizontal/timestamp formatting hooks.
Callbacks receive the relevant raw value/position and culture; units are appended
by the default formatter, not appended again to custom formatter output.

Use the same value-formatting rules for legend values, current-value labels,
hover, and visible range labels where applicable. Axis formatting is separate
from per-series formatting because the vertical scale is shared.
Timestamp labels default to local time; allow explicit UTC or a supplied
`TimeZoneInfo`. Elapsed viewport endpoint labels need not use wall-clock time.

The current value is the newest frame's value, not the last nonmissing value.
Show a localized unavailable marker for null. A stopped stream does not invent
freshness or a stale-data warning.

The implemented options capture the UI thread's current culture when configured
if `Culture` is null, and freeze an explicitly supplied mutable culture.
`AxisValueFormatter`, `TimestampFormatter`, `SampleIndexFormatter`, and
`ElapsedTimeFormatter` provide axis/position hooks; each series has a
`ValueFormatter`. Timestamp hooks receive the instant converted to `TimeZone`;
time-axis endpoints default to elapsed seconds rather than wall-clock labels.
Status strings are caller-localizable through `UnavailableText`, `LogDomainText`,
`TotalText`, and `NoDataText`; their built-in defaults are English.

Formatters run on the UI thread and must be fast and non-reentrant. Propagate
formatter failures through the repository's established managed/native callback
error path; do not silently substitute plausible numeric text. A failed
formatter must still end the native drawing batch so a corrected configuration
can render successfully afterward.

## Hover behavior

Hover is opt-in and does not change focus, selection, data, or viewport.
Within the plot, choose the nearest actual visible frame by horizontal position;
ties choose the newer frame. Do not interpolate a synthetic value.

Draw a crosshair at that frame and show timestamp/index, series names, units,
raw values, and missing/domain status. Tooltip text uses the same culture and
formatters as annotations. Tooltip colors must follow the resolved theme too.
Keep feedback inside the relevant monitor work area.
Elide overlong lines and mark omitted lines with `...` when the entire feedback
cannot fit on that monitor; do not grow the popup beyond the work area.

Hover resolves against retained raw data even when rendering is downsampled.
Hide feedback on pointer leave, empty history, disabled hover, destruction, or a
layout change that eliminates the plot. Recompute it after data changes; never
retain a reference into an overwritten history slot.

## Themes and accessibility

Follow `Application.ColorMode` and `Application.CurrentColorState`; do not
independently probe registry theme settings or add a per-control color mode.
Handle `OnColorModeChanged` for existing HWNDs, including explicit application
Light/Dark changes and system preference changes.

Resolve background, text, grid, border, crosshair, and tooltip colors from the
application palette plus graph-specific derivation. Use paired cyan defaults
that remain visible in both light and dark modes. Additional default series
colors must remain distinguishable; dash styles and textual names provide
non-color cues.

Outside High Contrast, callers may override all graph color roles and each
series' color, fill opacity, stroke width, and dash style. Theme changes update
unspecified roles while preserving overrides.

High Contrast takes precedence over every color override:

- Use resolved system foreground/background colors and readable text.
- Disable translucent fills, including stacked fills, but retain stacked
  boundary lines at their cumulative positions.
- Distinguish series by dash pattern and textual names.
- Preserve caller overrides for restoration when High Contrast is disabled.

Default semantic text must meet a 4.5:1 contrast target; series strokes and the
crosshair must meet 3:1 against the plot background. The decorative grid need
not meet the stroke target. Arbitrary caller colors cannot guarantee contrast;
document that responsibility.

Version 1 exposes an accessible name and description through the existing
accessibility infrastructure and exposes no editing/invocation action.
Painted labels alone are not evidence of an accessible name: verify the name
and description with an actual accessibility client.
`AccessibleName` falls back to `Title` when empty. Metadata changes raise native
accessibility notifications. The V1 provider has no edit/default action and no
per-series or per-point children.

Current values can be visibly displayed without hover. Rich series/value
providers, per-point navigation, and live announcements are deferred.
The sample must show textual current values, but applications may hide them
for compact graphs and supply equivalent surrounding text.

## Proposed public API

The core types and operations below are implemented but remain experimental.
Keep the API typed and small; avoid a mutable observable settings tree.
Use validated, copied settings snapshots and read-only views of current settings.

| Surface | Proposed responsibility |
| --- | --- |
| `GraphControl : CustomControl` | Native child control; normal bounds, styles, parent, and lifetime conventions; always enables Direct2D |
| `GraphOptions` | Horizontal mode, viewport, capacity, scale/range, plot mode, presentation/annotation settings, hover, culture/time zone, color-role overrides |
| `GraphSeriesOptions` | Stable key, name, unit, formatting, color, line/fill visibility, opacity, width, dash style |
| `GraphFrame` | Optional timestamp and read-only memory of nullable values; copied during ingestion |
| `GraphHorizontalMode` | Time or samples |
| `GraphPlotMode` | Overlapping or stacked |
| `GraphScale` | Linear or logarithmic |
| `GraphPresentation` | Full or compact preset |
| `GraphRange` | Typed fixed bounds or automatic range |

Core operations:

```csharp
void Configure(GraphOptions options, ReadOnlySpan<GraphSeriesOptions> series);
void AppendFrame(DateTimeOffset timestamp, ReadOnlySpan<double?> values);
void AppendFrame(ReadOnlySpan<double?> values);
void AppendFrames(ReadOnlySpan<GraphFrame> frames);
void ReplaceFrames(ReadOnlySpan<GraphFrame> frames);
void Clear();
```

The timestamp overload is valid only in time mode; the other single-frame
overload is valid only in sample mode. Batch frames require timestamps in time
mode and absent timestamps in sample mode. `Configure` atomically validates
settings against each other and retained data, including stack restrictions.
Require at least one series. Configuration starts with the defaults above.
Each series has a required nonempty `Key`, unique with ordinal comparison.
Retained history prevents changes to these keys or their ordering. Display names
and styles can change without altering identity; the initial default series key
is `value`. `ShowLine` and `ShowFill` affect drawing, not stacking or auto-range
membership.

Supply `AccessibleName` and `AccessibleDescription`, reusing inherited surface
if available rather than adding duplicate concepts. Expose read-only frame
count and current values for application integration, without exposing writable
history buffers. A general history-query API is not required in v1.

Use `ArgumentNullException`, `ArgumentException`,
`ArgumentOutOfRangeException`, `InvalidOperationException`, and
`ObjectDisposedException` as appropriate. Do not silently clamp invalid settings,
switch modes, drop invalid frames, or accept mutation after disposal.

## Rendering and lifetime design

Use bounded circular storage shared by all series, separate from the render
geometry. Cache viewport/layout results and reusable DirectWrite layouts where
appropriate. Derive geometry only for the visible domain, retaining immediate
boundary neighbors for clipping.

For dense data, bucket by physical horizontal pixel and preserve first, last,
minimum, and maximum in original order. Never bridge null/domain gaps during
reduction. Compute stacks at aligned raw frames before reducing cumulative
boundaries; preserve their order and do not invent crossing stack bands.
Reduce overlapping series independently. Reduce stacks at shared positions: when
four raw frames cannot cover every boundary's extrema in a pixel column, place
the minima and maxima at shared positions within that column.

Fill smooth areas with antialiased paths. Fill jagged areas, and dense areas whose
edge is covered by a solid line, with aliased target-dependent meshes; Direct2D
path tessellation is prohibitively slow for jagged shapes.
Constant-density raw scans on every pointer movement are not acceptable.

Normal painting should scale with visible pixel width and series count, using
cached geometry between data/viewport changes. If pathological gap density
requires more work to preserve discontinuities, correctness takes precedence;
include that case in performance measurements.

Layer background, grid, fills, series strokes, border, text, and hover in that
order. Clip plot geometry to the plot rectangle. Render text with DirectWrite.
Add only missing Direct2D projection/wrapper support needed for paths, clipping,
and dash styles, following existing CsWin32 and ownership conventions.

Use the base window's paint lifecycle rather than nesting `BeginDraw`/`EndDraw`.
Recreate target-dependent brushes/resources in `RenderTargetCreated`; preserve
history and configuration through `D2DERR_RECREATE_TARGET`. Ensure another paint
is requested after recreation even if no sample arrives.

Invalidate cached layout on resize, DPI, font, annotation, and formatting changes;
invalidate geometry on data/viewport/scale changes. Re-resolve colors on theme
changes. Release native resources deterministically on disposal, including
hover resources and any scheduled refresh callback.

Coalesce data updates and limit data-driven paints to 30 per second. A one-shot
deferred invalidation may enforce that cap and must flush the final pending
update even if sampling stops. This is not a sampling/scrolling timer. Native
exposure, resize, theme, and DPI paints are not suppressed by this throttle.
Occluded/minimized graphs retain bounded data but do not continuously redraw.

Direct2D is required. Native failures other than recoverable target loss follow
the existing explicit failure path; there is no silent GDI fallback.
Hardware acceleration is preferred, but Direct2D software rendering remains
valid. Avoid unrelated changes to the common rendering infrastructure.

## Acceptance criteria and validation plan

These are the required checks. The implementation status above lists the ones
that remain, and [Performance](#performance-targets) reports the measurements.

### Deterministic behavior

Unit tests must cover:

- Time/index mapping, UTC-equivalent timestamp ordering, strict duplicates,
  empty/partial history, exact viewport endpoints, and clipped boundary segments.
- Capacity rollover, shrinking, oversized batches, replacement copying, clear,
  stable series ordering, and caller buffer mutation after ingestion.
- Atomic rejection of an invalid final frame in a batch and invalid configuration.
- Null gaps, nonfinite rejection, signed linear values, log-domain gaps,
  missing stack members, cumulative overflow, and extreme finite bounds.
- Fixed clipping; auto-range expansion/contraction; constant/empty domains;
  raw extrema surviving reduction; no crossing stack bands or bridged gaps.
- Culture, units, custom formatter output, time zones, missing markers,
  callback errors, and current values after a newest null.
- Wrong-thread access, construction-time configuration, disposal, and cancellation
  of pending refresh work.
- Throttle coalescing, a final update with no subsequent arrivals, and no movement
  or recurring timer work when data stops.

### HWND, graphics, and accessibility

Integration/manual checks must cover:

- Full and compact graphs in Light, Dark, System, and High Contrast, including
  live transitions with existing windows and restoration of custom overrides.
- 100%, 150%, and 200% DPI, movement between monitors, font changes, resize,
  tiny/zero bounds, occlusion, and restore.
- Stable border/grid alignment, clipped fill, readable text, configured dash
  styles, and the required semantic text/stroke contrast measurements.
- Nearest-raw-frame hover after reduction, null/log status, pointer leave,
  rollover while hovered, tooltip theme and work-area placement, and no focus
  acquisition.
- Forced target recreation with no data loss, no stale brushes, and a repaint
  even without another data update.
- Accessible name/description observed by a real accessibility client; no
  misleading editable/invokable semantics.
- Repeated create/destroy and theme/target recreation without growing retained
  managed storage or native resource counts.

Use deterministic datasets and reviewed reference images for visual checks.
Do not require pixel-identical text across Windows/font/driver versions.
Publish and run the validation sample as a trimmed Native AOT executable before
declaring the feature done; a normal managed build is not sufficient.

### Performance targets

| Scenario | Required workload |
| --- | --- |
| Typical | 8 series, 1 frame/second, 60-second viewport |
| Large graph stress | One 1200 x 600-DIP graph, 8 series, 100 frames/second, 10-minute history: 60,000 frames / 480,000 values |
| Stress viewports | 10 seconds, 60 seconds, and 10 minutes |
| Dashboard | 16 compact graphs, 2 series each, 10 frames/second, 60-second history; use 120 x 48-DIP controls |

At 100% DPI on a recorded reference machine:

- Large graph: p95 combined UI-thread ingestion, geometry/layout, and paint CPU
  time is at most 8 ms per data-driven refresh.
- Dashboard: p95 combined CPU time for all controls in a refresh round is at most
  16 ms.
- Accepted exceptions to the 8 ms target: the 10-minute viewport with a gap in
  almost every pixel column, and with independent random noise. Measure and
  report both.
- Large graphs should sustain 30 data-driven paints/second.
- Accepted exceptions to that rate: 27-29 paints/second when the control paces
  itself, and lower rates with software rendering for independent random noise.
- No graph exceeds 30 data-driven paints/second.
- Retained history never exceeds capacity; update/geometry work must not create
  an unbounded queue or steadily growing memory after capacity is reached.

Measure in Release, without a debugger, after a 10-second warm-up, for at least
60 seconds, repeating each scenario three times. Record CPU, GPU, Windows build,
.NET version, rendering backend, dimensions, DPI, data/batch cadence, and
allocation/GC results. Include ingestion work between paints in the next refresh
measurement; do not report paint-only timings as total update cost.
Report every run's p95 and worst pause, not just an average across runs.

Exercise overlapping, stacked, logarithmic, and missing-data datasets separately.
Record hardware-accelerated and software results separately; qualify performance
claims by backend and machine. These targets are not an unmeasured guarantee for
every Windows device.

The agreed reference machine is an Intel Core Ultra 7 270K Plus running Windows
build 26300. Run the paced scenarios from the repository root; the defaults match
the warm-up, duration, and repetitions above. `--filter` selects scenarios,
`--renderer` forces `hardware` or `software` rendering, and `--pacing control`
leaves painting to the control's own refresh limit instead of painting every update:

```powershell
dotnet run --project thirtytwo.perf --configuration Release --framework net10.0-windows -- graph
```

#### Hardware rendering

Direct2D uses this machine's integrated Intel graphics by default, not its NVIDIA
RTX 5060 Ti. UI-thread CPU time on .NET 10.0.12 at 96 DPI, from a Release build
without a debugger, in a Remote Desktop session:

| Scenario | p95 per run (ms) | Worst refresh per run (ms) | Target (ms) |
| --- | --- | --- | --- |
| typical | 1.29 / 1.06 / 1.01 | 1.46 / 1.94 / 1.06 | 8 |
| dashboard | 7.47 / 7.60 / 7.22 | 10.40 / 9.39 / 10.82 | 16 |
| large-overlapping-10s | 2.60 / 2.54 / 2.55 | 4.41 / 3.93 / 4.00 | 8 |
| large-stacked-10s | 2.46 / 2.46 / 2.40 | 3.65 / 3.77 / 13.46 | 8 |
| large-logarithmic-10s | 2.58 / 2.42 / 2.43 | 3.96 / 3.07 / 3.73 | 8 |
| large-missing-10s | 2.32 / 2.35 / 2.35 | 3.81 / 3.79 / 3.60 | 8 |
| large-noise-10s | 2.60 / 2.58 / 2.56 | 9.35 / 4.05 / 3.80 | 8 |
| large-overlapping-60s | 3.15 / 3.19 / 3.24 | 4.78 / 4.52 / 4.95 | 8 |
| large-stacked-60s | 4.36 / 4.18 / 4.27 | 7.80 / 6.14 / 6.10 | 8 |
| large-logarithmic-60s | 3.10 / 3.22 / 3.66 | 11.51 / 4.30 / 4.75 | 8 |
| large-missing-60s | 4.18 / 3.82 / 3.61 | 4.81 / 4.66 / 10.32 | 8 |
| large-noise-60s | 7.50 / 7.59 / 7.57 | 9.02 / 9.34 / 12.74 | 8 |
| large-overlapping-600s | 4.28 / 4.22 / 4.36 | 6.11 / 5.90 / 6.65 | 8 |
| large-stacked-600s | 5.43 / 5.52 / 5.40 | 7.84 / 7.68 / 7.46 | 8 |
| large-logarithmic-600s | 4.41 / 4.54 / 4.40 | 6.38 / 6.44 / 6.07 | 8 |
| large-missing-600s | 7.25 / 7.18 / 7.24 | 11.21 / 11.53 / 11.53 | 8 |
| large-noise-600s | 10.13 / 12.34 / 12.43 | 13.59 / 19.10 / 13.33 | 8 |

Every scenario met its target except `large-noise-600s`, an accepted exception.
`large-missing-600s`, the other accepted exception, met the target in this run but
measured 8.1-10.6 ms p95 in earlier short runs. Retained history stayed at capacity.

CPU time doesn't include time that painting spends blocked. Some hardware-rendered
paints on this machine block for up to about 470 ms while using under 10 ms of CPU time.
In later runs that also recorded elapsed time, this happened in one of three
`large-overlapping-60s` runs and throughout every `dashboard` run, where the p95
elapsed time was 201-212 ms. The graph isn't the cause: a window without a graph
that draws a few lines with Direct2D blocks the same way. The software renderer
never did. Whether the Intel driver or Remote Desktop is responsible is unknown
until this is repeated at the machine's own display.

#### Software rendering

| Scenario | UI-thread p95 per run (ms) | Elapsed p95 per run (ms) | Process CPU per refresh (ms) | Paints/s |
| --- | --- | --- | --- | --- |
| typical | 0.66 / 0.58 / 0.58 | 2.7 / 2.6 / 2.6 | 19 / 18 / 18 | 1.0 / 1.0 / 1.0 |
| dashboard | 3.65 / 3.63 / 3.61 | 6.2 / 6.0 / 6.1 | 10 / 10 / 10 | 10.0 / 10.0 / 10.0 |
| large-overlapping-10s | 2.28 / 2.30 / 2.23 | 21.0 / 21.0 / 20.9 | 304 / 304 / 304 | 30.0 / 30.0 / 30.0 |
| large-stacked-10s | 2.70 / 2.68 / 2.70 | 7.2 / 7.2 / 7.2 | 64 / 64 / 64 | 30.0 / 30.0 / 30.0 |
| large-logarithmic-10s | 2.59 / 2.63 / 2.61 | 20.9 / 20.9 / 20.9 | 281 / 281 / 281 | 30.0 / 30.0 / 30.0 |
| large-missing-10s | 2.66 / 2.63 / 2.66 | 20.6 / 20.6 / 20.6 | 286 / 286 / 286 | 30.0 / 30.0 / 30.0 |
| large-noise-10s | 2.21 / 2.20 / 2.20 | 31.8 / 31.9 / 32.0 | 482 / 484 / 484 | 30.0 / 30.0 / 30.0 |
| large-overlapping-60s | 3.10 / 3.09 / 3.12 | 24.4 / 24.4 / 24.4 | 374 / 374 / 374 | 30.0 / 30.0 / 30.0 |
| large-stacked-60s | 5.16 / 5.13 / 5.19 | 10.1 / 10.2 / 10.2 | 77 / 78 / 77 | 30.0 / 30.0 / 30.0 |
| large-logarithmic-60s | 3.26 / 3.29 / 3.56 | 24.1 / 24.1 / 24.0 | 357 / 356 / 352 | 30.0 / 30.0 / 30.0 |
| large-missing-60s | 4.11 / 3.93 / 3.74 | 24.3 / 24.1 / 24.0 | 363 / 362 / 363 | 30.0 / 30.0 / 30.0 |
| large-noise-60s | 7.38 / 7.23 / 7.32 | 72.4 / 72.4 / 72.5 | 1028 / 1029 / 1031 | 14.7 / 14.7 / 14.7 |
| large-overlapping-600s | 4.25 / 4.25 / 4.45 | 25.9 / 25.9 / 25.9 | 377 / 377 / 376 | 30.0 / 30.0 / 30.0 |
| large-stacked-600s | 6.18 / 6.13 / 6.21 | 11.3 / 11.3 / 11.3 | 78 / 78 / 78 | 30.0 / 30.0 / 30.0 |
| large-logarithmic-600s | 4.49 / 4.49 / 4.52 | 25.4 / 25.4 / 25.4 | 359 / 359 / 359 | 30.0 / 30.0 / 30.0 |
| large-missing-600s | 7.30 / 8.89 / 7.34 | 27.5 / 28.4 / 27.6 | 363 / 360 / 363 | 30.0 / 30.0 / 30.0 |
| large-noise-600s | 10.61 / 10.70 / 10.75 | 93.7 / 93.9 / 94.2 | 1382 / 1381 / 1382 | 11.2 / 11.2 / 11.1 |

UI-thread CPU time is similar to hardware rendering and has the same accepted
exceptions; `large-missing-600s` exceeded 8 ms in one of three runs. The renderer
does most of its work on other threads: at 30 paints per second, most large
scenarios keep about 8-15 of the machine's 18 processor cores busy, while stacked
ones need about 2. `large-noise-60s` and `large-noise-600s` can't sustain 30
paints per second. Typical and dashboard workloads are light with either renderer.

#### Control refresh limit

These runs supply data as it becomes due and let the control decide when to paint.
Data arrives 100 times per second, or 10 for `dashboard`:

| Scenario | Hardware paints/s per run | Software paints/s per run |
| --- | --- | --- |
| large-overlapping-60s | 27.4 / 28.3 / 28.3 | 28.5 / 28.5 / 28.6 |
| large-missing-600s | 27.9 / 28.5 / 28.6 | 27.8 / 27.7 / 27.7 |
| large-noise-600s | 27.6 / 28.8 / 28.8 | 11.2 / 11.2 / 11.2 |
| dashboard (slowest graph) | 9.5 / 9.4 / 9.3 | 10.0 / 10.0 / 10.0 |

The large graphs therefore don't fully meet the target of sustaining 30 paints per
second. They reach 27-29, or 11 with software rendering and 10 minutes of random
noise. Both are accepted exceptions.

No run exceeded 30 paints per second, and the last data was always painted without
another update arriving. Window timers fire on system clock ticks, so the control
schedules each refresh from the previous one's intended time. Waiting a full
interval after each paint instead reached only 22-25 paints per second.

## Sample application

Add a CPU-monitor sample under `src/samples` with Native AOT publishing enabled.
The published Windows x64 executable is the V1 validation application, not merely
an optional AOT smoke-test build. Its default view graphs real CPU utilization
and CPU temperature. Data collection belongs to the sample, not `GraphControl`.

### Live CPU monitor

- Show aggregate system CPU utilization as a percentage on a fixed 0 through
  100 linear scale. Measure over sampling intervals; the initial baseline is
  unavailable until a complete interval has elapsed, not fabricated as zero.
- Show CPU temperature in Celsius in a separate graph with its own labeled
  linear range. Utilization and temperature must not share a vertical axis.
- Default to one update per second and 60-second viewports. Show metric names,
  units, and current values alongside the graphs.
- Identify the temperature source and sensor meaning, such as CPU package
  temperature. Do not label an unrelated thermal-zone reading as CPU temperature.
- Distinguish missing/unsupported sensors, insufficient privileges, and collection
  failures. Display an actionable reason and feed missing values as gaps; never
  silently substitute zero, stale readings, or synthetic temperatures.
- Keep utilization monitoring usable when temperature is unavailable.

The sample implements native PawnIO device-IO-control interop with the official
signed IntelMSR module. It reads Intel package temperature on group 0, logical
processor 0; unsupported processors are reported explicitly. The module,
LGPL license, and corresponding source are distributed separately from the AOT
executable. The kernel driver is an independently installed prerequisite.
Before real-temperature sign-off, verify actual sensor coverage and privileges
on supported hardware. Elevation is not a guarantee that a CPU sensor is available.
Bundling or installing a sensor driver is not implicitly authorized by the
elevated-relaunch requirement; propose that separately if the provider needs it.
Do not claim real-temperature validation complete without a successful reading
on documented supported hardware.

### Elevated relaunch

Start unelevated by default. When temperature collection needs administrator
access, offer an explicit action to relaunch the same published executable
elevated through the Windows UAC consent flow.

- Explain why elevation is requested before launching. Never elevate
  automatically at startup or repeatedly prompt after a collection failure.
- Preserve the selected validation mode and graph/display configuration across
  relaunch; retaining collected history across processes is not required.
- If consent is canceled or relaunch fails, keep the original application usable
  and show the result explicitly. Close the original only after the replacement
  instance reports successful startup.
- An already elevated instance must not offer a relaunch loop. If temperature
  remains unavailable, report the provider/hardware failure instead.
- Resolve the application executable directly; do not rely on a shell command
  string, PATH lookup, or dynamically downloaded helper.

### Synthetic and replay validation

Include an explicit, clearly labeled synthetic/replay mode in the same AOT
application. It provides deterministic datasets without sensors, elevation, or
network access and must never masquerade as real CPU readings.
Demonstrate:

1. Task Manager-style single-series utilization, including stopped sampling.
2. Static history replacement and both horizontal modes.
3. Multiple lines/fills, stacked areas, and logarithmic mode.
4. Compact sidebar graphs alongside a full graph.
5. Optional annotations, visible current values, hover, units, and culture changes.
6. Application Light/Dark/System switching and custom color restoration.

Use the existing Dispatcher to marshal background-generated batches. Demonstrate
stopped sampling without automatic scrolling. High Contrast follows the OS;
include instructions to verify it rather than changing the user's OS setting.

### Sample acceptance

- Publish in Release for Windows x64 with Native AOT and trimming enabled; record
  the exact command and relevant warnings/results.
- Run the published executable on a validation machine without requiring an
  installed .NET runtime. Exercise real utilization and temperature collection,
  not just the synthetic view.
- Record CPU model, Windows build, sensor/provider identity, privileges, and any
  installed native/driver prerequisites for the successful temperature check.
- Verify unelevated operation, successful elevated relaunch, canceled consent,
  relaunch failure, and unavailable temperature even while elevated. Use
  controlled test doubles where needed to reproduce failure paths.
- Verify synthetic/replay scenarios in the published AOT executable and maintain
  separation between deterministic rendering/performance evidence and live
  sensor-collection evidence.
- Shut down collectors cleanly when closing or replacing the process; collection
  failures must not freeze the UI or escape as unobserved background exceptions.

## Implementation phases and completion

1. **Data and mapping:** typed configuration, bounded history, validation,
   scale/viewport transforms, and deterministic unit tests.
2. **Native rendering:** Direct2D/DirectWrite full and compact graphs,
   overlays/stacks/log scales, reduction, target recreation, DPI, and themes.
3. **Presentation:** annotations, culture/formatters, opt-in hover, and basic
   accessible name/description.
4. **Verification and examples:** Native AOT CPU-monitor sample, temperature-provider
   feasibility verification, elevated relaunch, synthetic/replay scenarios,
   visual/accessibility/lifetime checks, and performance measurements.

All phases are part of version 1; this order does not defer agreed capabilities.
Implementation may refine API names/grouping without changing these contracts.
Behavior changes require revisiting this specification.

Completion requires the relevant automated tests, recorded visual/accessibility
checks, performance evidence against the agreed reference machine, the published
Native AOT sample with real CPU utilization and temperature validation,
and public API documentation. Run the repository's documented build/test
commands, selecting focused graph tests during development, and report exact
commands and results. Acceptance checks not explicitly reported as completed
remain pending; publishing the sample does not imply that they passed.
