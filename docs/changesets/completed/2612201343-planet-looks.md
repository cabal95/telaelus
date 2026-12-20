# Planet Looks

- Status: Implemented
- Id: 2612201343-planet-looks
- Depends-on: 2612201254-qualcomm-d3d12-shadows

## Summary

Planets in space get a real look in place of today's flat colored spheres: a surface painted from
one of a few base maps per kind, recolored by a palette rolled for each planet, with a cloud layer
where the kind has weather, an atmosphere glow at the limb, a day and night side from the sun, and
detail that holds up close to the surface. Each planet's look comes from the system seed and its
index, so two planets of one kind in a system differ, and the same system always looks the same.
Gas giants get rings sometimes.

## Motivation

From space every planet of a kind is one flat color today (Temperate green, Barren brown, Ice
white, Molten near black with a glow; Gas giants a band gradient in tan or teal by index). Three
Barren planets in one system are mirror copies, and none reads as a world. The goal is a feel
for each kind and a different face for every planet, not photo realism.

## Design

### What a planet looks like

Each kind, from space:

| Kind | Surface | Clouds | Atmosphere |
|---|---|---|---|
| Temperate | Oceans and continents: green and brown land, white polar caps, blue seas | Patchy white, about 30% to 55% cover | Blue glow |
| Barren | Rock and dust plains, craters, highland ridges; tans, grays, rusty reds | None | Thin, faint dusty tint, or none |
| Ice | White and pale blue ice sheets, cracks, gray-blue frozen seas | Thin, 10% to 30% | Pale cyan glow |
| Molten | Dark crust with glowing lava rivers and seas, bright on the night side too | Thin ash haze | Orange glow |
| Gas giant | Latitude bands with turbulent edges and a storm oval or two | None (the bands are the clouds) | Soft glow in the band color |

These follow the ground the player lands on (world-generation.md): a Barren world is mostly
desert, highlands, and volcanic land, and an Ice world mostly tundra, ocean, and highlands, so the
look from orbit matches what the landing finds. Home keeps the Temperate look.

### Base maps (asset factory)

- **A new tool, `planet_gen.py`,** paints the base maps from 3D noise sampled over the sphere, so
  the maps have no seam at the date line and do not pinch at the poles beyond what an
  equirectangular map must. Each map is 2048 x 1024, equirectangular, and **grayscale data, not
  colors**: its channels hold what the shader colors.
  - Temperate, Ice, Barren: R height (sea level near the middle), G a detail or terrain-type mask
    (for Temperate, wet against dry land; for Barren, crater rims and dust; for Ice, cracks), B
    latitude and polar cap shaping noise.
  - Molten: R crust height, G lava (rivers and seas), B crust cracks.
  - Gas giant: R band index, G turbulence, B storm ovals.
- **Three variants per kind,** 15 maps in all, plus **three cloud maps** shared by the kinds that
  have clouds (one channel each: thin, broken, and swirling).
- About 2 MB each compressed on the GPU, 40 MB in all. Generated once and committed under
  `src/Telaelus/assets/space/planets/`, with a kept preview sheet in
  `src/asset-factory/previews/planets/` (each variant drawn with three palettes, as from space).

### Each planet's roll

- **A look** (`PlanetLook`, in `Telaelus.Sim.Space`, on each `PlanetBody`) rolled by the system
  generator from **its own random stream** (the seed mixed with the planet's index), so adding it
  changes no planet, field, or rock any system already has. It holds numbers, not colors:
  - which base map variant (0 to 2), and its turn about the pole and tilt of the pole (so one map
    reads as a new world from most angles)
  - a palette pick within the kind (several per kind) and a hue and lightness nudge within it
  - for kinds with weather, which cloud map, its cover, and its turn
  - for Temperate, the sea level (more or less ocean); for Ice, the extent of the caps; for
    Molten, how much lava shows
  - for a Gas giant, its band count and contrast, and rings or not (about two in five), with
    their width and tilt
- Being in the sim's layout, the look is the same for every peer and every load, and is not saved
  (it comes from the seed). Unit tests can check it is stable and varied.

### The shader (presentation)

- **One planet shader** (`planet.gdshader`) for every kind, picked by uniforms: the base map, the
  kind's palette as a small gradient texture, and the roll's numbers.
  - colors the map: height through the palette (sea, shore, lowland, highland, peak), the masks
    for wet and dry land, craters, cracks, caps
  - lights it from the sun with a soft terminator (the day fades to night over a band, not a hard
    line), night left dark but not black, except Molten, whose lava glows on both sides
  - adds fine noise detail that fades in as the camera nears the surface, so the planet does not
    turn to blur from the landing zone
- **Clouds** are a second sphere a little above the surface, using the cloud map with its own turn,
  lit the same way, and casting a faint shadow on the surface below them (a shifted lookup, not a
  real shadow).
- **The atmosphere** is a third sphere a little larger, drawn additively: a glow strongest at the
  limb and on the day side, fading onto the night side, in the kind's color.
- **Rings** are a flat disc around a Gas giant with a banded texture, lit by the sun, with the
  planet's shadow across them where it falls.
- The planet does not spin, and clouds do not drift: the system stands still while the player is
  on a planet, and a still sky from space keeps it simple. (A slow drift can come later.)
- These replace `PlanetMaterial` in `SpaceView`; the far placement (`PlaceFar`) moves the three
  spheres and the ring together.

### A look sheet for tuning

- `--render-planets` on the game's command line (windowed, like `--render-splash`) draws every
  kind's three variants with three rolls each, lit from the side, into
  `test-output/planets/<timestamp>.png`, then quits. It is the quick way to judge and tune the
  palettes without flying to each planet.

## Code changes

- **Asset factory:** `tools/planet_gen.py` (the base and cloud maps, from seeded 3D noise), and the
  preview sheet.
- **Sim (`Telaelus.Sim.Space`):** `PlanetLook` and its roll in `SystemGenerator.Layout`, from a
  separate stream per planet.
- **Presentation:** `Presentation/Space/PlanetVisual.cs` (a node with the surface, cloud,
  atmosphere, and ring parts, built from a `PlanetBody`), the palettes per kind
  (`PlanetPalettes.cs`), `planet.gdshader`, `planet_clouds.gdshader`, `planet_atmosphere.gdshader`,
  `planet_rings.gdshader`; `SpaceView` uses `PlanetVisual` and drops `PlanetMaterial`.
- **`--render-planets`** in `AppRoot`, beside `--render-splash`.

## Blueprint updates

- **space.md:** the planet look (the roll, what each kind shows, the parts), the look sheet.
- **art-style.md:** a section on planets from space: the kinds' palettes and how variety comes.
- **asset-pipeline.md:** the planet maps and their tool.
- **testing.md:** `PlanetLook` tests and `--render-planets`.

## Implementation notes

- **Clouds are drawn in the surface shader,** not on a second sphere: a shell 0.6% above the
  surface would flicker against it in depth at the distances planets are drawn, and its height is
  invisible from orbit. There is no `planet_clouds.gdshader`.
- **Rings lie in the planet's equator,** so the planet's own lean tilts them; the look has no
  separate ring lean.
- **The night side keeps 6% light,** not near black: approaching a planet's night side showed
  nothing but its marker. Its shape and a Gas giant's storms still read.
- **The date line:** the first sheets showed thin lines down some planets, where the lookup took
  a blurred mip level at the wrap of the longitude. The mip level now comes from whichever of two
  longitudes is continuous at the pixel.
- **The kept preview** is the game's look sheet (`previews/planets/looks.png`), since the colors
  live in the shader; `planet_gen.py` keeps a sheet of the raw maps (`previews/planets/maps.png`).
- **Frame time:** a flight view of II and Home on the development laptop, over 300 frames: GPU
  0.8 ms, renderer CPU 0.1 ms. The first frames in space compile the shaders and upload the maps
  (about 2.5 ms of extra renderer CPU averaged over a short run), once.

## Verification

Done: the sim tests (with the new `SystemGeneratorTests` checks: systems of seeds 1 to 50 hash as
before) pass; the look sheet shows each kind as itself and nine different worlds per row; seed 1
flown from the launch point, 400 km, 120 km, 30 km, and the 10 km landing zone shows no seam or
blur, and night sides that still read; the integration tests pass; the headless check prints
nothing to stderr.

Planned:

- Sim tests: a system's looks are the same for the same seed; adding the looks changed no planet,
  field, or rock of seeds 1 to 50; among many rolls, every variant, palette, and cloud map comes up,
  and two planets of one kind in a system differ in at least the variant or the palette.
- The look sheet, judged by eye: each kind reads as itself, and its nine draws look like nine
  worlds.
- Flying seed 1: each planet seen from cruise distance, from arrival (30 km), and from the
  landing zone (10 km), in screenshots, holds up (no blur, no seam, no hard terminator).
- Frame time in space stays within today's budget on the development laptop (`perf-walk`-style
  numbers from a flight scenario before and after).

## Decided in review

- **Rings** on about two in five Gas giants.
- **Still:** planets do not spin and clouds do not drift.
- **Home** is rolled like any Temperate world, not hand-tuned.
