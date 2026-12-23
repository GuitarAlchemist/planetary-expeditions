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

Actual dry-run after Deimos catch/fix on 2026-12-23: root-owned artifact ledger closes the historical `deimos-seam` attempt with unknown model usage; its unchanged SHA is skipped as `UNCHANGED_EVIDENCE`. The next proposal is `rock-texture`, with a bounded deadline and the pinned observation. This did not launch Claude; the current cycle was deliberately not expanded. The historical defect example must be rechecked against the next baseline before opening a new attempt. The prior handoffs were not retroactively subject to this new budget policy.
