# Site bricks (opt-in prototype, HOLD)

The look of one place, read in orbital photos and laid on the terrain the engine already has. Off unless
`PLANETARY_SITE_BRICKS` names a site folder. Off, every picture is the same to the byte.

```powershell
$env:PLANETARY_ATMOSPHERE='1'; $env:PLANETARY_SITE_BRICKS='<site folder>'
dotnet run --project src/PlanetaryExpeditions -- scenes/mars/jezero/view.json --terrain data/cache/jezero-landing.json
```

- **Read:** ground tone with sunlight taken out, share of rock, height of the large ripples (HiRISE), hollows of the relief.
- **Measured elsewhere:** the two ends of the color, Mastcam-Z R* medians of the Maaz formation (the site
  folder keeps the two colors). R* is not a material color.
- **Published form only:** how the stones' cover falls with their width (Golombek et al. 2021, other sites). Total cover is chosen.
- **Invented:** every stone, slab edge, small ripple, grain and patch of dust. That sand and stones follow hollows and slopes is a guess.

What does not change: the terrain mesh, its heights, contact, walking, other places. Stones are a second mesh,
visual only, with their own shadow in the map and a worked-out shade on the ground (`s3-pierres.glsl`): the shadow map
has one texel per 6 cm. A folder made for another tile, with a changed byte, another unit or an unknown constant is refused.

`PLANETARY_SITE_BRICKS_STEP` lays them one at a time: `soil-color`, `large-ripples`, `slabs`, `small-ripples`, `stones`, `far-soil`.

The bricks are blocks of the Lego graph (`site-*` in lego-graph-spec.fs, rules in lego-site.fs). `graphs/` holds the
recipes. `lego-reconstruction.fsx --site-graph GRAPH NEW-OUTPUT RECEIPT...` joins a site's receipts into one recipe, always
HOLD and `renderAllowed=false`: the graph never turns the picture on.

Not measured: speed on a real graphics card, a moving camera, likeness to a ground photo at this place.

## Shade of the stones (schema 2)

`stones.rgba16f` holds several layers. Layers 0 to 5: up to three stones per cell. From layer 6: the height of each stone shape and the
share of sky it leaves at its foot, both read off the very shapes that stand there. The ground shader marches the sun's ray through that
height, so the shade starts where the stone meets the ground. It dims light; it never paints the ground's color. The older half egg stays
as a negative witness: `SITE_STONE_FORM` 0, `SITE_STONE_SKY` 0, `SITE_STONE_SLOTS` 1. No pipeline was added.

## Detail at every distance

- **One ground, neighbor included.** The neighbor tile is drawn with the same bricks as the loaded one: both read the same maps by place,
  so the shared edge does not show. The stones' mesh stops at the loaded tile's edge.
  The distant terrain (`--distant`) wears them too; it has no stones.
- **Where one arrives** (`SITE_START`, east and south): the middle of the zone the stones' mesh fills. Absent: the anchor.
- **Stones to the edge of the tile.** All sizes near the origin, the wide ones (20 cm and more) farther, within the same budget of vertices.
- **Small stones without triangles** (`s3-cailloux.glsl`): where the mesh has none, the ground shader tries the eye's and the sun's rays
  against half-buried eggs. No depth is written: a foot is drawn over them. Off: `SITE_PEBBLES` 0.
- **Grains of 5, 2 and 1 mm** for a camera close to the ground or a zoom. Off: `SITE_FINE` 0.
- **No flicker:** each grain leaves before it is a pixel wide, and a stone under 8 pixels takes the light of the ground. The engine hands
  the stone's width in its red, 2 for each centimetre. Off: `SITE_STONE_FADE` 0.

All of it is INVENTED except the law of sizes. No pipeline was added, nothing here touches contact.

## Light and materials

- **Sun and sky** (`s5-lumiere.glsl`): the dust the engine already assumes (optical depth 0.5) shares the light between the sun's beam and the
  whole sky. The total follows the published table for Mars (Appelbaum and Flood 1990, table III) within 6 %. Flat sunlit ground keeps its
  brightness within 1 %: shade, slopes and stones change. Light sent back by the ground reaches the stones' sides. Off: `SITE_SKY_LIGHT` 0.
- **Rough ground**: brighter with the sun behind the eye, darker against it. 12 degrees, CHOSEN. Off: `SITE_ROUGH` 0.
- **Sheen**: on the bare faces of stones only, kept apart from the matt color. Dust has none. CHOSEN. Off: `SITE_SHEEN` 0.
- Robots keep the engine's own light and metals: nothing here touches them.

## Settings while the scene runs

`PLANETARY_SITE_BRICKS_LIVE=1`, beside `PLANETARY_SITE_BRICKS`. Save `site.json`: the change shows without starting again. Off by default.

- Only `constants` may change, by the names and bounds checked at the start. `SITE_HALF`, `SITE_FAR_HALF`, `SITE_STONE_HALF`, `SITE_STONE_SLOTS`,
  `SITE_PEBBLE_FROM` and `SITE_START` say what the maps cover: they need a new start, like any new file.
- A file cut short, unknown or out of range changes nothing on screen: the last good settings stay, and the reason is printed once.
- Reading and compiling run beside the frames; the frames stop only for the exchange. The recipe is not written back: a setting worth keeping
  goes in the site's own file, then through its receipts.

## Worn stones

Six settings, all 0 when a folder does not name them: older folders keep their picture to the byte. Recipe: `graphs/mars-worn-stones.json`.

- **Shapes** (made with the site folder, by a tool that is not in this repository): facets, edges and chips instead of pebbles. Number, places and heights of the stones stay;
  outlines change. The buried part goes 14 % of the width deeper, so uneven ground shows no gap.
- **Face** (`SITE_STONE_GRAIN`): three patterns, one for each way a face looks, blended. No side stretches the grain any more. Pits of two
  sizes, dust in the hollows of the tops, less sheen. `SITE_STONE_FLUTES`: grooves along the wind, `SITE_FLUTES_TOWARDS`.
- **Foot** (`SITE_STONE_SKIRT`, `SITE_STONE_TAIL`): grey grains around, fine sand behind, `SITE_TAIL_TOWARDS`. Light only: no mesh, no contact.

PUBLISHED at Jezero: pits at every scale, wear, grey grains of 1 to 2 mm at the foot, redder soil in hollows of the tops (Bell et al. 2022,
doi 10.1126/sciadv.abo4856); grooves towards 94 +- 7 degrees, tails towards 285 +- 15 (Herkenhoff et al. 2023, USGS 70239830).
INVENTED: every shape, pit, groove and tail, the width of the skirt. No ground photo was read, so no likeness is claimed.

## Beds in the slabs

Three settings, 0 when a folder does not name them: older folders keep their picture to the byte. Recipe: `graphs/mars-bedded-slabs.json`.

- `SITE_BEDS`: metres, how thick the layers that resist are. A slope of thin layers is drawn as steps that follow the hill as contour lines
  do: flat on top, a steep lit face, a dark hollow under it. `SITE_BED_DIP`, `SITE_BED_TOWARDS`: how much and which way the layers go down.
- With beds the slabs' borders are the true nearest ones (no straight cuts), and the shade of an edge takes five short steps, not two.
- Drawn in the light only: the mesh, its heights, contact and walking do not change. No pipeline was added. Cost on a graphics card: not measured.

PUBLISHED at the delta front of Jezero: thin planar layers, caps of 5 to 15 cm that resist (Broz et al. 2024, doi 10.1029/2024JE008520; Stack et al.
2023, NTRS 20230000582), going down 5 to 8 degrees to the south-east. INVENTED: where each layer ends, its exact thickness, its ragged edge.

## Gravel and chips

Two settings, 0 when a folder does not name them: older folders keep their picture to the byte. Recipes: `graphs/mars-gravel.json`, and `graphs/mars-gravel-and-beds.json` with the beds.

- `SITE_GRAVEL`: stones 1 to 4.5 cm wide near the eye, tried against the eye's and the sun's rays like the small stones above. 1 is what the
  law of sizes gives when it is carried on below what was counted: a SUPPOSITION. `SITE_CHIPS`: more of them around the wide stones. INVENTED.
- Each kind leaves before it is a few pixels wide, so it does not flicker. Light only: no depth, no contact, no wheel feels them.
- Up to three more kinds tried for each ground pixel near the eye. Cost on a graphics card: not measured.

## Small dunes

One more file, `dunes.f32`. A folder that does not name it keeps its picture to the byte. No shader and no setting was added.

- Triangles over the terrain, in the ground's color, so the ground's shader draws them: outline, shade in the shadow map, small stones half
  buried. Their slope comes from the near map (blue), on the ground and on the dune alike, so no line shows at the foot.
- The stones' list never holds a dune. `SolidRocks.Dunes` reads the same triangles apart: Perseverance's wheels and the walker go over them,
  Ingenuity lands beside them. Sand that gives way is not simulated. Only with
  `PLANETARY_DUNE_CONTACT=1` and a switch for rocks (docs/sites-menu.md); otherwise everything goes through them.
- MEASURED: where each crest is, its length, width and direction, seen alike in three orbital photos. A fourth photo, not used, agrees better with
  the ground after than before (0.49 against 0.15). ESTIMATED: heights, from the light, times 0.6. SUPPOSED: the profile, a crest and two flanks that
  soften at the foot, and the fine ripples on it. Memory: 40 MB at Jezero. Cost on a graphics card: not measured.

## Ledges

One more file, `ledges.f32`. A folder that does not name it keeps its picture to the byte. No shader and no setting was added.

- Layers of bedrock that resist, broken in blocks, standing out of a slope along the lines where the layer cuts the relief. Drawn with the stones' own
  look, so a steep face has its grain; their color and the width of the block come with each corner. They follow the stones in one buffer.
- For the eye only, like the small dunes: never in the stones' list, nothing touches them.
- MEASURED: slope (1 m relief) and share of rock (photo), which say where there can be any. PUBLISHED at the delta front of Jezero: layers of 5 to 15 cm
  that resist, going down 5 to 8 degrees to the south-east. INVENTED: every block, its exact thickness, its breaks. Cost on a graphics card: not measured.

Their blocks are closed shapes with ragged outlines, broken on every side. Chips lie in front of them, and low banks of sand (`dunes.f32`) cover their foot: INVENTED.

## Light on faces in the shade

`SITE_BOUNCE`, 0 when a folder does not name it: older folders keep their picture to the byte. Recipes: `graphs/mars-lit-shade.json`, `graphs/mars-lit-shade-and-beds.json`.

- 1: a face turned from the sun looks on the strip of its own shade, then on sunlit soil. The share of each is the plain geometry of a long wall on flat
  ground, so it follows the height of the sun; before, a fixed third. The soil sends back the color drawn around the stone, read in the near map.
- WORKED OUT, not measured. Flat ground does not change. It holds for the stones, the small stones and the ledges. Cost: one more read of a map for each pixel of stone.

## Small stones in the shade

`SITE_FOOT_SKY`, 0 when a folder does not name it: older folders keep their picture to the byte. Recipes: `graphs/mars-foot-sky.json`, `graphs/mars-foot-sky-and-beds.json`.

- 0: the sky lost at the foot of a small stone was a round patch as wide as its uncut egg. The stone, cut on four sides, is narrower: in the shade a dark ring showed around it.
- 1: the patch follows the stone's own outline, half the sky at the foot at most, gone within half a width. WORKED OUT, not measured.
- 1 also: a far stone that melts into the ground takes the ground's shade too; before, it melted into sunlit ground, a pale speck in the shade.

## A sea of sand

`SITE_CLEAN_SAND`, 0 when a folder does not name it: older folders keep their picture to the byte. Recipe: `graphs/mars-sand-sea.json`.

- 1: no stone and no gravel where the picture from orbit shows loose sand. The wind moves the dunes of Gale: a pebble on their slope would be wrong.
- The large ripples of a dune may come as relief too, in `dunes.f32`: their place READ from orbit, their height and slopes PUBLISHED for that dune (Ewing et al. 2017), the profile of each one ASSUMED. For the eye only.

## Grain of the ground in the shade

`SITE_SKY_SIDE`, 0 when a folder does not name it: older folders keep their picture to the byte. Recipes: `graphs/mars-sky-side.json`, `graphs/mars-sky-side-and-beds.json`, `graphs/mars-sand-sea-sky-side.json` (Gale).

- 0: the sky is a quarter brighter on the sun's side. In the shade the ground's grain almost went.
- 1: worked out from the dust the engine already assumes, which sends light forward: `exp(0.86 cos(sun) n)`, within 0.1 of the sum up to 60 degrees of slope. For the ground's small relief only: flat ground, hillsides and stones keep the light they had.
- WORKED OUT by single scattering, a quarter of the light ASSUMED even. Not measured.
- With `SITE_CLEAN_SAND` and `SITE_TINT` together, sand the wind moves gets no crumbs, only its ripples.

## Small ripples far off

`SITE_RIPPLE_FAR`, 0 when a folder does not name it: older folders keep their picture to the byte. Recipes: `graphs/mars-far-ripples.json`, `graphs/mars-far-ripples-and-beds.json`, `graphs/mars-sand-sea-far-ripples.json` (Gale).

- 0: one look at the middle of each pixel. Far off, the crests bend inside a pixel and make rows of dots that turn as the eye moves.
- 1: four looks along the pixel, then the crests fade between 12 and 4 pixels each, and all of them where a pixel is 10 to 28 cm long on the ground.
- A filter: it takes detail away far off and adds none. Close by, nothing changes.

## Stones half taken by a dune

`SITE_STONE_SUNK`, 0 when a folder does not name it: older folders keep their picture to the byte. Recipe: `graphs/mars-sunk-stones.json`.

- 0: the shade of a stone starts from the plane it was set on. Where a small dune is drawn over its foot, the shade came out too long, or was missing where the sand took more than 0.6 of the stone.
- 1: the map of stones carries the depth of that sand, and only what stands out of it gives shade. It needs `SITE_STONE_FORM` and `SITE_STONE_SKY` at 1.
- WORKED OUT, not measured: the stones are INVENTED, the height of the dunes ESTIMATED. For the eye only, no contact changes.

## Small stones that keep still

`SITE_GRAVEL_CALM`, 0 when a folder does not name it: older folders keep their picture to the byte. Recipes: `graphs/mars-calm-gravel.json`, `graphs/mars-calm-gravel-and-beds.json`, `graphs/mars-sand-sea-calm-gravel.json` (Gale).

- 0: the edges of a small stone, drawn by the ground's shader, get no help from the engine's own smoothing. Some take less than a pixel and flicker when the eye turns.
- 1: outline, cuts and shade each take about two pixels, from how fast the edge comes across the ray. A filter: no stone more, none less, no new detail.

## The photo's own brightness, kept

`SITE_KEEP_MEAN`, 0 when a folder does not name it: older folders keep their picture to the byte. Recipes: `graphs/mars-kept-mean.json`, `graphs/mars-kept-mean-and-beds.json`, `graphs/mars-sand-sea-kept-mean.json` (Gale).

- 0: the tone read from the photo already holds what is darker in a hollow, and the soil was darkened there a second time, by up to 13 %. The small pits of the rock took off 3 % more.
- 1: a hollow changes the soil's hue only, and the pits are drawn around their own mean. Checked by `essais/clarte-moyenne.py` in the brick chain.

## Shade that keeps still

`SITE_SHADE_CALM`, 0 when a folder does not name it: older folders keep their picture to the byte. Recipes: `graphs/mars-calm-shade.json`, `graphs/mars-calm-shade-and-beds.json`, `graphs/mars-sand-sea-calm-shade.json` (Gale).

- 0: the edge of a stone's shade is spread over a pixel as if only the height of the sun set how fast it comes. Beside a steep stone it was sharper than that and flickered.
- 1: two more looks at the stone's shape give its slope where it stops the ray, and the edge is spread by that. A filter, no new detail.
- The outline of the stones themselves is triangles: only the engine's own `PLANETARY_MSAA` smooths it.

## Small stones on a dune's side

`SITE_PEBBLE_PLANE`, 0 when a folder does not name it: older folders keep their picture to the byte. Recipe: `graphs/mars-gravel-on-dunes.json`.

- 0: a small stone drawn by the ground's shader starts from the slope of the measured ground. A small dune lies on top of it, and the shader only knows its light: on its side a stone came out up to twice too tall, its shade too short.
- 1: it starts from the triangle that is drawn, where the two slopes differ by more than about 2 to 5 degrees. Elsewhere nothing changes.
- GEOMETRY: no stone more, none less. The stones are INVENTED, the height of the dunes ESTIMATED. For the eye only.

## Soil strewn with small stones

`SITE_PEBBLED`, 0 when a folder does not name it: older folders keep their picture to the byte. Recipe: `graphs/mars-strewn-soil.json`.

- 0: gravel gathers in clumps, small ripples run over all the sand, and the soil's grit is drawn on squares. Under low sun that looked like woven cloth.
- 1: pale broken stones 1 to 4.5 cm wide everywhere but on the small dunes, crumbs of 4 to 10 mm between them, ripples on the small dunes only, and a grit with no thread in it.
- Seen on PIA24430 (NASA/JPL-Caltech), the first ground photo from Perseverance's front hazard camera: many small pale stones, no small ripples between the slabs. Its scale is NOT measured, so share and sizes are CHOSEN by the look. Every place is INVENTED. For the eye only.

## Uneven soil and loose stones

`SITE_SOIL_RELIEF` and `SITE_COBBLES`, 0 when a folder does not name them: older folders keep their picture to the byte. Recipe: `graphs/mars-uneven-soil.json`.

- `SITE_SOIL_RELIEF`: the survey says nothing below a metre or two, so bare soil lay as flat as a sheet. Swells and hollows of 0.2 to 5 m, about 8 % as high as wide, for the light only.
- `SITE_COBBLES`: loose fields of stones 4.5 to 20 cm wide, on top of what the law of sizes leaves to the ground's shader.
- Both are INVENTED. No height changes, nothing to touch. For the eye only.

## Ground drawn in polygons

`SITE_POLYGONS`, width in metres, 0 when a folder does not name it: older folders keep their picture to the byte. Recipe: `graphs/mars-polygons.json`.

- Low domes between shallow troughs, as on the frozen plains of Mars. On at Phoenix only.
- PUBLISHED for Phoenix: polygons of 3 to 6 m (Mellon and others 2008). Outlines, places and the depth of 1 to 9 cm are INVENTED.
- For the light only: no height changes, nothing to touch.
- The same change turns `SITE_PEBBLED`, `SITE_SOIL_RELIEF` and `SITE_COBBLES` on at InSight, Phoenix, Eagle (soil relief only), Spirit, both Vikings and Pathfinder. Their strength is CHOSEN by the look, not measured.
