# SuperCam Hedgehog bricks (experimental, HOLD)

Question: can a few procedural bricks, sized in millimetres from one real rock,
reproduce the contrast of ground on that rock they were not fitted to?

Answer: a display-contrast experiment, not a physically measured material or
a realistic reconstruction. Status **HOLD**, `renderAllowed=false`,
`materialStatus=NOT_MEASURED`. Do not render it as is.

## Run

Go standard library, CPU only, about ten seconds. Nothing is downloaded.

    cd experiments/supercam-lego
    go run . -in <folder with the two mosaics and XML labels> -out ../../artifacts/<new folder>
    SUPERCAM_DIR=<same folder> go test -count=1 .

Without `SUPERCAM_DIR` the two tests that need the pictures are skipped. CI
runs synthetic contract, Haar, mask/split and unsupported-evidence controls. The
output folder must not exist. It receives `receipt.json`, `recipe.json` and
`preview.png` (unseen rock, recipe, one-size control). Keep all three in the
ignored `artifacts/`: the preview contains mosaic pixels and the
[rights](../photo-decomposition/EXTERNAL-REFERENCE-SOURCES.md) are unresolved.

## Observed and assumed

`observed_calibration` holds what the pixels say, in ln(display luminance):
contrast in seven image-scale bands (Haar differences), bright neutral
patches (glint candidates), dark patches (cavity candidates) and warm-toned cover.
These are **not radiance**. The files are 8-bit browse pictures with an
undocumented display curve. The three calibrated frames were not available.

`hypotheses` holds albedo, slope, roughness and cavity depth. Each is a range
marked `ASSUMED` with its reason. One light direction cannot split pigment from
relief. The two illustrative scenarios are not uncertainty bounds: coupled
pigment, relief, illumination and display processing may yield other values.
The program refuses a recipe that
claims a measured material or allows rendering.

Bricks: four grain sizes plus one bright-patch layer. Dark patches are only
counted, not interpreted as measured depths. Warm cover is a dust candidate,
not dust. Unsupported bands or patches lead to an explicit refusal.

## Guards

- The four inputs are pinned by SHA-256, and each label must describe its file.
- Scale comes from the captioned 1 cm bar. This is a nominal projection in the
  image, not a measured tangent metric on the inclined rock.
- Title, scale bar, rim and the whole row of measurement marks are barred, in
  both mosaics. The annotated image supplies an exclusion mask, not texture
  samples. The full-image support and scale are determined before the split.
- Calibration uses the left of the rock and the holdout the right. A test
  replaces the holdout display values and checks that the recipe stays
  identical with the support and scale frozen, not that preprocessing is blind.

## Result

The local experiment compares relative display-contrast errors for eight
seeds against a two-parameter power law, a single-scale control and reordered
scales. Local numeric results and derived recipes remain in ignored artifacts;
no recipe or image samples are published. Matching RMS contrast does not
establish a match in spatial arrangement, material or realism.

The first draft used seven grain sizes. Two came out at zero on the calibration
rock, so every second size was kept. The holdout score had already been printed
by then; the choice rests on the calibration gains, but the holdout is not blind.

## Limits

- Same rock, Sol and light: this is not an independent target.
- Both mosaics use the same three frames. The difference between their
  contrast statistics shows sensitivity to processing, not a calibrated error
  bound or independent validation.
- Bright-patch cover does not transfer reliably to the holdout.
- Real glints gather on facet crests. Here they are scattered, and rims, cracks
  and direction are missing.
- The finest sizes may show lens blur and stitching as much as rock.

Next: match the three calibrated RMI frames named in the receipt, then test a
different rock. Not wired to the F# graph evaluator or renderer. The synthetic
CI job does not download or validate the real archive products.
