# Sol 3 ground coupon (diagnostic, HOLD)

Question: does the 1 mm ground rebuilt from one Sol 3 stereo view hold up in the
real Vulkan renderer, at true size, and what do 2 mm and 4 mm grids lose?

Answer: the relief holds up. With one colour the look does not; an illustrative
stone and soil colour helps a lot (see Shape). Rock sides lose their streaks
when drawn from the stereo points instead of the grid (see Stereo surface). Not
for the default scene.

## Run

    PlanetaryExpeditions --coupon <source folder> [--coupon-lod 1|2|4]
        [--coupon-view rover|close|side] [--coupon-stereo <points folder>]
        [--coupon-arc | --coupon-walk] [--coupon-provenance | --coupon-mask | --coupon-material]
        --hidden --capture-dir <folder> --seconds 3

    ./experiments/sol3-coupon/Capture.ps1 -Executable <app> -Source <source folder> `
        -OutDir artifacts/<new folder> [-StockExecutable <app before this mode>]
        [-Shape | -Stereo <points folder> -Witness <folder with witness.json>]

    dotnet run --project experiments/walk-camera -c Release -- --coupon `
        [<source folder> [<points folder> [<new export folder>]]]

`Capture.ps1` runs one GPU job at a time, takes about a minute and writes
`receipt.json`. Run it alone. The source folder is the output of
`proto-sol3-lego-seeds.py --dense`; two of its files are pinned by SHA-256.
Keep source, captures and receipt in the ignored `artifacts/`: the
[rights](../photo-decomposition/EXTERNAL-REFERENCE-SOURCES.md) are unresolved.

## What is drawn

- 651,000 heights on a 1 mm grid: 585,321 observed and 65,140 made up to close
  gaps. `--coupon-provenance` paints a cell green only if every 1 mm height
  under it was observed, and amber otherwise, at every level.
- Every level draws the same whole 4 mm blocks, 0.6433 m2. A block with a
  missing height stays open, so up to 4 mm of rim is left out.
- The 2 and 4 mm levels keep some of the 1 mm heights. They average nothing.
- True size. The axes are the rover's view, not north. The sun is the ordinary
  scene file's and colour is the terrain's assumed one. No SuperCam brick, new
  texture or new shader is used.
- The mode refuses any other terrain, `--view`, and every `PLANETARY_` variable
  except the timing one. Without `--coupon-walk` it also refuses a visible window
  and the camera is fixed.

## Result

Against the 1 mm picture, same camera and sun, 1280 x 720:

| Level | Triangles | Fine contrast kept, rover / close | Mean difference of 255 |
|---|---:|---:|---:|
| 1 mm | 1,286,592 | 100% | 0 |
| 2 mm | 321,648 | 62% / 61% | 5.7 / 6.1 |
| 4 mm | 80,412 | 36% / 38% | 9.3 / 10.0 |

Fine contrast is the step between neighbouring pixels. Part of it at 1 mm is
aliasing, since there is no anti-aliasing here. GPU times are in the receipt;
the card ran at idle clocks, so they only compare the levels.

## Limits

- An observed height is the highest point seen in its 1 mm bin from one place.
  It is not a survey, and the hidden backs of rocks are made up.
- A height grid cannot hold overhangs. Rock sides become curtains with streaks.
- Fixed picture: motion, level changes and blending were not tried.

## Shape

`Sol3ShapeMask` compares each height with the ordinary ground around it, a tilted
plane fitted over 200 mm, and with its slope. It has no idea of minerals.

- **Raised**: 3 mm or more above that ground, joined to a place 10 mm above it (or
  5 mm and steep), with a steep side within 10 mm. Drawn blue.
- **Level**: less than 3 mm above and not steep. Drawn brown.
- **Unknown**: anything else, or too few observed heights. Drawn grey.
- Only observed heights decide. A made-up height that falls in a raised or level
  place is drawn amber, as inferred.

`--coupon-material` gives raised places a lighter stone colour with some dust on
flatter tops, and level places a darker soil colour, both with fine grain fixed
to the ground. **Colours, dust and grain are assumed, not measured, and this is
not a PBR material.** Unknown places keep the plain colour. Only vertex colours
change: a test compares every position and normal with the plain mesh.

### Check against the photo

    dotnet run --project experiments/walk-camera -c Release -- --coupon <source folder> <points folder> <new export folder>
    go -C experiments/sol3-coupon run . -mask <export folder>/mask.bin -reference <Sol 3 photo folder> -source <source folder> -captures <folder>

The picture it writes shows the outlines landing on the stones. The numbers are
weak: a raised place is brighter than a level one 54% of the time and redder 56%
(50% is no difference). The same mask moved by 150 mm gives 47 to 53% and 47 to
51%. Photo colour therefore hardly supports the mask, and it gives no support
for grey stone. The photo is the view the heights came from, so this checks
alignment only. It is not an accuracy or realism score.

The first version had no steep-side rule and took gentle swells of soil for
stones. The rule was added after seeing that on the photo, so the photo is no
longer a blind check. The price is that some flat stone tops are now unknown.
Pebbles under about 10 mm high are not separated.

## Stereo surface

The grid keeps the highest point of each 1 mm place, so a steep side becomes a
few long triangles. `--coupon-stereo` joins neighbouring pixels of NASA's XYR
picture (`xyr.IMG`, pinned) instead: a side has as many points as any other
ground that faces the camera. 1 mm only, about 2.3 times the triangles.

- **Seen**: three real points, seen at least 10 degrees from edge-on.
- **Closed**: made up, amber in the provenance picture. Only small holes (under
  48 pixels) inside a seen surface, and never across a jump in distance.
- **Open**: what the camera could not see. The backs of stones are not drawn, so
  gaps show from the side. That is the measurement's limit, not a fault to hide.
- `--coupon-arc` also saves 96 pictures of a camera swing, for a short film.

### Walk

    PlanetaryExpeditions --coupon <source folder> --coupon-stereo <points folder>
        --coupon-walk --coupon-material

The one form that may open a window. WASD or ZQSD walks, a drag with the
right mouse button looks, Shift goes faster and R returns to the start. The patch is true size, so the eye is 30 cm up and moves at
0.25 m/s. It stands alone, with no place on the map.

- The feet follow the 1 mm grid averaged over 50 mm, made-up heights included.
  That ground is never drawn, and stones do not stop the walker.
- The walk ends where the grid ends.
- A dark plate lies below the surface, so a gap reads as missing data.

### In the Jezero scene

    PlanetaryExpeditions --terrain <jezero-landing.json> --sector <source folder> <points folder>
        [--sector-provenance] [--sector-route --hidden --capture-dir <folder>]

Or with robots, sky, soil, flight and moons:
`experiments/jezero-pilot/Launch-JezeroPilot.ps1 ... -SectorTiles <source folder> -SectorPoints <points folder>`.

Opt-in. The ordinary scene with the surface set on the ground 4 m ahead of the
start. **The place is illustrative.** Nobody has registered the patch to the map,
so it is turned to face the start and lifted straight up, never tilted.

- **Contact** is on the drawn triangles, for the sector and for the HiRISE ground
  around it. The ordinary scene still walks on a bilinear surface, which can
  differ from the drawn one between posts; that is unchanged.
- A move is cut wherever its way crosses a cell line or a drawn triangle's edge,
  and each piece is tested, so a 1 mm hole is not stepped over. A place the
  camera never saw refuses the feet, and so do stones and sides over 6 mm in 2 mm.
  Limits: the feet are a point, places are rounded to about a micrometre, and
  steepness is judged within one move. It is not a proof for a body with a width.
- From 2.5 m away the eye comes down from 2 m to 0.30 m, the pace slows from 3 to
  0.25 m/s and the shadow area narrows. It all goes back on the way out.
- Black is unknown: a plate under the surface and its cut edge. No stone or back
  is made up. A thing the scene makes up is left out whole if
  any of it lies over the sector.
- The soil material's painted gravel and dust stop at the sector. They are made up.
- In the frames of the checked walk, no triangle of the sector comes near enough to
  be cut by the near plane. That is a witness for that walk, not for every view.
- Labels need the real font (Segoe UI); without it the mode does not start.
- Not with the ridge, the coupon, `--view` or finer pebbles.

    dotnet run --project experiments/walk-camera -c Release -- --sector `
        [<source folder> <points folder> <jezero-landing.json> [<contact receipt>]]

The check compares the contact with a separate search through all drawn
triangles, and walks in, up to a gap, and back. A saddle whose four corners
fit any interpolation catches the bilinear and the other-diagonal mistakes.

### Witness

    go -C experiments/sol3-coupon run . -witness <export folder> -points <points folder> `
        -source <source folder> -captures <folder>

It reads the raw points and the camera model in the photo's label with its own
code, and sends every raw point back to its own pixel within 0.001 pixel. Then:

| | Grid | Stereo |
|---|---:|---:|
| Surface behind what the camera saw | 327 cm2 | 0.1 cm2 |
| of which marked as seen | 0.7 cm2 | 0 |
| Tilt error on raw slopes of 60-90 degrees, median / 95% | 15.7 / 51.3 | 12.6 / 38.9 |
| Same past 90 degrees (overhangs) | 26.6 / 69.4 | 12.2 / 34.2 |
| Raised surface in triangles longer than 5 mm | 9.1% | 0% |

The tilt error includes point noise: it is 6.7 degrees on flat ground. On raw
slopes of 60 to 90 degrees a point lies 0.06 mm (95%: 0.22 mm) from the mean of
its four neighbours. The witness uses the same points as the mesh, and NASA had
already filtered them. It checks that nothing is added or lost, not accuracy.

Next brick: a second viewpoint, the only honest way to get the backs.

### Optional beauty transition (HOLD; illustrative VISUAL ONLY)

`--sector-beauty` / launcher `-SectorBeauty` adds a separate exterior berm to the
original sector on the 1cm grid. `--sector-provenance` / launcher
`-SectorProvenance` displays it purple. It never changes any `Ground`, `At`,
`TryMove`, flight or camera rule. An apparent beauty slope is **not a new
walkable surveyed surface**. Turn beauty off to see the full diagnostic mesh
exactly; interior UNKNOWN and open rock backs remain untouched in both modes.

The forbidden area is the full source domain and conservative projected
bounding-box supercover of *every* stereo face, including small inferred
closures. The 2um supercover margin protects against scene-float rounding.
Only grid cells wholly outside this mask are admitted. An illustrative P80 of
nonnegative boundary residuals (triangle vertex weighted, not independent
samples), bounded to 120mm, sets the single berm amplitude. A chamfer-grid
exterior distance d gives `B + Rise*(1-3t²+2t³)` with `t=clamp(d/.5m,0,1)`;
B is the native triangle height. Geometry is split at native HiRISE diagonals.
The vertex height fade is interpolated on each triangle; face normals derive
from geometry, never blend two flat normals. Maximum grade is .6, unsupported
or too-thin cells are refused, and total faces capped at 100,000. Exterior
black skirt quads only are suppressed where a nearby admitted berm supports
that *visual* replacement; the black plate and measured/inferred source faces
remain. No holes are filled, no extrapolated scientific material/geometry
claims, no transfer of Sol22 or NASA imagery into a procedural render.

CPU tests:

    dotnet run --project experiments/walk-camera -c Release -- --beauty
    dotnet run --project experiments/walk-camera -c Release -- --beauty <Sol3 tiles> <Sol3 stereo points> <Jezero terrain json>

The second reads existing local pinned inputs only. Independent gates compare
source+provenance fingerprints, deterministic beauty and bit-identical OFF,
fixed interior/exterior contact and unknown refusal, projected support and
mask overlap, every rendered vertex's cell membership, actual face normals,
grade, zero-rise outer height and a cardinal residual profile against the
cubic derivative bound. The actual local witness has 50,223 faces, 23,530
admitted cells (~2.35 m²), 266/267 exterior skirt quads omitted, rise 51mm,
grade .22943, and 20,000 unchanged contact probes. Four positive exposed
edges not against the source remain (small refused native cells); do not
claim a watertight complete seam. No GPU or temporal/performance proof yet.

Next authorized GPU check: hidden sequential same-binary route A/B with sector
ON on each side and only beauty changed. Both camera/contact paths must agree;
inspect raw `route-edge.png`, `route-inside.png`, `route-gap.png` and their
matching provenance variants, not averaged similarity. Render fixed exposure
at opposite low-Sun azimuths before attributing seam differences to material;
check the geometry-normal slope witness (a blended flat-endpoint normal would
misrepresent the facing light). Check that the exterior slab wall is reduced
without masking interior UNKNOWN/rock backs and that the violet provenance
is unmistakable. Global ordinary Jezero OFF/sector diagnostic OFF remains
separately verifiable. Do not disclose local data or captures until rights are
resolved. This is an opt-in visual candidate, not a shipped realism claim.

### Beauty exterior material routing (HOLD)

The first exterior test drew the berm behind the protected-source range, so it
never received the local-soil material. In material mode only, the hypothetical
exterior now joins the existing contiguous painted prefix; the ordinary mesh
and this exterior use the same vertex ground colour and the same local-soil
pipeline, descriptors, push constants, world-metre coordinates, mip/footprint
and light functions. The measured/inferred faces and UNKNOWN plate remain
in their original order outside that prefix, with their own colour and no
invented local-soil gravel. The explicit purple provenance exterior stays
outside it too. No shader or contact change, no new pipeline, no change to
the original geometry positions or normals. The exact exterior suffix must
match before routing it; a wrong mesh or provenance-mode request fails closed.

The CPU fixture exercises the same stage range split on actual source data
with a one-triangle ordinary mesh (its text sink substitutes the real font
writer without drawing text). The real application already opens a real
font for the sector before drawing. The RED witness had 3 painted vertices
instead of 150,672; GREEN adds only the 50,223 hypothetical exterior faces
and retains 3,098,246 protected source and diagnostic triangles. Synthetic
cases independently check the split, OFF/provenance unchanged and wrong
suffix refusal. GPU quality is NOT_MEASURED for this candidate: compare
same settings, same poses and source masks against the preceding beauty
candidate as well as the diagnostic OFF.

The local-soil shader is anchored in world metres. A material match alone
does not imply pixel or normal continuity: the berm has actual face normals
and the ordinary native mesh smooth vertex normals; the near-edge gap and
remaining unobserved black plate are topology/provenance, not texture.
The zero-rise edge can also still show depth/rasterization precision effects.
No claim that the previous rejected visual seam is now solved.

### Optional exterior-connected UNKNOWN margin (HOLD; visual only)

With the exterior beauty berm enabled, `--sector-margin` (launcher
`-SectorMargin`) adds a **hypothetical visual-only** margin. It does not
change the source, walking, flight, contact, original UNKNOWN plate or
OFF/diagnostic meshes. This option may hide part of the exterior-connected
black diagnostic band in material mode; it is not evidence that NASA saw
there. The provenance version displays the same geometry in violet.
The measured/inferred triangles and enclosed UNKNOWN holes remain protected.

All projected source faces are rasterized into a conservative 1mm mask by
triangle-square SAT with 2 micrometres slack; degenerate faces block their
box. A padded exterior frame is refused if source geometry touches it.
The four-neighbour exterior flood first stays outside the diagnostic
domain D. The second wave may enter only projected-empty cells, to a maximum
cardinal penetration of 50mm of UNKNOWN within D. Outside D, a 20mm bridge
may join the existing blocked coarse cells, but never the admitted coarse
berm. No diagonal shortcuts, no interior hole closure, no new collision.
A 2x2 merge may reduce the face count only when all four independently
eligible cells remain in the same coarse cell.

This first candidate is a deliberately simple **constant-rise** native
height field: the earlier illustrative berm's P80 rise (51mm locally),
never a prediction of hidden rock backs or unobserved elevations. At the
old blocked-cell boundary its adjacent berm sides have that same rise.
The native triangle diagonal is clipped exactly; a too-thin, unsupported
or >.6 grade patch is refused. Geometric normals come from the actual
triangles, the budget is 65,000 faces. A positive step can remain where the
50mm mask stops or where measured heights differ; nothing is extended to
hide it. Oblique occlusion of measured surfaces and small raster cracks
are still GPU risks. Diagnostic OFF remains the scientific view.

CPU witness:

    dotnet run --project experiments/walk-camera -c Release -- --margin
    dotnet run --project experiments/walk-camera -c Release -- --margin <Sol3 tiles> <Sol3 stereo points> <Jezero terrain json>

The independent witness uses segment/rectangle intersection and
corner-in-triangle rather than the production SAT, recalculates exterior
connectivity, checks unchanged source and contact fingerprints, exact
previous mesh prefix, geometric normals and native height, actual old
berm side endpoint rises, and verifies the protected unpainted suffix.
On the pinned real data: 30,521/30,521 eligible UNKNOWN rim cells,
17,162 outer connector cells, 17,808 enclosed cells preserved; 27,086
additional faces and grade .03360. No source overlap, no depth beyond
50mm, no overlap with the old coarse berm and 20,000 fixed contacts
unchanged. This is not GPU proof.

Next: replay only the margin candidate against the existing matching
diagnostic and material-beauty captures, same camera route and Sun;
compare the largest black component at edge and inside, preserve gap
and source masks, check provenance separately. A prior CPU ray-plane
screen-space estimate suggested potential coverage but is not a raster
oracle or a quality verdict. Do not claim a watertight or photorealistic
scene if the actual views remain discontinuous.