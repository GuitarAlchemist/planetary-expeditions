# QA plan

The plan lists reusable checks. A test cycle runs only the checks affected by a change. Log the tested commit (or identify the uncommitted diff), the fresh build, commands, verdicts, evidence paths, and remaining risks. Mark skipped checks explicitly. Keep generated evidence under `artifacts/`, out of Git.

## Local cycles

Build before testing; stop if the build fails. For the Vulkan checks, use the Windows GPU with no unrelated instance of the scene running. Follow the [setup and terrain import steps](../README.md#import-the-landing-terrain); pass `-App` if the fresh executable is outside the default build folder.

| When | Command from the repo root | Pass condition and evidence |
| --- | --- | --- |
| Terrain, tile loading, or camera changes | `pwsh -NoProfile -File scripts/Test-Join.ps1` | The real pair joins and the trace proves a crossing and return without a height jump. A missing or altered neighbor does not replace the loaded terrain; a NoData strip stays empty and stops walking. Check captures and traces in `artifacts/join/`. |
| Shader files or the vertex layout change | `dotnet run --project experiments/shader-check` | `terrain.vert`, `terrain.frag` and `shadow.vert` in `src/PlanetaryExpeditions/shaders` compile; `Vertex` lies at 0, 12 and 24; broken copies are refused with their file and line. The app compiles the same files before opening a window and stops with that message. |
| Lighting, shadow rendering, or terrain mesh changes | `pwsh -NoProfile -File scripts/Test-TerrainShadow.ps1` | Compare both low-sun directions and shadows-off controls against the raw terrain. Do not require equal shadows in both directions. Check captures and the checker result in `artifacts/terrain-shadow/` and console output. |

See [the Jezero milestone](first-milestone.md) for the checks and their limits. These GPU checks run locally when relevant; documentation-only changes do not need a Vulkan run. No push hook is required yet.
