# Render scope evidence

This small, GPU-free comparator is independent of the renderer, capture runner, visual review and performance analysis. It tests **only** an explicit plan of compatible, hash-pinned screenshots. It does not prove a camera pose, classify Mars realism, or infer how a screenshot was produced. The capture producer must publish the context key; never assign equal keys to different inputs to obtain a pass.

With Go 1.22+ already installed (standard library only), from this folder:

```powershell
go test -count=1 ./...
go build -o ../../artifacts/render-scope.exe .
../../artifacts/render-scope.exe <path-to-plan.json>
```

The executable emits JSON to stdout: exit 0 = PASS, 1 = observed FAIL, 2 = NOT_MEASURED. `go run` may wrap nonzero exit codes; use the built executable in scripts. `Test-CI.ps1` exercises the synthetic checks if Go is present; otherwise reports NOT_MEASURED. Actual GPU evidence stays a separate local step.

A plan identifies each image by SHA-256 and a declared distinct `run_id` and a common context key representing scene/asset identity, camera pose, simulation time, sunlight, resolution, raster configuration and comparator revision. Use a versioned key derived from those conditions. The image paths must be relative to the plan folder. Source revisions and evidence origins should be recorded by the capture runner next to the plan; the comparator does not establish their authenticity. For example (digest placeholders must be replaced):

```json
{
  "schema": "planetary.render-scope.v1",
  "required_ids": ["moon-independent-of-atmosphere"],
  "checks": [
    {
      "id": "moon-independent-of-atmosphere",
      "kind": "exact",
      "before": {"path":"off/phobos.png", "run_id":"off-1", "sha256":"...", "context":"phobos-fixed-v1"},
      "after": {"path":"on/phobos.png", "run_id":"on-1", "sha256":"...", "context":"phobos-fixed-v1"}
    }
  ]
}
```

Kinds: `exact` requires equal RGB; `masked` requires a third `diagnostic` capture, which must independently expose eligible pixels by changing them relative to `before`. The candidate must change at least one eligible pixel and none outside. `observed` is descriptive only, such as an AA change; it cannot approve a required check or replace a missing one. Declare all required check IDs independently of the completed runs; omissions and advisory substitutes are NOT_MEASURED. The report includes the plan SHA-256 so a promotion gate can pin the expected plan instead of accepting a rewritten one. Require at least one non-advisory check. Empty/full masks, wrong hashes, different context or dimensions, corrupt/missing/unsupported images are NOT_MEASURED. Opaque 8-bit PNGs only (up to 64 MiB and 33,554,432 pixels per image). The diagnostic must have a third distinct run ID, and must not reuse the candidate path or identical SHA-256. Do not use candidate differences to manufacture a diagnostic mask; declared provenance still depends on the capture producer.

The report carries raw counts with denominator; don't compare absolute counts across resolutions. No weighted global score. A good visual opinion cannot erase a deterministic FAIL, nor can it supply required evidence that was missing. Temporal and GPU metrics remain their own axes.

## Display-color axis (advisory observation)

`render-scope.exe color <plan.json>` samples explicitly preselected square patches from hash-pinned display JPEG or opaque 8-bit PNG. The `planetary.render-color.v1` plan declares `required_scenes` and `scenes`: each scene has an `id`, `role` (`reference` or `render`), `source_note`, pinned `image` (same Capture shape), and `patches` with `id`, `group`, `x`, `y`, `half_width` (1–32 pixels). Groups require at least two separate, non-overlapping patches. Missing scenes, mismatched hashes, unsupported images or overlapping/out-of-bounds patches are NOT_MEASURED instead of a smaller successful sample. A full sample produces `OBSERVED` (exit 0), never PASS. The report retains patch median sRGB and Oklab×100, group median/min/max/MAD of L and chroma, and rock-minus-soil L where both groups exist. Group MAD is descriptive spatial variation, not a calibrated uncertainty estimate.

The assumed display sRGB conversion is not a surface reflectance measurement. Different processing, illumination and camera geometry can dominate absolute color and rock/soil contrast. Do not compare a shaded simulation rock with a sunlit camera reference as if the difference were material error. A calibrated axis would require compatible reference/camera/light/material masks or a declared tolerance model. This comparator deliberately emits no distance-to-NASA score; use the observations to choose the next controlled experiment.

Actual initial run 2026-12-23: 11 planned scenes (two NASA display JPEGs, one prior rendered image and eight controlled variants of the provisional Sol 4 view) all OBSERVED. Original Sol 4 six rock and six ground patches: rock median L70.78, soil L46.62, contrast +24.16, rock chroma4.15; historical rendered patches contrast +15.41. The current far faces selected for contrast study have negative relative L (old −0.86/−2.23, half −6.00/−10.10, full −13.64/−23.37 at 10/30°). This is an informative disagreement, not permission to invert shading: those two faces were not proven sunlit like the reference patches. Preserve this uncertainty in the evidence, and stratify by illumination before optimizing material.

A follow-on paired diagnostic selected samples from actual material-mask captures and the shadow-walk visibility/height probe, without reading beauty colors during selection. It estimated surface normals from nearby reprojected world positions and retained smooth interior pixels, direct visibility red ≥250, 4–11 m range and matched incidence bins. At 30° the 0.30–0.55 bin gave ten separated 3×3 rock and ten soil patches; at 10° fewer than two comparable patches survived, so that required scene is NOT_MEASURED (not an omitted success). For the 30° subset the rock-minus-soil L is −1.35 (old), −1.20 (half) and −0.74 (large); rock chroma 4.93 / 4.57 / 4.30 and L MAD 0.22 / 0.90 / 1.38. Contrast disagreement with the unstratified sample is expected: it demonstrates the coupling of lighting and selection. The normals are an approximation from rasterized heights, not calibrated measurements. No new visual candidate is promoted by these observations.

## Independent occlusion witness

`occlusion` is a required scope check for an opaque object that must block an effect. Before and after are the object present, effect off/on. The `occlusion` object declares `unoccluded` (object absent, effect off), `unoccluded_diagnostic` (object absent, effect probe), `occluded_diagnostic` (object present, effect probe) and `minimum_overlap_pixels` (positive, chosen before measurement). All five captures use the same fixed scene, camera, light, raster and time, except for the stated toggles. Disable cast shadows for this isolation witness; otherwise a before/bare difference is not necessarily the visible object.

The protected mask comes from the independent object toggle, not from effect pixels. Its overlap with the unoccluded probe must meet the planned threshold. Beauty and diagnostic may change no protected pixel; the diagnostic must agree exactly outside the object and beauty may change only eligible pixels. The effect must remain visible somewhere outside the object. An unexercised or entirely hidden case is NOT_MEASURED, not proof. This is a scoped color/depth witness, not a full intersection or physical-lighting oracle. DuckDB verifies the required minimum, overlap and zero-leak counts from the pinned plan and report.

Actual 2026-12-23 dust experiment: first camera had zero overlap and returned NOT_MEASURED. Lowered camera, same conditions, 720p: 112,732 protected pixels, 12,930 unoccluded diagnostic pixels, 7,991 overlap (minimum 100), zero beauty/probe changes on the object, zero outside mismatches, 1,701 visible beauty changes outside. PASS. Four synthetic leak mutations are refused; the comparator also refuses missing overlap, absent visible effect and reused run IDs.
