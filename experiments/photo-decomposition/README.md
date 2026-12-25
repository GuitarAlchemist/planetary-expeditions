# Reversible photo decomposition and multilevel pixel bricks

**DIAGNOSTIC_ONLY.** CPU Go standard library; no download, AI service,
GPU, material classifier, or camera registration. Supply your own local
image and metadata. No source photo, generated coefficient, capture or
private evidence manifest is included.

## Exact arithmetic

Three undecimated separable binomial filters ([1,4,6,4,1]/16) use
dilations 1,4,16 pixels, clamped boundaries and integer rounding after
each pass. The signed coefficients telescope:

     c + (b-c) + (a-b) + (src-a) = src

All source and blur codes are in [0,255]. Signed coefficients are stored
in opaque RGB16 PNG as 32768 + signed value; preview RGB8 files are not
the coefficients. The independently computed convolution/storage test
checks this contract. No formal verification of the Go implementation
or PNG library is claimed.

The bands overlap spectrally; squared energies are not an orthogonal
partition. Display RGB codes are not intrinsic albedo, light, physical
roughness or metres. A pure illumination step has high-frequency energy.

## Mission batch

From this directory, with an explicit local manifest and source root:

```powershell
go test -count=1 ./...
go vet ./...
go run . batch manifest.json source-directory new-output-directory
go run . recompose new-output-directory/photo-ID independent-output.png
```

The manifest is a JSON object with Schema
`planetary.photo-decomposition.batch.v1`, ArchiveURL (official Mars 2020
raw-image archive URL), and Photos array. Each entry has ID, SourceID
(official archive image ID), URL (that image's official raw-image page),
File (relative local filename), SHA256 (exact local source bytes), Sol,
Camera, Width, Height, and ClassCandidate. Allowed manual candidate
classes are terrain-candidate, rover-dominant-candidate,
flat-field-or-sky-candidate and unknown. The tests generate synthetic
valid and invalid examples. The tool does not retrieve or authorize a URL.

Source paths must remain within the explicit root. Bounds: opaque
PNG8/JPEG, 24 MiB, 4096 per side, 4,194,304 pixels per source, 64 photos
and 64,000,000 attempted decoded pixels per batch. No silent resize.
JPEG YCbCr->RGB8 uses the existing upper-8-bit conversion contract;
PNG8 channels remain exact. Exact bytes or decoded RGB8 duplicate
sources skip with DuplicateOf. Conflicting bytes for the same source ID
are rejected. Invalid entries are recorded individually; valid others
continue, PARTIAL and exit 1. Existing output directories refused.

Each accepted source emits exact coefficient PNGs, a compatible
recipe.json, recomposed.png and hash-bound bricks.json, plus the batch
summary. Full-resolution bands are tiled without overlaps and holes:

| Layer | Tile size | Filter dilation | Complete support radius |
| --- | ---: | ---: | ---: |
| Base | 256 px | 16 px | 42 px |
| Coarse | 128 px | 16 px | 42 px |
| Intermediate | 64 px | 4 px | 10 px |
| Fine | 32 px | 1 px | 2 px |

The catalog contains source ID, coefficient PNG digest, rectangle XYWH,
clipped support rectangle, explicit edge clamp marker, scale in pixels,
signed range and display luma RMS. These are image-space coefficient
slices, not physical LEGO geometry. Archive and metric coverage UNKNOWN,
physical seed status NOT_MEASURED. Candidate labels cannot affect the
bricks. Separate stereo/pose validation, native support mask, metres/
pixel and uncertainty must precede physical geometry admission; material
and illumination need separate evidence.

For sparse comparisons, the optional stereo path checks input pairing,
metric scale and independent support. Unsupported bands remain
NOT_MEASURED. Original single-photo ROI and recompose paths are also
available; run the executable without arguments for usage. A human ROI
is a hypothesis, not automatically a class or native mask.

## Tests

Coverage includes exact reconstruction and coefficient-tamper refusal,
JPEG and PNG bounds, every-level tile coverage, source ID conflict,
source hash and path traversal rejection, exact byte and grid dedup,
candidate-label leakage refusal, illumination-step and checkerboard,
independent arithmetic oracle and stereo support failure.
