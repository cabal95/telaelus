# Qualcomm D3D12 Shadows

- Status: Implemented
- Id: 2612201254-qualcomm-d3d12-shadows
- Depends-on: 2612201120-outposts

## Summary

On Windows machines whose GPU is a Qualcomm Adreno running through Direct3D 12, the sun's shadow
map drops from 8192 to 4096, and shadows let more light through (a third instead of a fifth), so
their coarser, steppier edges draw the eye less. Every other machine keeps today's shadows.

## Motivation

On the development laptop (Snapdragon, Adreno X2-85, Qualcomm driver 32.0.163.2, June 2026), the
planet's shadows break into a checkerboard of lit and shadowed squares, about a map cell wide, in
some views: seed 1, a new game at 7:30, the view panned so the HQ is centered shows it on the HQ's
slab behind the hall and in the comms tower's shadow on the grass. Tested on that view:

| Setup | Result |
|---|---|
| D3D12, 8192 map (today) | checkerboard |
| D3D12, Forward+ renderer | checkerboard |
| D3D12, 32-bit shadow depth | checkerboard |
| D3D12, no shadow blur, or a single shadow split | checkerboard |
| D3D12, 4096 map | clean |
| Vulkan, Mobile renderer, 8192 map | clean |

The same GPU draws the 8192 map correctly through Vulkan, so the hardware handles it and the fault
is in Qualcomm's D3D12 driver (the minimap met a similar one: large offscreen buffers garbled under
D3D12 on this GPU, 2611271940-minimap). No public report or fixed driver version was found.

Switching Windows to Vulkan would fix it for everyone, but frames took about twice as long there in
a short run (GPU 4.1 ms against 2.3 ms), and the driver choice belongs to the planned graphics
settings (`future/graphics-settings.md`), which mean to measure both. Dropping to 4096 everywhere
would bring back, on every machine, the edge flicker the 8192 map cut by about ten times
(2612061807-moving-sun). So the smaller map goes only where the bug is.

At 4096 the shadow edges step twice as coarsely as the sun turns. Lighter shadows make that
stepping less noticeable.

## Design

### Which machines

- **Affected** when the rendering driver is `d3d12` (`RenderingServer.GetCurrentRenderingDriverName`)
  and the GPU is a Qualcomm one: the adapter's vendor or name (`GetVideoAdapterVendor`,
  `GetVideoAdapterName`) contains "Qualcomm" or "Adreno", ignoring case. Godot names the vendor
  "Unknown" under D3D12 on this laptop, so the name must count too.
- Vulkan, Metal, OpenGL, and every other GPU are not affected.
- **An override** for testing, on the game's command line: `--shadows=reduced` forces the reduced
  shadows on any machine, `--shadows=full` forces today's on an affected one. Without it the
  machine decides.
- Decided once at startup and fixed for the run.

### What changes on an affected machine

- **The shadow map** is 4096 (`RenderingServer.DirectionalShadowAtlasSetSize`, keeping the project's
  16-bit setting), set once at startup before the first world is drawn. The project setting stays
  8192.
- **Shadow opacity** is 0.67 instead of 0.8: a shadow lets a third of the sun through, instead of a
  fifth. It applies to the planet's sun and moon and the menu town's sun (both go through
  `DayLight`). The blur, the splits, and the fade stay as they are.
- The debug overlay's renderer line (`Mobile D3D12`) gains `, reduced shadows` so a report or a
  screenshot shows which shadows it was drawn with.

### Not changed

- Space has no directional shadows, so it is untouched.
- No player setting: the planned graphics settings can take this over (a shadow quality choice
  whose default on these machines is the reduced one).
- If Qualcomm fixes the driver, the check can later be limited to driver versions below the fixed
  one; for now every version counts.

## Code changes

- **`Presentation/ShadowQuality.cs`** (new, static): `Reduced` (bool), decided once by
  `Decide(string[] args)` from the override or the driver and adapter, as above, and
  `Apply()`, which sets the atlas size when reduced. `AppRoot._Ready` calls both before the first
  scene loads.
- **`DayLight`:** `ShadowOpacity` stays the full value (0.8); a new `ReducedShadowOpacity` (0.67),
  and `Apply` uses it when `ShadowQuality.Reduced`.
- **`PerfMonitor`:** the renderer name appends ", reduced shadows" when reduced.
- **Testing:** the scenario runner passes the game's command line through as today, so a windowed
  run with `--shadows=reduced` shows the reduced shadows on any machine.

## Blueprint updates

- **presentation.md** (Rendering): the 8192 map, except 4096 on Qualcomm under D3D12 and why; the
  lighter shadows there; the `--shadows` override; the debug line.
- **art-style.md** (it says shadows let a fifth of the sun through): a third on affected machines.
- **testing.md:** the `--shadows` flag among the command-line options.
- **future/graphics-settings.md:** note that a shadow quality setting should take this over, and
  that Vulkan draws the 8192 map correctly on the Adreno.

## Implementation notes

- **6144 breaks too.** Tried as the reduced size to keep more sharpness, a 6144 map showed the same
  checkerboard, worse when zoomed in, so the reduced size stays 4096.
- `ShadowQuality.Decide` runs first in `AppRoot._Ready`, so even the splash render and the menu
  town draw with the chosen shadows. The decision itself (`Choose`) takes the arguments, driver,
  vendor, and adapter name as plain strings.
- A scenario report's `renderer` carries ", reduced shadows" too, since it reads the same name.

## Verification

Done on the development laptop (Adreno X2-85, driver 32.0.163.2), seed 1 at 7:30 with the HQ
centered: no checkerboard with the check, zoomed out or in, and the report reads `Mobile D3D12,
reduced shadows`; with `--shadows=full` the checkerboard is back. Dawn and noon look right.

Planned:

- On the development laptop, seed 1 at 7:30 with the HQ centered (the view above): no checkerboard,
  and the debug line reads `Mobile D3D12, reduced shadows`. The same view with `--shadows=full`
  still shows the checkerboard, proving the check is what fixed it.
- A short look at a sunrise on Home: the steppier edges, softened by the lighter shadows, are
  acceptable to the user.
- The integration tests pass (they run headless, so the shadows do not change them).
