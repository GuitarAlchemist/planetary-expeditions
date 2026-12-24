# CAHVOR reference camera oracle (CPU diagnostic)

This standard-library Go command independently projects native band-major
XYZ points through the CAHVOR camera model in a PDS label. It also computes
the centered undistorted pinhole camera basis and focal length used by the
Vulkan reference view. It reads no photo pixels and does not fit a camera.
It does not demonstrate independent triangulation accuracy, unknown backs
of rocks, albedo, material quality, or geographic registration.

## Run (local private inputs only)

    cd experiments/stereo-reference
    go test -count=1 -v ./...
    go run . --label <local-XYZ.xml> --xyz <local-XYZ.IMG> --stride 8 --max-error 0.001

If source identity is part of the experiment, pass both --label-sha256 and
--xyz-sha256 from the frozen receipt. Hashes are checked before projection.
The tool rejects missing required camera components, non-finite/degenerate
axes, unsupported shape/layout, incorrect file length, invalid projected
points and excessive max error. All-zero XYZ samples are skipped as
missing observations and reported separately. The stride and coverage
are part of the receipt; one good point does not imply full support.

Only one native CAHVOR model and one three-band IEEE754MSBSingle array in
Band/Line/Sample order with sequence numbers 1/2/3 and Last Index Fastest are supported. Deliberately not a general PDS
decoder. No dependencies, GPU, network, source images, or derived data in CI.
The independent synthetic tests include known off-axis points, nonlinear
distortion, principal point and radial-parameter mutants, bad labels,
behind-camera points, wrong source hashes and missing/truncated XYZ data.

## Private source diagnostic, not checked into this repository

On three locally held Mastcam-Z XYR products, sample every eighth pixel
in both axes. All source camera parameters are read from their own labels.

| Sol | Samples | Median error (px) | P95 (px) | Max (px) | Rectified vertical FOV |
| --- | ---: | ---: | ---: | ---: | ---: |
| 3 | 23,672 | 0.0001133 | 0.0002624 | 0.0003448 | 14.6540 degrees |
| 15 | 19,639 | 0.0003779 | 0.0006503 | 0.0007182 | 5.0940 degrees |
| 16 | 23,228 | 0.0001438 | 0.0003210 | 0.0004352 | 7.9921 degrees |

No invalid projections at this stride in any of the three inputs. These
numbers check the labeled camera convention against its own XYR product.
Keep measurements, products, source photos, transformed images and derived
assets private unless their redistribution rights have been established.
