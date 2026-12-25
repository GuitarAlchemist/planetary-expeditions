# Repeatable local Cast mission (experimental)

This is a finite named itinerary through the existing local scene mailbox, not a second camera or renderer, a Chromecast controller, a daemon, or a physical robot operation.

## Dunes, Jezero and the moons

Prepare a **new, mission-only** parent folder. Copy `scenes/mars/jezero/blue-sky-dunes.scene.json` to `mission.scene.json` in it, and create empty sibling `mailbox` and `evidence` folders. Launch the existing interactive Jezero scene with the same native terrain, assets, rendering flags and moon destinations as the normal demo; replace the scene path and use `--view scenes/mars/jezero/blue-sky-dunes.view.json`. Set `PLANETARY_SCENE_COMMANDS` to the absolute new mailbox. Do **not** load `PLANETARY_MOON_FIXTURE` for this itinerary (it changes the launch camera and represents a fixed solar sample). The existing Chromecast adapter remains independent and requires the chosen live window.

```powershell
pwsh -File scripts/Invoke-CastMission.ps1 -Recipe scenes/mars/jezero/cast-mission.json
pwsh -File scripts/Invoke-CastMission.ps1 -Recipe scenes/mars/jezero/cast-mission.json -Apply -Mailbox C:\local\mission\mailbox -ScenePath C:\local\mission\mission.scene.json -EvidenceDirectory C:\local\mission\evidence
```

The default is plan-only. Apply rejects a reused mailbox, unrelated scene, wrong initial camera, Sun, or configured seeds, or active robots. The default seed values are reported from the existing generator; the flags, assets and build still need to be pinned separately for a pixel-comparable replay. This is reproducible command and pose intent, not a promise of identical real-time frames. Terminal camera after the itinerary is not the initial dunes pose; a fresh launch reproduces that view. The user-observed blue sky viewpoint is illustrative, not NASA registration.

Only one controller should write to the mailbox during a mission. Every command has a matched request/pose receipt. The finite route/pulses finish only on observed terminal ticks. Any refusal, missing evidence, interruption, command deadline or exhausted 10-minute budget halts the mission. Create an empty `pause.request` in evidence to pause at the *next stage boundary* (max 120 seconds), remove to resume. `stop.request` is checked during waits; best-effort existing stop/release/landing/close commands only, no blind retry of uncertain movement. No forced restart/teleport. Check the result before retrying.

Checkpoint stages record world, scene, UTC, pose hash and a **CAPTURE_REQUESTED_NOT_MEASURED** marker. No desktop photo, PNG or GPU comparison is claimed by the mission runner. A later native capture can attach the exact frame and hash to that receipt.

## Separate astronomical observation launch

The existing static sky fixture is filled by a source-pinned generator:

```powershell
pwsh -File scripts/New-MoonObservations.ps1 -IlluminationFolder <archived-JPL-illumination-folder> -OutputFolder <fresh-local-directory>
```

- **Twilight** (2026-12-23T12:20Z): Sun elevation −6.0584°, Phobos 47.337°, Deimos 64.793°.
- **Night** (2026-12-23T11:40Z): Sun elevation −14.6849°, Phobos 60.441°, Deimos 64.121°.

Set `PLANETARY_MOON_FIXTURE` to the chosen local `twilight.sky.json` or `night.sky.json`, the matching `*.scene.json` as scene path, `PLANETARY_MOON_SHAPES` to the existing measured shape folder, `PLANETARY_MOON_DESTINATIONS=1`, and keep telescope enabled. Existing sky loading points the initial camera toward Phobos. Do not independently change Sun when claiming sampled sky consistency. In this fresh scene after initiating telescope mode, use the existing mailbox:

```powershell
pwsh -File scripts/Send-SceneCommand.ps1 -Mailbox <box> -Action scope-open
pwsh -File scripts/Send-SceneCommand.ps1 -Mailbox <box> -Action scope-target -Target phobos
pwsh -File scripts/Send-SceneCommand.ps1 -Mailbox <box> -Action scope-power -Power 100
pwsh -File scripts/Send-SceneCommand.ps1 -Mailbox <box> -Action scope-target -Target deimos
pwsh -File scripts/Send-SceneCommand.ps1 -Mailbox <box> -Action scope-power -Power 500
```

The sources are archived NASA/JPL Horizons samples at fixed Jezero reference observer, not today's telemetered rover. This is geometric horizon and phase, not eclipse or terrain visibility or radiometric calibration. Measured irregular 3D shape orientation remains illustrative. The static sky sample cannot be advanced by Sun hot reload.

## Evidence

CPU witness: `WalkCameraCheck.exe --moon-sky-check <sky.json> <measured-shapes-folder>`, 6 checks per fixture, 839742 vertices; exact repeated shape geometry. The original 21-stage plan and revised 25-stage plan validate; the mutated 121 tick rover pulse is refused before application. The six-stage CPU mission witness `--cast-mission-listen <mailbox> <native-terrain-json> <robot-assets> <mission.scene.json>` exercised initial pose, rover 120 ticks, actual native contact, scene reload and return to chosen solar setting. GPU, Cast and the complete 25-stage mission remain unmeasured.
