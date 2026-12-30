# Mars location HUD (prototype)

Set PLANETARY_MARS_GLOBE_HUD=1 and PLANETARY_REAL_TEXT=1 before the existing
Jezero launcher. The panel uses a fixed 90 E equatorial orthographic
graticule, not a decorative photograph. The actual imported terrain anchor
and local east/north coordinates determine its pin. On flight it tracks
the virtual Ingenuity position and heading rather than the chase camera;
on foot it tracks the current view. Local coordinates are nearest metre,
heading nearest degree. Geographic readout uses a local spherical
approximation (radius 3396190 m), not a global navigation solution.

The panel is hidden on the moons, without a terrain anchor or a real font,
in the scope, when the wheel opens, and below 650 x 400. The text is real
FreeType, with a fixed-size panel and bounded, fence-owned GPU buffers;
it samples changes at 5 Hz, and immediately hides/shows or resizes.
No pipeline or texture is added and default rendering is unchanged.
The marker is intentionally near-static over walking distances; the
local readout communicates the movement.

CPU: dotnet run --project experiments/real-text-check -c Release
11 new checks on the coordinates, projection, cardinal heading, aircraft
sample, missing/obscured/small views, bounded unlit mesh, deterministic
replay and changing label contents. The app build and CPU checks pass.
Vulkan capture, actual visibility with existing HUD and median/p95 cost
are still NOT_MEASURED. Proposed A/B: same camera and frame off/on, mask
only the top-right panel; switch to moon and scope, compare OFF/ON exactly;
replay short flight and measure per-frame timing. Do not promote before
these checks.

## Vulkan destination smoke, 2026-12-23

Same executable f86f626, scene sol46-illustration, measured Jezero/CTX/moon
caches, 1280x720, MSAA 2, real text, Sol4 rocks, varied pebbles, atmosphere,
clouds (still), moon regolith/low Sun. Two hidden runs with only
PLANETARY_MARS_GLOBE_HUD=0/1 varied. Both exited 0. 16 Phobos/Deimos PNGs
byte-identical. All three Jezero PNGs (01-applied, before, returned)
changed exactly 41514 pixels; zero changes outside the prescribed HUD
rectangle x=[1049,1271), y=[7,194). Actual image inspected: schematic
pin, coordinate readout and heading are visible, no overlap with robot
HUD. Raw results in artifacts/globe-ab-v2/{off,on}, comparison source
artifacts/globe-ab-v2/compare.go (not tracked). GPU timestamps saved but
not used for a promotion claim: startup, neighbor and destination frame
IDs are not a stable matched timing workload. Dedicated flight replay,
scope capture, and performance comparison remain NOT_MEASURED.

## Selectable location details (CPU-first)

Enable `PLANETARY_LOCATION_DETAILS=1` with the existing globe and real-text
flags. The card starts closed. A left click on the existing Mars globe
opens it; the moon destination instead has a small locally labeled
Phobos or Deimos badge (only with the new option). Click the badge again
or outside the card, or press Escape, to dismiss. An open card consumes
Escape before the normal walk/flight/rover/destination controls; when
closed those controls are unchanged. Scroll remains scope/wheel input,
not a hidden popover shortcut. The card closes on a world change, loss of
focus, a smaller viewport, or when the telescope/wheel obscures it.
The minimum viewport is 650x400; hit testing scales window cursor
coordinates to physical renderer pixels.

Current position and heading track the virtual rover/Ingenuity when
driving/flying and the view otherwise. Geographic coordinates retain
the existing approximate Mars frame and are omitted for moons. Local
model distances are rounded horizontal estimates in the **illustrative
scene**, not NASA positions. The reference list identifies the imported
Jezero landing region, the registered Bright Angel Site53/Sol1175 and
Enchanted Lake Site24/Sol424 receipts (see data inventory). No travel or
distance estimate from the independent reference sites is implied.
Neretva is withheld because its registration remains conflicting. Moon
destination uses only local scene axes and an illustrative station; no
unverified POIs and no Mars geographic pin.

Uses the existing Segoe/FreeType glyph and unlit vertex path, English and
French; no UI library. With details enabled the fixed per-frame-slot
vertex capacity is 98,304; the original capacities remain otherwise.
Location sampling is 5 Hz with immediate close/open/body/size changes.
On narrow viewports the open card temporarily replaces the compact sector
legend to avoid obscuring either; closed globe geometry remains exact.
No GPU performance claim.

CPU checks and real-font diagrams (the latter are **not Vulkan captures**):

```text
dotnet run --project experiments/real-text-check -c Release
dotnet run --project experiments/real-text-check -c Release -- --location-preview <existing empty output dir>
```

For a root-owned GPU witness, set the new opt-in
`PLANETARY_LOCATION_DETAILS_SMOKE=1` alongside globe/details/real-text.
Use the existing hidden capture command with an anchored terrain,
neighbor tile and new capture directory, without other smoke/recipe/sector
features. On the neighbor-ready frame the app replays the same controller
left-click and dismissal and produces `location-closed.png`,
`location-open.png`, and `location-dismissed.png` with the same camera
and clock. A failure to reach the capture seam is nonzero. Compare closed
and dismissed for exact pixels, and open changes only in the card region
(with the documented compact-sector exception). This does not substitute
for a real interactive mouse test or a future moon GPU comparison.

### Future waypoint import guard

The [NASA/JPL waypoint feed](https://mars.nasa.gov/mmgis-maps/M20/Layers/json/M20_waypoints.json)
was checked on 2026-12-25: its header declares EPSG:4979 (Earth WGS 84),
but the rover positions are on Mars. Do not use this tag to select an
Earth-radius transform. Preserve the explicit planetary body, coordinate
convention, and height datum from the source contract. The current HUD
uses the scene's local Mars frame, not a live waypoint import.

A small independent scale check uses Sol 15 waypoint `3_386`
(18.44513505 N, 77.45103403 E) and Sol 16 `3_578` (18.44527990 N,
77.45149726 E). The latter reports `dist_m=27.431`. A Mars sphere of
radius 3,396,190 m gives 27.426 m and a bearing of 71.756 degrees;
an Earth sphere gives 51.449 m. The CPU test checks the existing local
`Offset` transform against this pair within 0.0000005 degrees. This is
an import scale/sign guard, not a full geodetic validation. Rover yaw,
point-to-point bearing, telescope slant range, and map distance are
distinct. Label rover/photo stations as observed-from positions, not
outcrop coordinates or navigable targets.
### Regional reference map

The Mars details card now expands into a north-up schematic chart, with
the compact globe staying on the right. It is a reference map, not a
reconstructed relief texture or route planner. The four marker positions
are fixed documented reference stations:

| Marker | Coordinate (N, E) | Meaning/source | Verification |
| --- | --- | --- | --- |
| Jezero | 18.44462715, 77.45088572 | Sol 13 rover waypoint in `scenes/mars/jezero/control-points.json`, NASA/JPL waypoint feed | 2026-12-20 |
| Enchanted Lake | 18.450566324, 77.401422188 | SITE24 reconstruction anchor, Sol424; local HiRISE manifest SHA-256 764b677cc10a6525f11a2510ada7a5f6ff754a3c007dbff8a0d33e8b7cb0ae51 | 2026-12-24 |
| Turquoise Bay | 18.48871464, 77.34704342 | NASA/JPL waypoint feed RMC 46_0, Sol933; **not** an inferred Sol937 photo/outcrop position | 2026-12-25 |
| Bright Angel | 18.495206299, 77.303912826 | SITE53 reconstruction anchor, Sol1175; local HiRISE manifest SHA-256 d74f07c8da6a9849bd95b8b80817f0bcb37a6aacc8665f2d4fb0c84773c17b9f | 2026-12-24 |

The registered Site24/Site53 anchors were checked against their actual
neutral terrain manifests in the native-georeference study, not deduced
from appearance. NASA/JPL waypoint source:
https://mars.nasa.gov/mmgis-maps/M20/Layers/json/M20_waypoints.json.
The source declares Earth EPSG:4979; this chart deliberately uses the
Mars radius of 3,396,190 m and a small-region geographic approximation,
uniform axes, north up, and a 2 km scale bar. The bounds stay fixed when
the observer moves. An observer outside the chart is explicitly reported
rather than clamped into a false marker. A circle means a rover waypoint;
a diamond an anchor of a reconstruction coordinate frame. Neither
proves the exact outcrop location. Green denotes the simulated observer.
The local placed robots are not geographic NASA markers; their local
approximate ranges remain separate text.

Select a marker for its station identity, coordinates, Sol, source kind
and date; no teleport or navigation. Clicking blank chart space clears
the selection. Clicking the badge or outside the large card or pressing
Escape closes it. The moon card is unchanged and never receives the
Mars site table. The map is intentionally schematic: no fabricated
elevation contours, tracks or connecting lines.

The existing `PLANETARY_LOCATION_DETAILS_SMOKE=1` replay now adds
`location-selected.png` between the open and dismissed captures, after
selecting the Bright Angel marker at its deterministic projected position.
The closed/dismissed globe and camera should remain exact. The allowed
changed region for the open/selected **Mars** card is now
x=[9, 9+min(920,w-250)], y=[7, 7+min(620,h-14)] (plus the existing
small-viewport compact-legend removal). Test it on Vulkan separately.
The optional CPU diagram mode emits regional and selected maps as actual
Segoe vertex raster previews; these are not GPU screenshots.
If an observer and a NASA station project to the same small map area, the green observer icon is offset with a leader to its exact chart point; the station pin remains selectable.

### Optional Jezero places

Set `PLANETARY_JEZERO_PLACES=1` together with `PLANETARY_LOCATION_DETAILS=1`,
the globe and the real text. The card then shows 29 numbered places along the
Perseverance traverse: the four stations above, unmoved, and 25 more. The
chart is wider, from -15 km to +1.4 km east and -1.5 km to +4.1 km north of
the landing waypoint. Without the variable, the chart, its four stations and
its vertices stay exactly as they were.

The places come from the read-only descriptive catalogue
a separate list, not in this repository (SHA-256
`c336803fb415315ebc4a7d9adc4e7db64a9c79286e3aacb871cff8d4a2742319`).
The CPU check pins their positions, kinds and uncertainty. A place is a dated
rover stop, a reconstruction anchor, a point read on the relief, an inferred
point or an approximate sector. None is the exact outcrop, a live rover
position or a travel target. The parachute and the last Ingenuity airfield
are rings, because no official coordinates were found. The code adds no
terrain, collision, teleport, robot or object.

Click a marker for its name and what to see there. Click a tight group again
to go to its next place. Six places are named on a wide card, the others show
their number. On a card of 860 pixels or more, the selected place also tells
its date, why it matters, one measured fact, what is only interpretation, and
its distance and height from the landing, copied from the same catalogue. The
open map now covers the scene's yellow notice, which comes back on closing.
With the catalogue on, the Mars HUD keeps room for 163,840 vertices instead
of 98,304, since the renderer refuses to draw past its capacity.

### Optional original CTX topography

Set `PLANETARY_LOCATION_TOPOGRAPHY` to the local original USGS GeoTIFF
`JEZ_ctx_B_soc_008_DTM_MOLAtopography_DeltaGeoid_20m_Eqc_latTs0_lon0.tif`
([USGS original mosaic, Fergason et al. 2020, CC0](https://doi.org/10.5066/P906QQT8)).
The chart accepts only the pinned full-file SHA-256
`16a1aa66c3f48c1bca252795827db7b417876217aff0f5e1aff18027fab2327b`.
The local source is optional; no raster is distributed with the app.
The source has 1,596 x 1,512 contiguous little-endian float raster
posts on a 20 m equatorial Mars projection, north-up, pixel-area
coordinates. The original source is deliberately preferred over
`jezero-ctx-distant.f32`: the latter contains HiRISE edge blends,
NoData cut-outs and planet-curvature corrections for scenery.

The layer reads once lazily on the first Mars details open, verifies the
file, and caches bounded 72 x 34 hillshade geometry for the last viewport.
It samples the true elevation in the same Mars chart projection as
markers; northwest cartographic illumination and muted colour ramp are
**illustrative style**, not the scene sun or measured material. Thin contours (100, 200 or 400 m interval, printed in the map legend) are linearly interpolated within those native-elevation triangles when the bounded contour budget allows; they are regional map contours, not surveyed fine-resolution lines. Sampling
refuses unknown neighbors, NoData and unavailable positions; no fake
relief fills gaps. The map is not a collision surface, route planner or
fine-scale photogrammetry. If the file is missing, incompatible or
corrupted, the old schematic chart remains. Unsetting the variable
restores that chart; closed HUD and lunar cards are unchanged.

CPU-only reproducible preview:
```
dotnet run --project experiments/real-text-check -c Release -- --topography-preview <existing-empty-output-dir> <local-pinned-tif>
```
Produces before/after through actual unlit HUD geometry, not Vulkan
screenshots. Native source hash, elevation range, NoData, north-up
inverse georeference, independent western fan/rim samples, vertex budget,
marker picking and deterministic cache checks are covered. Reuse
`PLANETARY_LOCATION_DETAILS_SMOKE=1` with the globe/details/real-text
flags and this source path for root-owned four-frame Vulkan replay.
