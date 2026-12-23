# Demo DSL prototype

The executable YAML recipe uses the free YamlDotNet parser, version 16.3.0.
It links the actual game DroneFlight class. No second flight controller.
This is game animation on synthetic flat terrain, not a flight model and not a physical device.
The scenario maps only five bounded operations; no script execution, file paths,
network or external device calls are available in the recipe.
Time uses 120 fixed simulation ticks per second.
The CPU checker records capture intent, not an image. The opt-in renderer adapter below produces actual PNGs.

## Run from this directory on the Planetary developer machine

```powershell
dotnet restore --source "$env:USERPROFILE\.nuget\packages" -p:NuGetAudit=false
dotnet run --no-restore -c Release
```

Gherkin/Reqnroll were not available in the local NuGet cache. An official Gherkin restore
against nuget.org failed with NU1301 (DNS). There is no fake parser or claimed
Gherkin execution. A later Gherkin adapter can call the same action executor.
For now the YAML is the executable recipe, not a duplicated test specification.
The CPU checker does not measure GPU, Jezero terrain, live keyboard, video or frame timing.

## Input and dependency boundary

The recipe reads YamlDotNet syntax events directly: exactly one sequence of scalar single-entry mappings, at most 20 steps and 4096 characters. Anchors, aliases, explicit tags, nested values and extra documents are refused before flight execution. This is a restricted consumer of the library, not a replacement YAML parser.

[GHSA-r5w3-c3gf-w53h](https://github.com/advisories/GHSA-r5w3-c3gf-w53h) identifies a high-severity issue in YamlDotNet versions before 18.1.2 involving representation-model hashing. The game uses the bundled opt-in recipe and never calls `YamlStream.Load`; the event boundary reduces the exposed input surface but is not a patched dependency or a security audit. The corrected package was not in the local offline cache. Keep this feature opt-in with bundled trusted inputs; upgrade both locked references and rerun CPU/GPU replay before accepting external recipes or exposing a remote interface. Offline `NuGetAudit=false` only bypasses network audit for a local reproducibility run; it is not a security pass.

## Opt-in renderer adapter (GPU-tested)

The shared DroneRecipe executor is used by the game and CPU experiment.
From the repository root, after building Release:

```powershell
& ./experiments/jezero-pilot/Launch-JezeroPilot.ps1 -Executable ./src/PlanetaryExpeditions/bin/Release/net11.0/PlanetaryExpeditions.exe -AssetCache 'C:\Users\spare\source\Planetary-Jezero-Robots-Pilot\assets' -TerrainCache 'C:\Users\spare\source\Planetary-Jezero-CTX-Distant-20261220\data\cache' -Mode Drone -Hidden -CaptureDir ./artifacts/demo-dsl -Seconds 120 -DroneRecipe
```

Expected: drone-recipe-panorama.png and DRONE RECIPE completed and landed.
Verified on RTX 5080, 2026-12-22: both hidden replays completed and landed; onboard PNG repeated with identical SHA-256 AF444171275F220CBE353D36B5ED3448E72D016F6E045DA28B2ACA147A37575D. No video or frame timing is produced. The first launch exposed a PowerShell SwitchParameter cast failure, corrected by casting IsPresent.
Absent the explicit switch, the original drone smoke replay remains in effect.
The recipe switch requires hidden mode, a neighbor tile, drone assets and an explicit capture
directory; other smoke modes are rejected, and failure to reach the capture seam is nonzero.

The normal solution and Test-CI.ps1 now include the shared CPU experiment.
Run receipts belong under the ignored artifacts directory.
