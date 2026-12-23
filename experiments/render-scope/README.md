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
