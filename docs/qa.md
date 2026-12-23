# QA plan

The plan lists reusable checks. A test cycle runs only the checks affected by a change. Log the tested commit (or identify the uncommitted diff), the fresh build, commands, verdicts, evidence paths, and remaining risks. Mark skipped checks explicitly. Keep generated evidence under `artifacts/`, out of Git.

## The same CPU checks locally and in CI

From the repository root, run `pwsh -NoProfile -File scripts/Test-CI.ps1`. It restores the locked dependencies,
builds the solution and checks the shader files that the app actually ships. It needs the SDK pinned in
`global.json`, not a GPU, terrain cache, Rider or a signed-in account. For just the shader check, run
`dotnet run --project experiments/shader-check`.

The GPU-independent [render scope comparator](../experiments/render-scope/README.md) checks hash-pinned, same-context PNG receipts separately from runtime shader compilation. The local script runs its synthetic positive and negative controls if Go 1.22+ is installed; a missing tool is explicitly `NOT_MEASURED`. Actual captures, subjective reviews and GPU timing are not interchangeable evidence.

The GitHub Actions workflow calls the same script. It caches only downloaded NuGet packages, keyed by the two
`packages.lock.json` files. It does not cache binaries, generated contracts, captures or terrain. To prove that
a clean machine can start, the nightly job runs at 08:23 UTC without caches. You can also use `-ColdRestore` locally
or select `cold_restore` when running the workflow manually. These runs use an empty package folder and skip the
HTTP cache. A warm run is never evidence that cold restore works.

A green CPU build is not approval to distribute a build or to claim verified GPU rendering. Keep the real Vulkan
replay separate until there is a suitable GPU runner. Keep terrain local until the runner can fetch and verify the
same captured data. The workflow builds and tests; it does not publish or deploy anything. It uses one standard Windows runner, with
a 15-minute limit, and only starts when the event identifies a public repository. There is no larger runner,
GPU rental, secret or artifact upload.


## Local cycles

Build before testing; stop if the build fails. For the Vulkan checks, use the Windows GPU with no unrelated instance of the scene running. Follow the [setup and terrain import steps](../README.md#import-the-landing-terrain); pass `-App` if the fresh executable is outside the default build folder.

| When | Command from the repo root | Pass condition and evidence |
| --- | --- | --- |
| Terrain, tile loading, or camera changes | `pwsh -NoProfile -File scripts/Test-Join.ps1` | The real pair joins and the trace proves a crossing and return without a height jump. A missing or altered neighbor does not replace the loaded terrain; a NoData strip stays empty and stops walking. Check captures and traces in `artifacts/join/`. |
| Shader files or the vertex layout change | `dotnet run --project experiments/shader-check` | `terrain.vert`, `terrain.frag` and `shadow.vert` in `src/PlanetaryExpeditions/shaders` compile; `Vertex` lies at 0, 12 and 24; broken copies are refused with their file and line. The app compiles the same files before opening a window and stops with that message. The compiled-interface check also compares the push block, vertex channels and shadow-map binding. It does not check the picture: see [what the shader checks prove](../src/PlanetaryExpeditions/shaders/README.md#what-the-checks-prove-and-what-they-do-not). |
| Lighting, shadow rendering, or terrain mesh changes | `pwsh -NoProfile -File scripts/Test-TerrainShadow.ps1` | Compare both low-sun directions and shadows-off controls against the raw terrain. Do not require equal shadows in both directions. Check captures and the checker result in `artifacts/terrain-shadow/` and console output. |

## Keep docs and checks from drifting

For each patch that changes behaviour, data or a check, the description answers four questions. A typo fix does not
need them.

1. **Source.** Which spec section, product page or guide does the change rely on? Link it, or link the doc in this
   repo that does.
2. **Test, with a negative.** Which command checks it, and which wrong input or broken copy must that command refuse?
   If none exists yet, say so; do not switch a check or warning off to get a pass.
3. **Walkthrough and verdict.** For anything you can see: who looked, from which fixed view or after which keys, what
   they saw, and their verdict (accept or redirect).
4. **Docs in the same patch.** Update counts, statuses and commands that the change makes wrong. Older reports stay as
   they are, labelled with their date or commit.

No new dependency or test framework is needed for this; a few lines in the patch description are enough.

## Record what the checks do not prove

Use **not verified**, not **pass**, when there is no reliable check. Record the exact claim and risk, the best
temporary evidence (or why there is none), and what will close the gap. Review an open gap before merging a
change that relies on it, and as soon as the missing tool or evidence is available. Block the change if the
unverified claim is necessary for it to work safely or correctly. Do not add a permanent bypass.

| Not verified | Risk and temporary evidence | Reopen / close |
|---|---|---|
| HLSL compatibility with the terrain pipeline | The build generates the HLSL declarations, but the installed Windows SDK DXC cannot emit SPIR-V. The renderer still uses GLSL; successful GLSL checks do not count as HLSL evidence. | Before a shader uses this HLSL header, use a SPIR-V-enabled DXC, compare emitted locations, offsets and matrix storage to the C# contract, and compare a fixed GPU capture. |
| Every texture, shadow and camera result | Shader layout checks cannot tell whether the image is correct. The fixed-camera east/west terrain-shadow replay is a sample, not coverage of all views and lighting. | For rendering changes, choose a relevant fixed view plus a negative comparison. Promote a reproducible mismatch into a regression check. |


See [the Jezero milestone](first-milestone.md) for the checks and their limits. These GPU checks run locally when relevant; documentation-only changes do not need a Vulkan run. No push hook is required yet.

For paired visual experiments, use the repo-local [render-evidence workflow](../.claude/skills/render-evidence/SKILL.md), including explicit plan/revision, one-change-at-a-time, isolated required scopes, versioned comparators, held-out views and separate display-color observations. Aggregate evidence using [DuckDB projections](../experiments/render-evidence/README.md) if the CLI is installed; an observational axis cannot override a failed deterministic check.
