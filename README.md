# Planetary Expeditions

Explore real planetary landscapes and robotic missions. The first expedition is **Mars Expedition: Jezero**, a future orbit-to-ground scene around Perseverance's historical landing site.

`scenes/mars/jezero/scene.json` records the [NASA landing reference](https://psg.gsfc.nasa.gov/apps/mars/), the [NASA mission map](https://science.nasa.gov/mission/mars-2020-perseverance/location-map/), and the [USGS HiRISE terrain mosaic made for the Mars 2020 landing](https://astrogeology.usgs.gov/search/map/mars_2020_terrain_relative_navigation_hirise_dtm_mosaic). The mosaic covers the landing reference: see [the evidence](docs/terrain-source.md). The app draws a small tile of that terrain at ground level. The repository itself contains no imagery, terrain data or rover model; the [first milestone](docs/first-milestone.md) says what is checked and what is still assumed.

## Run the test scene

You need Windows, the .NET 11 SDK and a GPU with Vulkan 1.3.

```powershell
dotnet run --project src/PlanetaryExpeditions -- scenes/synthetic/hot-reload.json
```

A resizable window shows a made-up ground patch, labelled as such, with a rock and a post casting shadows. Edit `Sun` or `Marker` in the file and save: the running scene follows, the camera stays put, and an invalid save keeps the last valid scene. Esc, then Enter, closes the window.

These checks run the built app and measure the frames it captures. The last one checks the walking camera and the tile join without a window. The Jezero checks need [both tiles](#import-the-landing-terrain), and `Test-Join.ps1` and `Test-TerrainShadow.ps1` also need Go.

```powershell
dotnet build src/PlanetaryExpeditions
pwsh -NoProfile -File scripts/Test-HotReload.ps1
pwsh -NoProfile -File scripts/Test-Resize.ps1     # shows a window for a few seconds
pwsh -NoProfile -File scripts/Test-Shadow.ps1
pwsh -NoProfile -File scripts/Test-Walk.ps1       # shows a window for a few seconds
pwsh -NoProfile -File scripts/Test-Join.ps1       # shows four windows for about a minute
pwsh -NoProfile -File scripts/Test-TerrainShadow.ps1
dotnet run --project experiments/walk-camera -- data/cache/jezero-landing.json data/cache/jezero-landing-south.json
dotnet run --project experiments/shader-check   # the GLSL files in src/PlanetaryExpeditions/shaders, without a GPU
```

The renderer is adapted from HallSlice in GA BRUTAL and uses the BRUTAL packages. Read [THIRD_PARTY.md](THIRD_PARTY.md) before distributing a build.

## Import the landing terrain

```powershell
dotnet run --project tools/TerrainImport
dotnet run --project tools/TerrainImport -- --neighbor south
```

The first line reads a 512 x 512 pixel tile around the landing reference (about 1 MB, not the whole 1.8 GB mosaic) into `data/cache`, which Git ignores. It refuses an anchor outside the mosaic or on missing data; try `-- --lon 77.2`. The second line reads the tile to the south, from the same mosaic and in the same local frame. The two share one row of samples.

## See Jezero from the ground

Import the tile first, then:

```powershell
dotnet run --project src/PlanetaryExpeditions -- scenes/mars/jezero/view.json --terrain data/cache/jezero-landing.json
```

To walk on into the southern tile, add `--neighbor data/cache/jezero-landing-south.json`. It loads in the background while you look around. If it is missing or does not fit, the app says why and the ground ends at the first tile's edge, as it does without the option.

The orange post stands at the landing reference. You can walk around it, 2 m above the ground:

| Key | Action |
|---|---|
| W, S or up, down | Walk forward, back |
| A, D or left, right | Step left, right |
| Shift | Walk four times faster |
| Right mouse button, held | Look around by moving the mouse |
| R | Return to the first view |
| F3 | Show the triangles' edges only: ground has lines, a gap has none |
| F4 | Turn shadows off or on |
| Esc | Ask to quit, in the window's title: Enter within 5 seconds closes the window, any other key goes on |

Letters go by their place on the keyboard: on AZERTY, use Z, Q, S, D. The pointer is never captured. You stop at the tile's edges and before missing data. Editing the sun or resizing the window leaves you where you are. The test scene keeps its fixed view.

To save the view as `artifacts/jezero/01-applied.png` without showing a window, add `--capture-dir artifacts/jezero --hidden --seconds 1`.

## Validate the scaffold

```powershell
pwsh -NoProfile -File ./scripts/Test-Scaffold.ps1
```

For a fresh copy of the project skeleton, run `pwsh -NoProfile -File ./scripts/New-ExpeditionScaffold.ps1 -Destination <new-directory>`. It refuses to overwrite a differing file.

Read the [contribution guide](CONTRIBUTING.md) for how we work.

See [the first milestone](docs/first-milestone.md) and [the Claude Code kickoff](docs/claude-kickoff.md).
