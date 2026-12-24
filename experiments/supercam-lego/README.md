# SuperCam Hedgehog bricks (experimental, HOLD)

Question: can a few procedural bricks, sized in millimetres from one real rock,
reproduce the contrast of ground on that rock they were not fitted to?

Answer: yes for contrast at each size, no for the look. Do not render it as is.

## Run

Go standard library, CPU only, about ten seconds. Nothing is downloaded.

    cd experiments/supercam-lego
    go run . -in <folder with the two mosaics and XML labels> -out ../../artifacts/<new folder>
    SUPERCAM_DIR=<same folder> go test -count=1 .

Without `SUPERCAM_DIR` the two tests that need the pictures are skipped. The
output folder must not exist. It receives `receipt.json`, `recipe.json` and
`preview.png` (unseen rock, recipe, one-size control). Keep all three in the
ignored `artifacts/`: the preview contains mosaic pixels and the
[rights](../photo-decomposition/EXTERNAL-REFERENCE-SOURCES.md) are unresolved.

## Observed and assumed

`observed_calibration` holds what the pixels say, in ln(display luminance):
contrast at seven sizes from 0.05 to 3.3 mm (Haar differences), bright neutral
patches (facet glints), dark patches (cavity shadows) and warm-toned cover.
These are **not radiance**. The files are 8-bit browse pictures with an
undocumented display curve. The three calibrated frames were not available.

`hypotheses` holds albedo, slope, roughness and cavity depth. Each is a range
marked `ASSUMED` with its reason. One light direction cannot split pigment from
relief, so each size gets both extremes. The program refuses a recipe that
claims a measured material or allows rendering.

Bricks: four grain sizes plus one glint layer. Cavities are only counted; five
in all is too few for a size law. Warm cover is a dust candidate, not dust.

## Guards

- The four inputs are pinned by SHA-256, and each label must describe its file.
- Scale comes from the 1 cm bar (391 px, 0.0256 mm per pixel).
- Title, scale bar, rim and the whole row of measurement marks are barred, in
  both mosaics. The annotated one never feeds the recipe.
- Calibration uses the left of the rock and the holdout the right, 8.2 mm apart.
  A test replaces the holdout with noise and checks the recipe stays identical.

## Result

Mean relative error over the seven sizes, against the holdout:

| Model | Error |
|---|---:|
| Recipe, eight seeds | 4 to 9% |
| Two-number power law, eight seeds | 11 to 14% |
| Best single size | 45% |
| Same bricks, sizes reversed | 64% |

The first draft used seven grain sizes. Two came out at zero on the calibration
rock, so every second size was kept. The holdout score had already been printed
by then; the choice rests on the calibration gains, but the holdout is not blind.

## Limits

- Same rock, Sol and light: this is not an independent target.
- Both mosaics use the same three frames. In the annotated stitch every contrast
  is 16 to 21% lower, so absolute strength is no better known than that.
- Glint cover on the holdout is a third of the calibration value.
- Real glints gather on facet crests. Here they are scattered, and rims, cracks
  and direction are missing.
- The finest sizes may show lens blur and stitching as much as rock.

Next: read the three calibrated RMI frames named in the receipt, then test a
different rock. Not wired to the F# graph evaluator, the renderer or CI.
