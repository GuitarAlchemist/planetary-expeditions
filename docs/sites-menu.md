# From place to place inside the scene

Off by default. `PLANETARY_SITES=<folder of the places>` with `PLANETARY_REAL_TEXT=1` adds one key to the ordinary Jezero
scene: **F5**, the list of places. Without it nothing is read, no key is taken and the pictures are the same, byte for byte.

| In the list | At a place |
| --- | --- |
| arrows and Enter, a digit, or the mouse | `W A S D` move, `R F` up and down, Shift faster |
| F5 or Escape closes it | arrows or drag look, Home starts again, F5 opens the list, Escape or F8 goes back to Jezero |

`P X K J N` stay free. While one is away, Jezero's walk, robots and pictures wait; they come back as they were left.

| Place | What one may do | Kept as decided |
| --- | --- | --- |
| Jezero, arrival | walk and drive | the ordinary scene; its bricks still come from `PLANETARY_SITE_BRICKS` |
| Jezero, front of the delta | low camera, 1.6 m clear | walking not decided; the relief ends about 300 m away |
| Jezero, front of the delta, sol 709 | low camera, 1.6 m clear | camera only: a trial; 203 m² of ground measured in Perseverance's stereo photos, the rest of the square filled and told apart (`MeasuredGround.cs`); standing stones and grain invented; with `PLANETARY_MEASURED_GROUND_DETAIL=1`, outlines of the slabs and gravel seen in the photo, for the eye only (below) |
| Valles Marineris, Candor | look around only | walking on hold: `StandingView` has no step to take |
| Olympus Mons, Pangboche | camera, 5 m clear of the relief, 1 m over the boulders | camera only; with its bricks: boulders and hue read from orbit, their shape, the gravel, the small stones and the grain invented; small bumps of the survey, seen on neither photo, smoothed for the eye only; no dust drawn in the air |
| Hellas, banded terrain | camera, 5 m clear | camera only; walls of the pit from a grid of 2 m; light and dark of the ground from the HiRISE photo at 51 cm; ribs, ledges and small bumps read in the same photo, their height worked out from the light, for the eye only; hue, stones, crust and fine grain assumed; with its folder `raccord`, the far relief is joined for the eye only (`FarSeam.cs`); without it, a false step of about 43 m stands to the west |
| Argyre, Galle crater | camera, 5 m clear | camera only; cliff from a grid of 2 m; cracks, light and dark of the ground from the HiRISE photo at 28 cm; bumps under 4 m, noise of the survey, smoothed for the eye only; hue, depth of the cracks, stones, crust and fine grain assumed; the refused false hill stays refused |
| Meridiani, Eagle crater | low camera, 1.6 m clear | camera only here; hues and albedos published for this very place, stones and grain invented |
| Arctic plain, Phoenix | low camera, 1.6 m clear | camera only here; the published grid is polar and kept: true north lies at azimuth 126; hues assumed |
| Chryse Planitia, Viking 1 | low camera, 1.6 m clear of the relief, over the rocks | camera only; places of the large rocks, light and dark read from orbit; one rock in three shows in one photo only; hues assumed from Pathfinder's; shapes, small stones and grain invented; the lander is not drawn |
| Utopia Planitia, Viking 2 | the same | the same, with 14,427 large rocks: the largest quarter is sure, half of the others less so |
| Ares Vallis, Pathfinder | the same | the same; hues worked out from ratios published for this very place |
| Gusev crater, Spirit | the same | the same; few large rocks, the nearest 114 m away; no colour ratio found for this place, hues assumed |
| Gale crater, Namib dune | low camera, 1.6 m clear | camera only here; the skyline is not settled against NASA's panorama and nothing was moved to fit it; hour of the sun assumed |
| Elysium Planitia, InSight | low camera, 1.6 m clear | camera only; the published coordinates belong to a frame 273 m from this relief's, so the place was found by fourteen small craters around it; share of stones published, light and dark read from orbit; hues assumed; every stone invented; the lander is not drawn |
| Meridiani, Victoria crater | low camera, 1.6 m clear of the measured and of the drawn relief, over the rocks | camera only; the whole crater in one tile; bumps of the survey under 5.6 m, which neither photo shows, smoothed for the eye, 2.5 m at most (`SmoothedRelief.cs`); 67 rocks read under the north wall; hues of Eagle, 6 km away, assumed; slabs, stones and grain invented |

With `PLANETARY_JEZERO_PLACES=1` and the globe on, the list also opens the map of the 29 places. It is a map to read.

## To add a place

1. Put its files in a folder of their own under the folder of the places.
2. In `Sites/SiteCatalog.cs`, add one line to `All` and a function that reads the files, checks them and returns a `SiteScene`:
   triangles near and around, an `ISiteView`, a sun, and four lines of words. Throw when anything is not as known.
3. Nothing else changes: the list, the keys, the way back, the memory and the checks go by the list. Twelve lines stand at full height on a picture 720 pixels high, the map included; more draw closer together, up to eighteen; the digits go to nine.

`SiteViews.cs` has three eyes: `PlaceView` (the sealed camera profiles), `TileView` (a low camera over any tile; with `StoneTops`, over its rocks too) and
`StandingView` (turns, never moves). `SiteLook` has three lights: `Plain`, `ThinAir`, `Bricks`.

## How it works

The list opens on the app's own Jezero only: its samples and all that is read of its description must be those of the tile the app starts with.

A place is read and checked away from the frames; the old one stays on screen until it is whole. Every file, the descriptions
included, must have the length and SHA-256 written in `Sites/SitePins.cs`; it is held open while it is read, and links and
junctions are refused. One place is read at a time: closing the list stops the reading between two files. A refusal is shown in the
list, and one stays where one was. The place owns every buffer, texture and pipeline it adds (`VulkanRenderer.Sites.cs`), and
leaving frees them; a place that the card refuses halfway gives back what it had taken.

Closing the list gives up a place that is still being read (`PlaceReader.cs`). Its reader looks every 4 MB, and between two files,
whether to stop; the work on what it read runs to its end. Whatever it brings then is thrown away, the next one begins only after it,
and at the end the app lets go of nothing before it has ended.

While the list is open or one is away, nothing moves at Jezero: the walk, the robots, the telescope and the scene mailbox refuse at once.

`PLANETARY_SITE_BRICKS_LIVE=1` follows the `site.json` of the place on screen, and Jezero's again on return. It is for trying settings:
a changed file is no longer the known one, so the place is refused at the next visit until the file is put back or its pin is renewed.

`PLANETARY_MEASURED_GROUND_DETAIL=1`, or `Start-Sites.ps1 -MeasuredDetail`, draws the measured ground of sol 709 with the folder
`affine` beside its files: outlines of the slabs, tone and gravel seen in the photo, colours of that photo, and an exposure of its own.
No height changes, so wheels go through the drawn pebbles, 2.8 cm high at most. Off until a real card has timed it. Where the light
shared by every place is on (`PLANETARY_CLEAR_LIGHT`), the place gives up its own exposure, so that it is never brightened twice.

Rocks stop nobody unless asked: with nothing set, the robots and the walker move and look as they did before. Each change has its
own switch, off until it is `1`, because none has been qualified on a real card yet:

| Switch | What it adds |
|---|---|
| `PLANETARY_ROCK_CONTACT` | the rover stops at rocks |
| `PLANETARY_DRONE_ROCKS` | the drone keeps out of them and lands beside them |
| `PLANETARY_WALK_ROCKS` | the walker stops at those higher than 30 cm |
| `PLANETARY_DUNE_CONTACT` | the small dunes carry the wheels and the walker, the drone lands beside them; needs the switch of each |
| `PLANETARY_ROVER_CLIMB` | the rover goes over rocks of 40 cm or less; needs `PLANETARY_ROCK_CONTACT` |
| `PLANETARY_ROVER_ROLL` | its wheels turn |
| `PLANETARY_ROVER_STEER` | its corner wheels steer; needs the two for rocks and climbing |

`PLANETARY_SOLID_ROCKS=1`, or `Start-Sites.ps1 -SolidRocks`, turns them all on; `0` for one of them then keeps that one out. The
bricks' own stones are in the same list (`SiteStones.cs`). The script opens Jezero with `jezero-arrivee-roches`, the thinner stones.
It clears first every setting it knows, so that nothing left over from an earlier run turns rocks on.

## When a place's look is not all there

Pangboche, Candor and Hellas also open without some of the folders they were delivered with. The first line on screen then says so,
`BARE RELIEF: folder briques is not there`, and so does the log. The tour refuses them instead, and so does a free visit with
`PLANETARY_SITES_WHOLE=1` or `Start-Sites.ps1 -Whole`, meant for a demonstration. Every other place is refused for want of a folder, by its name.
At the start the log has a line `SITES look of ...` for Jezero and for each place: are its folders there?

`Start-Sites.ps1 -Places FOLDER -Verifier` starts nothing. It compares every file with `scripts/places.sha256` and says what is missing or
changed. Whoever changes a place's files renews that list with the pins. `-List` names another list.

A `site.json` also says how many triangles its stones, dunes and ledges make. The app counts them in the files and refuses a description
that says otherwise, though the picture never depended on it.

## Candor's look

With the folder `valles-candor/aspect` Candor is dressed; without it, bare as before. `Sites/Dress` brings an earlier picture study of Candor to the visit: painted ground, 458 boulders placed from
two orbital photos, invented smaller stones, hills out to 900 m and a second shadow map of 7 mm texels around the start. The
drawing code and the surface are that study's, unchanged; the frame, the reading of the files and the way out are new. All
ten files are known to the byte. The relief, the walk and its stop never see any of it. Nothing of it exists at other places.

A second folder beside it, `valles-candor/aspect-fin`, lays a finer look over the first; without it the first look comes back, to
the byte. READ in the two photos: tone and dark sand for each pixel (25 cm on the tile and the mountain, 50 cm on the hills), the
way the layers run, how high each of the 458 boulders stands, from its shadow. The hills follow the producer's own 1 m relief out
to 1.5 km; the mountain's near side has none there, only a fill, so its crags are DEDUCED from the photo's shades. INVENTED:
plates, their steps and joints, gravel, shapes of stones, hues. The survey's bumps under 4 m, which neither photo shows, are left
out of the light on gentle slopes: no height moves, drawn or walked. Four pictures join the fine shadow map in set 1.

## Data and credits

**No terrain, photo or robot model is in this repository.** The folder of the places is made and kept apart, and the tools that
make it are not here yet. Every file is known by its SHA-256, so a folder made otherwise is refused. All that is measured comes from:

| Place | Relief (HiRISE, USGS controlled products, CC0) | Photos read for the ground |
| --- | --- | --- |
| Jezero, front of the delta | `JEZ_hirise_soc_006_DTM`, doi 10.5066/P9REJ9JN | `PSP_002387_1985`, `PSP_003798_1985`, `ESP_045994_1985`, `ESP_046060_1985` |
| Candor | `DTEEC_001918_1735_001984_1735_U01` | `PSP_001918_1735`, `PSP_001984_1735` |
| Pangboche | `DTEEC_005533_1975_005388_1975_A01` | `PSP_005533_1975`, `PSP_005388_1975` |
| Hellas | `DTEEC_025437_1410_025147_1410_U01` | `ESP_025437_1410` |
| Argyre | `DTEEC_003156_1280_002655_1280_A01` | `PSP_002655_1280` |
| Eagle | `DTEEC_021747_1780_022380_1780_U01` | `ESP_021747_1780`, `ESP_022380_1780` |
| Phoenix | `DTEPC_008591_2485_008644_2485_U01` | `PSP_008591_2485`, `PSP_008644_2485` |
| Viking 1 | `DTEEC_001521_2025_001719_2025_U01` | `PSP_001521_2025`, `PSP_001719_2025` |
| Viking 2 | `DTEEC_002055_2280_001976_2280_A01` | `PSP_002055_2280`, `PSP_001976_2280` |
| Pathfinder | `DTEEC_002391_1995_001890_1995_A01` | `PSP_002391_1995`, `PSP_001890_1995` |
| Spirit | `DTEEC_001513_1655_001777_1650_U01` | `PSP_001513_1655`, `PSP_001777_1650` |
| Gale, Namib dune | `MSL_Gale_DEM_Mosaic_1m_v3` (USGS, public domain) | `MSL_Gale_Orthophoto_Mosaic_25cm_v3` |

Far away: MOLA, 463 m, and HRSC with MOLA at Gale. Credits: NASA/JPL-Caltech/University of Arizona, USGS, NASA/GSFC, ESA/DLR/FU Berlin. Assumed hues follow the natural tones of NASA's
PIA16800 (NASA/JPL-Caltech/MSSS), taken at Gale. NASA endorses none of this.

## Known limits

- Seen only on Linux with software rendering. **Not verified:** Windows, a real graphics card, speed, 4K visits, places visited with the robots loaded.
- A shader descriptor check failed in one Windows trial of the stones' shade (`site-bricks`): it expected plain pictures where the app
  binds three arrays. The shaders and what is bound agree, and `sites-check --shaders` now refuses the version with plain pictures.
- Kept red, thresholds unchanged, among others: mean brightness of the delta's slabs seen from above, 8.9 % off the photo for 6 % allowed; shade missing at
  the foot of stones under a high sun (60 degrees), 23 to 44 % for 15 % allowed.
- Kept red at the new places: Viking 1's photo lies 2.0 m east of the relief's slopes for 1.5 m allowed; the skyline of Gale is not settled; half of Viking 2's
  rocks, the smaller ones, are not confirmed one by one.
- The wheels go through the small dunes and the ledges: those are for the eye only.
- No place was compared with a photo taken on its ground. Likeness is not claimed.

A fifth one, painted when the place opens (`FarShade`), holds the shadows of stones past the wide map, 60 m from the start: each
stone counts as half an egg, as wide and high as it is drawn, under the sun of the photos. Plates come in blocks of one to four
pieces, half of them whole. The mountain's tone keeps the photo's drawing with 1.9 times its contrast under 8 m, chosen by eye.

## Checks

- `dotnet run --project experiments/sites-check -c Release -- [PLACES [JEZERO.json BRICKS [SHADERS]]]`: no window. With the built app's
  `shaders` folder it also compiles the bricks' two shaders and compares the textures they read with those the renderer binds.
- `... -- --shaders SHADERS`: the same comparison with made-up settings, without any place. The automatic checks run it.
- `... -- --pins PLACES`: prints the length and SHA-256 of every file of the places, as `Sites/SitePins.cs` holds them.
- `PLANETARY_SITES_TOUR=1` with `--capture-dir`: from every place to every other, once each way. A place must be the same
  picture wherever one comes from, and Jezero the picture it was. Writes `tour.jsonl` with the memory at each step.
- `PLANETARY_SITES_TOUR=refusals` or `refusals:place,place`: fails each step of a place on the card in turn, and checks that Jezero comes
  back as it was. Run it under the Vulkan validation layer, which names whatever is left alive.

## Clear light and the colors of the picture

`PLANETARY_CLEAR_LIGHT` shows the whole picture (sky, ground, stones, robots) with one exposure, as a camera set for the ground would, and
bends the highlights so that nothing turns white. Unset, empty, `0` or `off`: every picture is the same as before, byte for byte. `1`: 3.6
times brighter at Jezero, less where the ground is pale or the published pictures of the place are darker (`PlaceExposure.cs`); a number above
1 and up to 4 replaces 3.6. The value is chosen beside a Navcam picture of sol 709 whose own exposure is not known: it measures nothing. It
works with `PLANETARY_MSAA`, not with `PLANETARY_HDR_COMPOSITE`, and up to 3840 x 2160.

With it on, the list (F5) has one more line, and C, there or at a place, switches the colors: as an eye would see Mars, or white-balanced as
NASA publishes some pictures. The switch is immediate, stays from place to place, and is back to the eye at each start. The words keep their colors.
