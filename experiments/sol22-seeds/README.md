# Sol 22 rock seeds from stereo geometry

**Question.** Can the NASA stereo geometry of Sol 22 (rocks 14 to 33 m away)
give useful rock shape seeds, and do they match the Sol 3 close-up seeds?

**Answer: not yet. Status HOLD.**

- Rock faces: `NOT_MEASURED`. Only 8 windows in the whole picture are tilted
  toward the camera, all in the calibration half. The rule needs 12 plus 8, so
  no other split could fix this.
- Visible patches of any tilt: 6 candidate seeds. As a set they describe the
  holdout a little better than one seed, but no better than 6 random windows.
  Only seed 3 has relief clearly above the estimated range noise.
- Comparison with Sol 3: `NOT_MEASURED`.

## Run

    go test ./...
    go run . -sol22 <Sol 22 folder> -sol3 <Sol 3 seed folder> -out ../../artifacts/sol22-seeds

Go standard library only, a few seconds of CPU. Every input is checked by
SHA-256, and an existing output folder is refused. Set `SOL22_REFERENCE` to the
Sol 22 folder to run the test on the real files.

## Numbers

| Check | Result |
| --- | --- |
| Reprojection, 1,085,472 points | median 0.0002 px, p95 0.0005, max 0.0009 |
| Baseline from camera centres | 0.2436 m |
| Valid pixels | 54.9 % |
| Step across the view | 1.0 mm at 15 m, 2.0 mm at 30 m (median) |
| Step along the view, one picture row | 3.7 to 17.4 mm (medians), p90 up to 38 mm |
| Range noise, estimated | 6 mm at 15 m, 26 mm at 30 m for 0.1 px; three times that for 0.3 px |
| Smallest block and feature used | 25 mm and 50 mm across |
| Windows, any tilt | 22 calibration, 11 holdout |
| Windows with every pixel valid | 7 and 6: too few |
| Energy distance to holdout, lower is better | set 0.56, one seed 0.60, random sets 0.55 (median), shuffled cells 1.36 |

Samples are millimetres apart, but the detail is not that fine. The product
label says NASA smoothed range with a window of 7 to 17 pixels, so a height
sample here is never narrower than that window.

## Method

A window is 4 x 4 cells, 100 mm across. Each cell is at least 90 % observed;
missing pixels are skipped, never filled. Windows with a step of more than 0.1 m
per pixel along the view are refused as hidden edges. The left half of the
picture calibrates, the right half is held out, with a 128 pixel gap. The local
plane is removed, then a Haar transform gives energy per block size, with
left-right and up-down kept apart: the putative up-down stretch by 1/facing is only a heuristic, not a measured tangent metric. Real foreshortening can run along either image axis or rotate. Directional physical transfer remains NOT_MEASURED.

The exploratory split used the 90 % rule after counting supported windows in both halves, before any band energy
was read. After the first holdout score only labels changed: a plain "PASS"
became a more careful verdict, and seeds above noise are now listed.

## Why there is no Sol 3 comparison

- The holdout has no window seen squarely enough. Most others are stretched more
  than twice along the slope, so their blocks do not have the Sol 3 shape.
- No Sol 22 band is clearly above the estimated noise in both halves.

Sol 3 support is not the obstacle: its tile has 28 windows of 100 mm with
enough real heights. The invented heights in that tile are never used.

## Limits

- Reprojection tests the frame and pixel grid, not absolute accuracy.
- The noise is an estimate that treats cells as independent. Some bands fall
  below it, so it is probably too high at short distances; the true error is
  unknown.
- One scene and one viewpoint. Windows may share a rock.
- A window is a visible patch, not an identified rock. Backs are unknown.
- Nothing here measures material, albedo, roughness or minerals.
- NASA-derived files stay in the ignored `artifacts/` folder.

## Reference identification

The official PDS science products are identified by these public product IDs
(see the [instrument team's stereo reference](https://mastcamz.asu.edu/mars-rocks-stereoscopic-corner-3/)):

- ZL0_0022_0668905215_098RAD_N0030770ZCAM07000_1100LUA01
- ZR0_0022_0668905215_098RAD_N0030770ZCAM07000_1100LUA01
- ZLF_0022_0668905215_098XYR_N0030770ZCAM07000_1100LUJ01

The local pinned receipts identify exact bytes. CI uses synthetic controls;
the optional real-file test needs these inputs locally. The filtered XYR
frame check is required at runtime, not an independent accuracy proof.
Any-facing noise statistics are exploratory; comparison requires a distinct,
qualified square-facing cohort with at least 12 calibration and 8 held-out
windows, and its own band evidence. This cohort has no holdout windows.