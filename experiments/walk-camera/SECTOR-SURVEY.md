# Survey a playable sector without starting a renderer

Gaia may run this CPU check while someone is playing. It reuses the app's
`SectorRoute.Step`, `WalkCamera`, Sol 3 placement and terrain contact, not a new
movement language. From the optional robot-pair view the virtual observer walks
into the sector, attempts the unobserved gap and returns. No robot or desktop
input is sent. This is point-foot terrain contact, not body collision with
the rover, and a replay of one exploratory route, not general path planning.

```text
dotnet build experiments/walk-camera -c Release
dotnet experiments/walk-camera/bin/Release/net11.0/WalkCameraCheck.dll --survey-selftest
dotnet experiments/walk-camera/bin/Release/net11.0/WalkCameraCheck.dll --survey <Sol3-tile-folder> <Sol3-stereo-points-folder> <HiRISE-terrain.json> [robot-assets-folder]
```

**Machine boundary:** the built DLL emits one JSON object on stdout. Put it in
the run's evidence directory; diagnostics go to stderr. Exit 0 with an
observation means the CPU walk completed at 60 ticks/s, in at most 7,200 ticks,
visited all seven named stops in order, refused unknown ground and returned
within 1 mm of its horizontal starting point. Exit 2 / HOLD, absent or invalid
JSON, or an abnormal exit produces no usable observation. A stale receipt
from an earlier invocation must never replace a failed run.

`observation.slots` contains the tick, eye and target in engine XYZ metres,
vertical field of view in radians, and support category **underfoot**, not an
image pixel mask. Each capture and every intermediate pose contributes to
`observation.pose_stream_sha256` (compact UTF-8 System.Text.Json pose object
followed by LF). Each individual slot's pose hash has no trailing LF.
These are integrity/comparability checks, not signatures and not image hashes.
The terrain, manifest, pinned tile and calibrated point source are identified
separately. The arrangement of the Sol 3 patch inside the scene is illustrative.

**Renderer handoff:** schedule the app's existing `--sector-route --hidden
--capture-dir <new-directory>` separately with identical assets, terrain,
sector and robot-pair settings, and one GPU run at a time. Use the slots'
relative `route-*.png` names, not the interim film frames. Never infer that
a captured image exists merely because its name was requested. The CPU CLI
cannot observe frame time, produce a pixel, decide that material looks
better, or claim a NASA camera match.

**Hot-reload comparison:** start with a fresh baseline and a fresh candidate
evidence directory. Require matching source identities, pose stream, camera
settings, viewport, clock/light and renderer build; vary just the scene recipe
under test. Before evaluating either pass, positively match its rendered
pose and hash its actual frame. If a pass is missing, or a pose/hash/gate
doesn't match, keep HOLD. The CGI camera path here is not a calibrated NASA
view: compare to NASA only when an independent reference registration exists.
Gaia can consume this observation in a downstream render-qa progression
receipt; diagnosis, proposed recipe, accept/rollback are separate later
stages. This CLI never edits the scene, toggles effects or opens a listener.

## Plan two rock-tone variations without changing the scene

Use a neutral schema-2 scene (existing hot-reload JSON contract), for example:

```json
{"Schema":2,"Sun":{"Azimuth":85,"Elevation":25},"Marker":{"East":0,"North":0},"RockToneGain":1}
```

```text
dotnet experiments/walk-camera/bin/Release/net11.0/WalkCameraCheck.dll --survey-plan <neutral-scene.json> <Sol3-tile-folder> <Sol3-stereo-points-folder> <HiRISE-terrain.json> [robot-assets-folder]
```

The extra `experiment_plan` is a proposal bound to the survey pose stream,
not a render-qa verdict. It offers exactly two variants, 0.85 and 1.15, with
the same light and marker as the baseline. The real SceneReloader accepts
each and then restores the baseline in a unique scratch file. The scene
input is read-only. A non-neutral baseline or legacy schema is refused
rather than silently normalized. No change to the tree, seed, or geometry.

Each candidate and the retained baseline contain its relative reference,
exact bytes in base64, and SHA-256. An orchestrator can verify the bytes and
materialize them under a **new, owned, empty** evidence directory for a
future run. Run each as a distinct trial against the retained baseline
with identical captures, clocks, sources and renderer settings, preserving
the baseline's exact bytes for rollback. This knob only affects the
procedural rock material when `PLANETARY_ROCK_LOOK=1`; it does not certify
Sol 3 colour or improve every rock. A per-image affected-material mask and
independent registered NASA comparator are required before making claims.

Neither plan nor scratch rollback assigns real renderer revisions.
The progression judge currently supports the drone executor at 120 Hz and
requires an actual landing. Do not supply the survey as a fabricated drone
receipt. The camera route has its own 60 Hz receipt, and must remain HOLD
until a renderer produces typed camera-return evidence, verifies the
capture poses and hashes, and an independent comparison supports a change.
