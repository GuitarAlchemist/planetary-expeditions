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
& ./experiments/jezero-pilot/Launch-JezeroPilot.ps1 -Executable ./src/PlanetaryExpeditions/bin/Release/net11.0/PlanetaryExpeditions.exe -AssetCache 'C:\PlanetaryLocalData\Planetary-Jezero-Robots-Pilot\assets' -TerrainCache 'C:\PlanetaryLocalData\Planetary-Jezero-CTX-Distant-20261220\data\cache' -Mode Drone -Hidden -CaptureDir ./artifacts/demo-dsl -Seconds 120 -DroneRecipe
```

Expected: drone-recipe-panorama.png and DRONE RECIPE completed and landed.
Verified on RTX 5080, 2026-12-22: both hidden replays completed and landed; onboard PNG repeated with identical SHA-256 AF444171275F220CBE353D36B5ED3448E72D016F6E045DA28B2ACA147A37575D. This original single-frame run produces no video or frame timing. The first launch exposed a PowerShell SwitchParameter cast failure, corrected by casting IsPresent.
Absent the explicit switch, the original drone smoke replay remains in effect.
The recipe switch requires hidden mode, a neighbor tile, drone assets and an explicit capture
directory; other smoke modes are rejected, and failure to reach the capture seam is nonzero.

## Opt-in video frames (GPU-tested)

Add `-VideoFps 15` (one frame per 8 ticks) or `-VideoFps 30` (one per 4) to the recipe command, with a **new** capture directory. From the repository root, after a Release build:

```powershell
$shot = "./artifacts/demo-video/$(Get-Date -Format yyyyMMdd-HHmmss)"
& ./experiments/jezero-pilot/Launch-JezeroPilot.ps1 -Executable ./src/PlanetaryExpeditions/bin/Release/net11.0/PlanetaryExpeditions.exe -AssetCache 'C:\PlanetaryLocalData\Planetary-Jezero-Robots-Pilot\assets' -TerrainCache 'C:\PlanetaryLocalData\Planetary-Jezero-CTX-Distant-20261220\data\cache' -Mode Drone -Hidden -CaptureDir $shot -Seconds 120 -DroneRecipe -VideoFps 15
& ./experiments/demo-dsl/Encode-DroneVideo.ps1 -CaptureDir $shot
```

The same `jezero.yaml` flies the same path with or without video. The shots follow the flight, with two hard cuts:

| Flight | Camera |
| --- | --- |
| Takeoff and the first 2 seconds of `forward` | outside, following |
| The rest of `forward` | onboard |
| `land`, then one second on the ground | outside, following |

- **Time** is the simulation's tick count. There is no sleep and no wall clock, so slow rendering does not change the video.
- **The outside camera is smoothed**, so its path depends on the frame rate. That smoothing belongs to the recorder and the flight never reads it. The recipe's `camera: onboard` still controls only the single panorama.
- **`manifest.json`** lists each frame's id, tick, file, view, cut, flight mode, drone position and yaw, and camera eye and target. The vertical field of view is 57 degrees onboard and 49 outside. `Held` marks the last second: the drone is parked, nothing is simulated and `Tick` only counts video time.
- **`NOT_MEASURED`** is the recorder status until every frame is present with a valid header, contiguous tick/ID, dimensions and SHA-256. It then reports `FRAMES_EMITTED`, not fully decoded. The independent encoder verifies the timeline and hashes, decodes the whole sequence with FFmpeg (fatal errors), checks the MP4 stream with FFprobe, and writes `video-encode-receipt.json` with PASS only after success. Missing, altered, ill-formed or oversized frames stop the run.
- **Limits:** 30 simulated seconds including the hold, and 2 GiB of PNGs. An existing `video-frames` folder is refused. The app does not limit how long rendering takes: `-Seconds` is not checked during the replay.

These are frames of the real Vulkan renderer, but still a game animation, not a flight model. On RTX 5080, 2026-12-23: actual 15 fps sequence, 192 contiguous 1280x720 PNGs, last simulated tick 1410, landed, unchanged single-panorama SHA above. FFmpeg/FFprobe confirmed 192 H.264 frames, 12.8 s. The CPU-only 30 fps test is not a GPU video result. Landing close to the rover is a visual/scene-placement limitation; this is not collision certification.

The normal solution and Test-CI.ps1 now include the shared CPU experiment.
Run receipts belong under the ignored artifacts directory.

## Interactive onboard view

Press **V** in flight to switch from chase to onboard. Hold the right mouse button and drag to look independently of the helicopter heading (full yaw, pitch limited to ±85° to keep a well-defined horizon). **Home** recenters the onboard camera; switching views or launching again also resets onboard look. The chase orbit and original neutral onboard pose are unchanged. This does not steer the helicopter, modify its velocity or change the fixed-tick YAML replay.

`DroneLookCheck` runs against the actual game class in the CPU checker: look above the horizon, yaw wrap, pitch stops and recovery, invariance of the mount, reset/transition, chase preservation, and exact simulated flight state while the onboard camera moves. Live mouse input, Vulkan rendering and performance are not measured by the CPU checker.

### Cinematic subject-relative rails (CPU prototype, opt-in)

For an existing hidden drone recipe capture, set `PLANETARY_DRONE_VIDEO_SHOTS=orbit-v1`
alongside the ordinary `PLANETARY_DRONE_VIDEO_FPS=15` (or 30). The default is unchanged.
The preset has two continuous five-second Catmull–Rom camera moves around the simulated
subject, independent look-at paths, and a 49°→43°→49° field of view. Arc-length tables
bound relative camera speed and the simulation tick controls the whole shot, independent
of video FPS. These are artistic camera choices, not an actual NASA camera alignment.
The film manifest names the rail and records each frame's FOV. The standard manifest
does not gain any field when the preset is not selected.

The camera is read-only with respect to flight. The new preset is refused without video,
and a sampled sightline over missing or obstructed heightfield ends in NOT_MEASURED,
not a fallback that could silently change the film. The check is not a mesh collision
or photorealism certificate. CPU evidence: 1,200 tick steps, continuous endpoints/FOV,
speed bound, stable 15/30fps poses, no modified flight state, and invalid preset/terrain
refusals. Vulkan visual and GPU performance validation remain required before promotion.
