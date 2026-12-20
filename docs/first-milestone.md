# Mars Expedition: Jezero

Status on 2026-12-20: steps 1 and 2 are done. Step 3 has its preview and marker, but not the comparison with orbital imagery. See [below](#ground-level-preview).

1. Check the DTM label, datum, longitude convention, footprint and no-data coverage against the NASA landing reference. Do not assume that a map center proves coverage.
2. Import a small terrain tile. Keep source coordinates and convert to a local east/north/up frame in metres, with a round-trip check and a test for swapped axes. If the anchor falls in a no-data cell, stop and choose a verified product.
3. Produce one repeatable preview with a clearly labeled landing marker and a ground-level camera. Compare the visible relief against orbital imagery. Keep measured terrain and mission locations separate from reconstructed rocks, dust and lighting.
4. Only then evaluate which interfaces from Brutal to reuse. Keep Brutal unchanged; no vendoring without reviewing licensing. Keep large inputs and generated meshes out of Git; retain product identifiers, source credits and reproducibility metadata.

A checked terrain tile and preview are the first milestone. A rover model, orbit-to-ground animation and additional missions come later.

## Ground-level preview

The [README](../README.md#see-jezero-from-the-ground) has the commands. The terrain's source, coordinates and licence are in [terrain-source.md](terrain-source.md).

The camera stands 2 m above the ground, 18 m north-north-east of the landing reference, and looks south-south-west, where the relief varies most. The ground is flat here: the whole tile spans 8 m of height, with no vertical exaggeration.

### Tested

`tools/checks/check_ground_view.go` projects the raw tile through the capture's camera, without the app's code, and compares the result with the image. It needs Go and no packages. Pass it the capture, the tile and the camera the app prints:

```powershell
go run tools/checks/check_ground_view.go tools/checks/terrain.go artifacts/jezero/01-applied.png data/cache/jezero-landing.json "<4.6587434, 1.9237154, -17.386665>"
```

| | Distance from the raw tile |
|---|---|
| Horizon line | 0.25 px median, 0.5 px at the 99th percentile |
| Marker post's edges | under 1 px |
| Horizon if the tile were mirrored east-west, mirrored north-south, or flat | 11 px, 3.7 px, 14 px |

The app refuses a missing or altered tile.

This is the view the app opens on. After [walking](../README.md#see-jezero-from-the-ground), pass the checker a fourth argument, the direction the app prints after "looking". `scripts/Test-Walk.ps1` prints such a command.

### Two tiles

`--neighbor` joins the 512 x 512 tile to the south of the landing tile. `tools/TerrainImport` takes it from the same mosaic, so elevations have the same datum. The two tiles share one row, 254.5 m south of the landing reference.

- **Loading.** A background task reads the file, checks it against the loaded tile and copies its mesh to the GPU. The frame loop then switches to the new mesh and ground between two frames. The loaded tile's mesh is not touched, and neither is the camera.
- **Refused neighbors.** A tile that is missing or altered, or has another model, datum, frame or edge, is refused. Missing data inside an accepted tile is a hole, and the walk stops before it.
- **Light.** The neighbor redraws the last 1 m strip of the loaded tile, whose slopes were taken from one side. Otherwise the light would show a line there.

`scripts/Test-Join.ps1` walks from the first view across the join, turns round, comes back and resets, in the real window. Its Go checks compare that with the raw tiles:

| | Result on 2026-12-20 |
|---|---|
| Shared samples that differ | 0 of 512 |
| Eye above the raw ground, all frames | 2 m, within 0.1 mm |
| Height change in the frames that cross the join | 1 mm, on a step of 5 cm |
| Horizon before, after and looking back over the join | under 0.3 px median |
| Sky showing through the ground | 0 px |
| Switching to the neighbor | 0.3 ms, about 0.25 s after the first frame |

The same checks fail, as they should, without the neighbor and with a neighbor that has three rows of missing data. That last window shows a dark band just past the join **on purpose**. With F4 the band stays, so it is not a shadow; with F3 it has no lines, so it is a gap. The real pair has no such band, and its lines run on across the join.

Another person can replay this with [the QA sheet](qa-tile-join.md). Nobody has yet.

### Shadows of the real ground

`scripts/Test-TerrainShadow.ps1` takes the landing view with the sun 3 degrees high in the west, then in the east, with and without shadows. A Go check works out from the raw tile which ground the sun cannot reach.

- **Sun in the west.** Ridges shade 1.7 % of the ground in view near the marker. Of the points that are surely in shadow, 98 % are dark in the capture; of those surely sunlit, 0.05 %.
- **Sun in the east.** The real slopes are too shallow: no point in view is surely in shadow, and the capture shows none. The post still casts its shadow.

The ground slopes 3 degrees at the median over both tiles. With the sun at 20 degrees, as in `view.json`, it casts next to no shadow. The terrain was not exaggerated to get one.

### Synthetic

- The ground's single colour, the dark sky and the sun's position. The sun is not the one at the landing's time.
- The marker post, 3 m high so that it can be seen.

The capture says so: "COLOR SKY SUN ASSUMED".

### Unverified or missing

- The view has not been compared with orbital imagery or with the rover's own pictures.
- The marker stands on the landing reference in `scene.json`, which has four decimals. NASA's first rover waypoint, before any drive, is 4.8 m east and 4.3 m south of it.
- Rocks and ripples smaller than the 1 m pixels are absent.
- Only the southern neighbor is joined, one at a time, and it is never unloaded. There is no level of detail.
- The horizon is the edge of the tiles, about 250 m away from the marker on three sides and 765 m to the south. The delta and the crater rim lie outside.
- Shadows are drawn within 60 m of the marker only, so there are none at the join.
