# A real place seen by a camera in the air, from Jezero and back

`--camera-place PLACE.json --terrain JEZERO.json [--capture-dir NEW_DIR] [--size WIDTHxHEIGHT]` opens Jezero. `V` goes to
the place, `J` comes back to Jezero where it was left. It is a separate start: the ordinary scene has no new key.

The only place known is `olympus-pangboche`, on the rim side of Pangboche crater, 7.5 km from the highest point of Olympus Mons.

| What | Where it comes from |
| --- | --- |
| Square under the camera, 512 x 512 posts 1.01 m apart | measured, HiRISE DTEEC_005533_1975_005388_1975_A01, unchanged |
| Relief around, 20 m, 100 m, 1 km grids | the same HiRISE relief, averaged over 16 x 16 posts; MOLA at 463 m beyond it |
| Color, sky, position of the Sun | illustrative |

- **Camera only.** The stage has no ground (`Stage.Ground` is null), so nothing walks, hops, drives or lands. No robot,
  rover or aircraft is loaded in this start.
- **Its own place.** The app finds it by name and keeps its anchor, product and the SHA-256 of every file
  (`CameraPlace.Known`). A file signed again with other heights is refused. East, north and up start from its own anchor.
- **Limits of the camera.** 10 m inside the square, 5 m above the relief around it, 150 m above the anchor. It moves in
  straight lines and never follows the relief. These are choices, not measurements.
- **HiRISE and MOLA do not meet.** Where the first ends there is a real step in the data, 11.6 m in the middle case and
  up to 145 m for 95 % of the posts, mostly inside the crater. It is not a cliff on Mars. It is left as it is, and said on screen.
- **No haze.** The haze made for Jezero belongs 24 km lower. The sky is Jezero's and is illustrative.

Checks: `dotnet run --project experiments/camera-place-check [-- PLACE.json]`, without a window. `--capture-dir` flies
alone, writes pictures and `frames.jsonl`, and fails unless Jezero comes back byte for byte.
The data files stay outside the repository.
