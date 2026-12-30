# Pictures of Candor on foot, from Jezero and back

`PLANETARY_CANDOR_CAPTURE=1`, then `--candor-capture RUN` from the repository's folder. In a hidden window of 3840 x 2160 it
draws Jezero, walks alone in south-west Candor Chasma, Valles Marineris, and draws Jezero again. It has no key, no mouse and
no loop: nobody can walk there with it. The ordinary scene has no new key.

| Read or written | Where |
| --- | --- |
| Candor, eleven files | `data/cache/valles-candor/` |
| Jezero, the landing tile | `data/cache/jezero-landing.json` and `.f32` |
| Thirteen pictures and `frames.jsonl` | `artifacts/candor-capture/run-RUN/`, which must be new |

| What | Where it comes from |
| --- | --- |
| Relief underfoot, 641 x 641 posts 1.01 m apart | measured, HiRISE DTEEC_001918_1735_001984_1735_U01 |
| Relief around, 4 m then coarser grids | the same HiRISE relief, then MOLA at 463 m |
| Brightness of the ground | measured, HiRISE picture PSP_001918_1735, with the shadows of its own hour |
| Position of the Sun | computed for the hour of that picture (about 288 degrees, 35 degrees up) |
| Hue, sky, haze | illustrative |

Nothing is smoothed, filled or added: no stone, no grain. The files stay outside the repository.

- **Which files.** The app keeps the name, the exact length and the SHA-256 of all thirteen files (`MeasuredPlace.Candor`,
  `CandorCapture`). Lengths are compared before a byte is read. Files stay open while the place is read. Links, junctions,
  network folders and any path of one's own are refused, and so is any other `PLANETARY_*` setting but the two for words.
- **Which place.** Product, anchor, frame, start, and the size and spacing of every grid are in the app too, and are compared
  with the descriptions. The corners drawn are then compared with the measured posts, one by one.
- **Slopes.** `SlopeStop` refuses a step that touches a drawn face steeper than 30 degrees, or a cell beside unknown
  ground. Nobody can walk off such a face either, so a place opens only where one can stand. The limit is a choice for a
  walker, not a measurement. The relief has 1 m posts, so a ledge smaller than that is not seen.
- **Brightness.** 128 is the mean of the tile and 0 means no picture. One picture shows the plain ground.
- **Air.** The haze has the density of the place's own height. `PlaceAir` changes one call of the ordinary look as it is
  read, so no shader is edited.
- **Not physical.** The picture already holds its own shading, and the scene lights the relief again.

Checks: `dotnet run --project experiments/place-walk-check [-- data/cache/valles-candor]`, without a window. The capture fails
unless Jezero comes back byte for byte and all thirteen pictures were drawn at that size.
