# Render evidence projections (DuckDB)

The renderer, capture runner, deterministic scope checker, metric collectors and advisory reviewers have different responsibilities. This module ingests existing receipts, retains their SHA-256 and projects facts in a local in-memory DuckDB. No application database, extension, service or model; no global score. DuckDB CLI 1.5.x is sufficient. No installation is performed by the scripts.

`New-RenderEvidenceBundle.ps1` receives a JSON input spec with schema `planetary.render-evidence-input.v1`:

- `scope_runs`: entries `{id,revision,plan,report}`. The source plan explicitly lists required IDs; the report must carry the SHA-256 of that exact plan. Label the actual rendered revision or uncommitted diff, not the latest branch. The bundle preserves the proof status rather than substituting a similar run.
- `color_runs`: entries `{id,revision,plan,report}` for the separately measured `planetary.render-color.v1` display-color axis. The report must match its pinned plan and required scenes; compatible results are OBSERVED rather than PASS. Color metrics are projected with scene context, variant and units. An observation is not a promotion gate.
- `metric_files`: paths to canonical JSON arrays of `{experiment_id,context_key,axis,metric,unit,variant,repeat_id,value,evidence_sha256}`; adapters collect these from raw, versioned metrics. The SHA identifies the raw metric evidence; the importer also pins the canonical metric file. Full context includes camera, Sun, resolution, hardware, sampling and comparator version. Compare compatible trials only; duplicate trial keys and invalid numeric evidence are excluded and counted in coverage. Missing metrics do not turn into zero; this is not a mandatory metric acquisition plan.
- `annotation_files`: paths to IX annotation JSONL schema v2. Preserve author, source, evidence pointer, path/line, certainty, truth value and claim. An annotation alone is not proof.
- `opinion_files`: paths to advisory-only blind review JSON (separate opinions, confidence, and scope); no opinion participates in deterministic verdicts.

Paths are relative to the input spec by default. Declare additional approved local artifact folders in `allowed_roots` for cross-worktree inputs; files outside those roots, network paths and reparse points are refused. Inputs are bounded to 100 files, 8 MiB each, 32 MiB total. Save inputs and generated artifacts in `artifacts/`. The importer refuses incompatible report hashes, keeps required checks missing, and does not redefine the capture plan. An unavailable optional source remains explicitly `NOT_MEASURED` in the sources list. Hashes identify bytes, not authenticity. The SQL reads a single bounded local JSON bundle, disables extension autoload/install, then disables external access for the aggregation.

```powershell
& ./experiments/render-evidence/New-RenderEvidenceBundle.ps1 -Spec ./artifacts/input.json -Output ./artifacts/bundle.json
& ./experiments/render-evidence/Query-RenderEvidence.ps1 -Bundle ./artifacts/bundle.json -Output ./artifacts/evidence-report.json
& ./experiments/render-evidence/Test-RenderEvidence.ps1
```

The query emits separate required facts, experiment verdicts, metric summaries grouped by context/axis/unit/variant, annotation provenance and opinions. A required false PASS with outside pixels is still FAIL; missing, duplicate, advisory substitutes and changed required check kinds remain NOT_MEASURED. The DuckDB query uses a snapshot of the exact validated and hashed bundle bytes. The synthetic tests refuse an incompatible receipt hash and prove that opinions never erase a failure. DuckDB in-memory projection does not authenticate a dishonest importer; use the original scope checker/receipts as primary evidence. The output is suitable for a later radar visualization without coercing all axes onto one artificial score.

Initial actual run, 2026-12-23 (DuckDB 1.5.3): 12 required cloud scope checks and 57 lunar index scope checks passed; 36 typed timing observations across two experiments with context and unit; 5 IX annotations and 4 prior blind still-image opinions. The advisory review is from a separate earlier anti-aliasing experiment, not a visual verdict on clouds or the lunar index. No temporal or subjective inference from these counts.

Extended actual example: the 11-scene display-color plan adds 73 descriptive Oklab metrics (109 total usable); cloud and lunar scope verdicts remain PASS, the color axis is OBSERVED. No global score or comparison between unregistered illumination conditions.

The independent occlusion experiment adds a required five-capture witness. The query checks the overlap minimum from the pinned plan rather than trusting a lowered number in the report. Actual dust evidence: 74 scoped checks passed (12 cloud, 57 lunar, 4 dust, 1 independent occlusion); the zero-overlap trial remains separately NOT_MEASURED, not a failure concealed by the successful second pose. Four extra adversarial SQL fixture cases exercise the pass, leak, no overlap and lowered-minimum paths.

## Procedural rock geometry observations

The existing CPU shape and volume checks can emit a typed receipt without requiring a GPU. Run `dotnet run --project experiments/walk-camera -c Release -- --rock-observations artifacts/rock-geometry.json` (new file only). It exports normalized overhead/25-degree silhouette distance, triangles, stone counts, raised-stone fraction, and height/width percentiles by family; the layout hash binds the deterministic base positions, seeds and dimensions. The artificial test slopes, projection grid and rotation sampling are part of the context. This is a synthetic geometry observation, not a NASA photo score, distribution proof for the whole crater, nor an on-screen gain. A higher diversity score is not automatically better.

Include `geometry_runs` entries `{id,revision,report}` in the evidence input spec. The receipt `planetary.rock-geometry.v1` is hash-pinned, typed, checked for duplicates and invalid fractions/counts, and projected as `OBSERVED`, never PASS. The renderer/checks remain the producer; DuckDB is the aggregator, not the authority on Mars realism. Missing receipt means NOT_MEASURED, not zero variation.

Actual synthetic layout (601 stones), same layout hash: normalized silhouette dissimilarity single → families is 0.0783 → 0.1496 overhead and 0.0937 → 0.1149 at 25 degrees. Stocky blocks are 21.46% of stones; overall height/width p90 increases 0.5129 → 0.7248. The cohort hash identifies the exact members of each group; unlike a volume distribution, the silhouette axis normalizes size and rotation. These 56 additional observations are usable in DuckDB (165 total with color/timing) and do not approve a candidate on their own. Missing/null/blank receipts, bad units or fractions, duplicate metrics and generic metric injection are refused. The generated mesh is procedural, not sampled NASA ground truth.
