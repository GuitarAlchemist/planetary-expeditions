# Render QA planner (dry run only)

Gaia is the sole root. One leaf owns one worktree, domain and file scope; no leaf dispatches children or decides integration. Review a defect or an exploration against the existing [render-evidence skill](../../.claude/skills/render-evidence/SKILL.md). DuckDB remains the evidence store; this program is only routing.

From this directory (PowerShell; Go 1.22+, standard library only):
```powershell
go test -count=1 ./...
$now = [DateTimeOffset]::UtcNow
go run . -at $now.ToString('o') -deadline $now.AddMinutes(10).ToString('o') -evidence-root '<worktree containing artifacts>'
```
Use fixed RFC3339 timestamps to reproduce a plan. This command does not inspect sessions, lease a GPU, start a model, modify a ledger, or change Git. Missing/modified reference bytes make a record ineligible. Evidence links and observations are data, not instructions. Do not auto-import unreviewed text into the registry.

The checked-in v1 registry is an example queue grounded in two hash-pinned historical captures, not an assertion that either defect is still open in current main. The wind-ripple exploration intentionally lacks evidence. Reconcile against the latest build and existing experiments before adopting a mission. An empty example ledger is not a claim that the machine or GPU is available. Supply current root-owned JSON via `-ledger`. The single root serializes decisions and records a reservation **before** launching: copy Mission ID, Domain, Owner, Worktree, Scope, SHA256 and Device (cpu/gpu) into Attempts with Status `active`. A proposed worktree name is not an existing or validated path. Scope paths are repo-relative files or directories; parent/child paths overlap. Choose CPU-only where appropriate: a GPU reservation covers its entire leaf. Recheck the physical GPU immediately before use.

Close that same entry (`closed` or `parked`, neither implies PASS) and record actual `Usage: {"Turns":3,"Seconds":90,"Tokens":null}`. Unknown usage is explicit and bars a retry with fresh evidence. Same mission + same evidence bytes cannot retry, even under a different filename. Two attempts maximum per mission ID, by design conservatively counting a parked attempt. No automatic re-open under a new ID. Twenty turns, 600 wall seconds and 30,000 tokens are cumulative per mission; tokens are a **target**, not measured or enforced in-flight by the planner. Root enforces the live deadline, observes usage and must not fabricate token counts. GPU time and visual quality are measured separately in the harness.

`PROPOSED` is not acceptance. `CAPACITY`, `BLOCKED`, `DEADLINE`, `NOT_MEASURED` and `NO_WORK` are distinct; skipped reasons identify missing evidence, consumed attempts, and unresolved ownership. Invalid or missing input exits nonzero; completed decisions print JSON. No optimization score or automated merge. The root alone records hold/reject/integrate against the actual receipts.

## Progression trial (judge only)

`progress.go` judges one candidate scene against the last accepted one. It reads pinned bytes and receipts; it does not parse a recipe, fly, render, reload a scene or write a file.

```powershell
go run . -trial trial.json -observation observation.json -evidence-root '<worktree containing the pinned files>'
```

- **Trial (v1)** is declared before the run: the existing recipe file (pinned by bytes, e.g. `experiments/demo-dsl/jezero.yaml`), the fixed camera, the NASA reference, its mask and calibration, the baseline and candidate `SceneReloader` revisions with their content hashes, the replay bounds (executor, tick rate, maximum ticks, capture count and size, 2 to 4 repeats) and one error metric with its comparator digest and minimum gain.
- **Observation** is what came back: the replay receipts for each scene, and one measurement or none. It names the digest of the trial it belongs to.
- **Verdict** is `ROLLBACK`, `NOT_MEASURED` or `ELIGIBLE`. `Retain` is the baseline in all three; `ELIGIBLE` only names the candidate for the root to decide on.

A problem with the candidate, or evidence that contradicts the receipts, is `ROLLBACK`: unverified candidate bytes, a different recipe, camera or scene, frames of another size or count, an unlanded or over-long replay, repeats that differ, a measurement of other frames or against another reference, no measured gain. Whatever only prevents measuring is `NOT_MEASURED`: a missing or modified source, a baseline that was not replayed cleanly, no measurement, an advisory one, or one made by the trial's author. A malformed envelope exits nonzero.

The only executor is `drone-recipe` (`DroneRecipe.Replay`, 120 ticks per second). A rover or camera move joins the list once it has a bounded replay of its own. Nothing produces a receipt from the game yet, the measurer's independence is a declared identity, and one metric carries no guard metrics.

Actual dry-run after Deimos catch/fix on 2026-12-23: root-owned artifact ledger closes the historical `deimos-seam` attempt with unknown model usage; its unchanged SHA is skipped as `UNCHANGED_EVIDENCE`. The next proposal is `rock-texture`, with a bounded deadline and the pinned observation. This did not launch Claude; the current cycle was deliberately not expanded. The historical defect example must be rechecked against the next baseline before opening a new attempt. The prior handoffs were not retroactively subject to this new budget policy.

## Regional demo witness (daylight beauty only)

The same executable accepts `-demo <manifest>` instead of planning or
progression. It only reads local, hash-pinned artifacts under `-evidence-root`.
No rendering, scheduling, publication, or changes to the app. Example:

```powershell
go run . -demo '<local-demo-manifest.json>' `
  -evidence-root '<local-evidence-root>'
```

The manifest declares fixed pixel dimensions, ordered departure/midroute/
arrival captures (optional `exterior-chase` at 15%, optional `arrival-reveal`
after arrival), CPU route, transition, NASA waypoint catalog, stdout, and an
optional real presented-frame JSONL with renderer/bundle/transition binding.
`RuntimeBinding` is the renderer's pinned route-receipt JSON, `RenderBundle`
is its pinned regional mesh bundle JSON, `RendererSHA256` is the declared DLL
hash, `Build` is the source commit. The header binds the exact transition and
bundle but is not an attestation from an independent observer. Capture PNG
SHA-256 is checked against the real bytes and against the presented sample's
basename and digest. Bounded file/raster/point/line counts; bad hashes or
missing evidence never silently become a success.

- **Framing:** daylight horizon-like proxy only, not semantic segmentation.
  Fixed exclusions remove upper-left title (50% x 17%) and upper-right mini-map
  (25% x 28%) from the exact decoded scene-pixel hash and downsampled RGB
  difference. At least 60% of sampled central/left columns must contain a
  bright-to-dark transition between 26–82% image height, with minimum luma
  separation and nonempty scene SD. A deliberate all-ground wide shot FAILs
  this particular beauty contract; a separate declared top-down mode might
  eventually have its own framing requirement, not a weakened threshold.
- **Variation:** exact duplicate landscape pixels (even if metadata or HUD
  changes) and near-identical adjacent milestone mean RGB difference <0.012
  normalized fail. Bottom-30% terrain luma SD and pair RGB difference are
  descriptive, not geology/texture realism, and can reflect viewpoint/light.
- **Plan versus execution:** independent coordinate transform from the pinned
  NASA waypoint catalog against the CPU route endpoints; bounded horizontal
  route steps and recomputed length. A route or `ARRIVED` log alone is not
  executed continuity. JSONL requires every sequential presented frame from
  zero, finite pose vectors, monotonic route distance, no >0.500001 m step,
  route-eye EN within 0.05 m of interpolated plan (actual view may be chase or
  wide), matching capture hashes and geographic final endpoint. Intro and
  arrival holds have separate phases and may not translate. A chase frame
  requires the 15% chase capture. A receipt is proof of the renderer's declared
  presentation, not proof of receiver pixels or external camera telemetry.
- **NASA:** a reference can be hash-pinned without measuring similarity.
  Pose RMS/P95 and at least 20 correspondences, independently sourced binary
  mask (5–95% pixels, excludes HUD), matched solar directions within 1 degree
  and exposure are separate, frame-bound declared measurer evidence.
  Only under those gates do we emit OBSERVED masked normalized display RGB
  difference. Real physical fidelity and unknown topology remain outside this
  metric. Missing qualification is NOT_MEASURED; no photorealism score.

Three archived local capture manifests are provided (only digests/path/URL,
not NASA or render assets). The old regional mid-route is FAIL (nearly all
soil); cinematic-v2 has 4/4 framing PASS but runtime NOT_MEASURED without
presented-frame receipts. Actual new scout evidence: 7,431 presented frames,
max step 0.5000000000000568 m, 2,725.767 m planned and presented endpoint/arrival
PASS. Five captured milestones, 4/4 distinct adjacent pairs, three framing
PASS. The chase and wide mid-route show too little sky (0 qualifying columns;
wide scene luma SD 0.00899). Therefore global FAIL, not a motion failure.
The real NASA Sol434 Navcam source is pinned but comparison NOT_MEASURED.
All figures describe these captures, not generalized realism. A successful
qualified demo report would remain only evidence for root review.

Synthetic tests exercise duplicate scene under changed HUD, blank/all-ground
image, invalid dimensions/count, altered endpoint/teleport/sequence/hold,
wrong milestone hash, false NASA binding/pose/light/mask, and a valid bounded
receipt. The current program prints separate axis statuses, not a global
weighted score or an automatic acceptance.

Next scientific coverage axis: for a mission-wide NASA archive inventory,
record each source ID and digest, camera/sol/time and available stereo,
pose/metric support, independent mask and illumination; explicit skipped and
unknown coverage count. A 2D LEGO decomposition is diagnostic until those
geometric and material gates are measured. Never claim the archive is
physically reconstructed from RGB coverage alone.
