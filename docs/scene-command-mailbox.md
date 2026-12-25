# Local runtime camera command mailbox (prototype)

The optional Planetary mailbox is the first direct Gaia → live-scene
control seam. It changes only simulated camera and game actors, without
keyboard/mouse injection, a network service, actual robot/drone/device,
or changes to the scene recipe JSON. It is independent of the casting
receiver and is **not** a control endpoint for Internet viewers.

## Enable a fresh app run

Create a new empty directory on a fixed local disk; it must not be a
junction/reparse path. Set `PLANETARY_SCENE_COMMANDS` to its absolute
path at launch. The already-running scene cannot gain this capability
without a new executable/launch. Hidden renderer tests and recipe/coupon
replays never enable it. Default off.

Example in PowerShell:

```powershell
$mb = New-Item -ItemType Directory (Join-Path $env:LOCALAPPDATA ("Planetary-CommandMailbox-" + [Guid]::NewGuid().ToString("N")))
$env:PLANETARY_SCENE_COMMANDS = $mb.FullName
# Launch the candidate as usual. It writes ready.json upon initializing.
# In another terminal, using the known exact mailbox:
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action status
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action look -HeadingDegrees 90 -PitchDegrees -5
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action walk -Forward 1 -Right 0 -Ticks 60
```

The runtime creates `ready.json` exclusively (schema 1, session nonce,
PID for diagnosis, next_id 1, supported actions). Never reuse an old
directory. The controller atomically replaces `command.json` using a
same-directory temporary file, waits for a matching `receipt.json`, and
never overwrites a pending unacknowledged command. The provided helper
also takes a single writer lock; this is a single-owner local protocol.
Keep the directory private to the logged-in user. No external service
needs access to it. Do not expose it to viewer/cast HTTP or a tunnel.

Example wire payload (replace session with the actual ready nonce):

```json
{"schema":1,"session":"<ready nonce>","id":1,"action":"look","heading_degrees":90,"pitch_degrees":-5}
```

* `status` is read-only and returns the currently observed pose and cinematic progress.
* `look` is absolute azimuth clockwise from north [0,360), pitch
  [-85,85] degrees, existing WalkCamera.Look. Eye does not move.
* `walk`: forward/right -1,0,1 relative to heading (not both zero),
  1–120 fixed 60 Hz ticks, normal walking speed. The existing contact and
  ground checks are reused, individual unknown steps refused. The
  command applies a discrete bounded group of CPU steps during one poll;
  it is not yet a visible animated cinematic, high speed teleport,
  or a mesh collision proof.

The frame thread polls at roughly 4 Hz, at most one command per poll.
A local held key or drag, active wheel, quit prompt, map, cinematic,
telescope, rover/drone mode, or airborne/unsupported camera prevents
movement. The read-only observation remains available. Commands are
schema-strict, max 4 KiB, and must carry the exact next monotonic ID.
Rejections for malformed/wrong-session/mixed/out-of-sequence inputs
do not consume an ID; a valid but currently unavailable command is
consumed as REFUSED, never replayed after conditions change. File
replacement in progress or oversized/unreadable input is ignored;
the writer should time out and inspect, not retry blindly.

Each receipt contains exact command SHA-256, session and next ID,
world/frame coordinate convention, scene revision, before/after poses
and their canonical serialized SHA-256, status and executed ticks.
`PARTIAL` denotes walking stopped before the requested ticks. The
receipt records only CPU state, **frame_status=NOT_MEASURED**; it does
not attest to rendered image quality, actual screen output or NASA
position accuracy. Failure to write a receipt halts further commands
until a new app run. No automatic restart, network binding or scene
JSON edit occurs.

## CPU evidence

```powershell
dotnet run --project experiments/walk-camera -c Release -- --mailbox-check <artifact-dir> <local-landing.json>
```

The test verifies lock/session/ID semantics, strict JSON validation,
before/after hashes, local priority, blocked ground, a 120-tick walk
on the actual Jezero source, and halting after a failed receipt write.
`--mailbox-listen <fresh-dir> <local-landing.json>` is a 15-second CPU
listener for testing the real controller CLI; it never renders and
never launches or communicates with a device.

## Bounded live cinematic preset

After enabling the mailbox, the owner can start the current scene's
`rover-sweep-v1` camera rail without altering the scene configuration:

```powershell
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action cinema -Preset rover-sweep-v1
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action status
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action stop
```

The runtime builds an illustrative world-space 12-second/720-tick
rail from the actual current pose and existing rover-sweep framings,
rotated to the current side of the displayed rover. It reuses the
film's arc-length Catmull-Rom spline; the look direction blends smoothly
toward the rover rather than interpolating two nearby moving points
that could produce a camera flip. The Sun, launch recipe, rover and
terrain remain as they were. Native supported ground and a placed rover
are required; the measured-sector and lunar cases are refused for this
preset. No scene reset, navigation teleport or open-ended orbit.
At the end it holds the final supported **standing-height** view.

Preflight samples every pose (including the existing 32-point
terrain sightline witness), refuses unknown terrain, checks a small
clearance from the placed robot footprints, bounded steps and angular
movement. This is a terrain/illustrative-placement clearance check,
**not a proof of collision against every rendered rock or mesh**.
The path is rechecked during playback and stops at its last valid
pose if support disappears. Manual input, modes, local Escape or
the `stop` command cancel immediately; no camera reset. A stalled
frame cannot cause arbitrarily large movement. The route hash and
current progress/state are in each mailbox receipt; use `status` to
observe completion. CPU pose hashes are not captured frames.

CPU validation on the original native landing tile, actual robot
asset meshes and the existing foreground-rocks camera:
```powershell
dotnet run --project experiments/walk-camera -c Release -- --live-cinema-check <artifact-dir> <landing.json> <robot-assets> <foreground-rocks.view.json>
```
The run exports six replay poses, the route hash, measured spatial
and angular bounds and `frame_status=NOT_MEASURED` for independent
Vulkan capture. Actual visual style and performance remain to be
validated by the renderer owner. No media/stream is generated here.
## Bounded simulated robots

The same local mailbox can control the **game's** Perseverance and
Ingenuity actors, using their existing terrain gates and simulation
ticks. No physical vehicle, controller, USB, network, or flight system
is accessed. The full native Mars terrain scene is required for remote
vehicle commands; measured stereo sectors, moons, local held controls,
telescope, map, quit, local/remote cinema and concurrent vehicle modes
refuse authority. Manual local controls always take priority.

Use the normal local script, substituting the current mailbox:

```powershell
# Rover: enter existing chase view, 60 x 1/60 s forward simulation ticks,
# then release and return to the previous walking camera.
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action rover-enter
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action rover-drive -Forward 1 -Turn 0 -Ticks 60
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action status
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action rover-leave

# Ingenuity: existing virtual takeoff, choose onboard/chase view,
# one-second flight pulse at 120 Hz, explicit landing.
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action drone-launch
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action drone-view -View onboard
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action drone-fly -Forward 1 -Side 0 -Up 0 -Turn 0 -Ticks 120
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action status
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action drone-land
```

Allow the existing virtual drone takeoff to gain height before
commanding horizontal flight. `rover-drive` accepts forward/turn
-1,0,1, 1–120 ticks (max 2 s); `drone-fly` accepts forward/side/up/turn
-1,0,1, 1–240 ticks (max 2 s), no boost, at least one axis engaged.
At most one pulse is active at any time. Ticks advance in the actual
render loop through existing game `RoverDrive.Tick` and
`DroneFlight.Update`, capped against stalled frames. The existing rover
ground/keep-out blocks cancel remaining pulse ticks. The drone's
existing geofence, clearance and landing state remain in force;
a completed pulse just releases the stick to its existing neutral/
survey handover, not a command to fly indefinitely. Use `drone-land`
or `robot-stop` for a virtual landing. `robot-stop` releases a rover
pulse; `rover-leave` returns the walking view. An active pulse is
cancelled on local input/mode change or failed mailbox receipt.

A command's initial receipt reports that a bounded pulse is armed,
not that movement is finished. Query `status` to observe exact simulated
positions, heading, view, current pulse tick/state and observation
hashes. There is still no rendered-frame evidence in this receipt.

CPU check on the original Jezero landing tile and original rover/drone
assets (no graphics/window):
```powershell
dotnet run --project experiments/walk-camera -c Release -- --robot-mailbox-check <artifact-dir> <landing.json> <robot-assets>
```

## Traverse of native Jezero (not another robot orbit)

```powershell
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action cinema -Preset jezero-traverse-v1
```

The second preset is a 42-second/2520-tick **one-way** regional camera
visit, starting from the current view rather than resetting to the
robot. Ten deterministic corridor candidates (five bearings and two
sides) are ranked by real native ground elevation range at key and
midway samples. The first fully terrain-clear rail is selected; if
none is admissible, refuse the request. Its eye keys traverse about
65 m forward with lateral drifts, examine nearby relief at low
altitudes, rise to show the distant horizon, pan across the terrain,
then settle at walking height. The look keys are world-space
directions interpolated smoothly, not a fixed rover target. It keeps
out of the two illustrative placed robot footprints and never
modifies the terrain, actor states, geographic reference or lighting.
It uses the current scene Sun; ordinary scene hot reload can still
change the time of day independently of the camera rail.

This is a local traversal of native Jezero terrain, not a claim that
it visits a particular named NASA outcrop or can travel to unregistered
sites. It has no full rock-mesh collision or photographic fidelity
proof. The route can be started again from a new valid current pose,
but is intentionally not a repeated orbit or continuous unbounded
loop.

```powershell
dotnet run --project experiments/walk-camera -c Release -- --jezero-traverse-check <artifact-dir> <landing.json> <robot-assets> <foreground-rocks.view.json>
```

The CPU test also checks the exact old rover sweep hash, verifies the
new traversal from both the original artist view and previous sweep's
end pose, exports eight world/geographic viewpoint slots (approximate
Mars coordinates, not NASA camera registrations) plus actual ground
and camera clearance values, and verifies stop/unknown-terrain
behavior. All image slots remain **NOT_MEASURED**.

## Virtual telescope

The native Mars scene's existing scope is addressable with the same
local, versioned mailbox, without new optical or device control:

```powershell
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action scope-open
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action scope-target -Target rover
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action scope-power -Power 72
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action status
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action scope-aim -HeadingDegrees 270 -PitchDegrees 3
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action scope-close
```

Open/close are idempotent. The scope stays at its real current
virtual station; closing restores the exact prior walking view.
Power is the existing 6–1000x optical projection, with the normal
smoothing from target to effective power. Aim is absolute azimuth
[0,360) clockwise from north, pitch [-89,89] degrees. The existing
globe/telescope renderer, range finder and compass are not replaced.
Local input, recent local wheel/zoom action and active vehicle,
cinema, moon, wheel, map or quit modes take priority over remote
optical commands.

Named aims `rover` and `ingenuity` use the currently placed simulated
models' chassis/solar targets from the existing fixed optical
witness; visibility is not guaranteed from arbitrary current angles.
`phobos` and `deimos` require a loaded above-horizon sky fixture that
is actually displayed, and the receipt labels its frozen NASA/JPL
sample time. Missing fixture, absent model or inactive optical
station is refused, not guessed. The scope receipt reports actual
station, direction, requested and effective zoom, field of view and
the explicit target provenance hint. A local aim change clears
that hint; it never claims that a rendered ray hit the named model.

```powershell
dotnet run --project experiments/walk-camera -c Release -- --scope-mailbox-check <artifact-dir> <landing.json> <robot-assets>
```
This CPU test checks the real native terrain and model aim points,
exact 1000x settling, idempotence, target/unknown fixture handling
and restoration. Actual rendered views remain NOT_MEASURED.

### Pulse motion evidence

A completed pulse counts **executed simulation ticks**, not a guarantee
of travel. Each pulse now retains start and last-command positions,
net horizontal displacement, integrated horizontal travel, vertical
delta and explicit movement outcome. These values stop accumulating
at pulse completion; the actor's current position can subsequently
change with ordinary neutral/survey behavior. Per-tick existing
simulation limit observations (for example RoverKeepOut, Radius,
UnknownNextGround, Floor, Ceiling) remain in the pulse receipt; we do
not alter or bypass those physics gates.

The controlled CPU reconstruction of the reported near-rover gate
geometry uses the actual native ground, a start just outside the
existing 1.9 m exclusion and a similar heading. It is **not** a
reconstruction of the live velocity, time or scene image:
```powershell
dotnet run --project experiments/walk-camera -c Release -- --flight-pulse-evidence <landing.json>
```

### Optional Ingenuity render attitude

`PLANETARY_INGENUITY_LEAN=1` with instanced flight enables a small
damped attitude based on actual sampled horizontal velocity and
acceleration. It leaves the virtual flight controller, position,
yaw, collision/clearance, rotor phase and camera untouched. The
same world-space quaternion is applied after each part's original
yaw/spin transform in the visible, PBR, wire and shadow passes.
It is zero in stationary lift/settled hover and parked state;
max allowed tilt 9 degrees. The look is illustrative, not an
aerodynamic or physical aircraft model. Unset flag retains the
original 16-byte pose and shader path unchanged; lean adds a
second vec4 to the instanced record only.

## Measured moon destinations and panorama

The existing F6/F7/F8 destination mechanism is available to the owner
without keyboard injection:

```powershell
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action world -Target phobos
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action cinema -Preset moon-panorama-v1
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action status
# After completion or stop:
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action world -Target deimos
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action cinema -Preset moon-panorama-v1
pwsh -NoProfile -File scripts/Send-SceneCommand.ps1 -Mailbox $mb.FullName -Action world -Target mars
```

Require existing measured shape assets via `PLANETARY_MOON_SHAPES` and
the original destination mode. Shape payloads are validated by the
existing NAIF manifest reader; missing assets refuse the command,
never substitute synthetic ground. The station and displayed Mars
direction are illustrative, not actual registered moon landing views.
The receipt includes previous/current world, shape manifest SHA-256,
before/after camera and provenance. Returning to Mars keeps the
original terrain, actors and exact camera. Repeated remote selection
of the current world does not reset its camera. Vehicle, local mode
or active cinematic prevents a remote destination transition. No
native Mars location is invented for Neretva or another unregistered
site.

The moon panorama is a finite 12s/720-tick stationary sweep: west of
Mars, east, and back to the existing framing. It uses the same
terrain/angle checks and stop command; works only at the loaded
moon viewpoint. No scene Sun replacement is performed: the existing
moon destination has its own illustrative light. Mars keeps its
hot-reloadable Sun for the return. Remote transitions preserve the
existing window title, allowing the window-only TV capture to keep
its target rather than silently retargeting it.

CPU evidence on the actual measured shape files and native Jezero:
```powershell
dotnet run --project experiments/walk-camera -c Release -- --world-mailbox-check <artifact-dir> <landing.json> <measured-moon-folder>
```
Actual GPU scene switching and Cast frames must still be verified by
the renderer owner; no network or device is started by these tests.

## Historical named waypoint (Sol 91)

`cinema -Preset jezero-sol91-v1` follows the native Jezero collision surface from the current pose to the NASA Sol 91 waypoint in `scenes/mars/jezero/control-points.json` (18.44388017 N, 77.45220705 E). The name identifies a historical location, not a reconstruction of the historical rover path. The command requires the Jezero geographic anchor, finite native height support, the ordinary walking-camera mode and preflight clearance. It refuses unknown ground; it never teleports. The live Cast witness reached 14598/14598 ticks, eye X/Z 79.118034/48.595177 m. The TV marker is screen-space AR projected from the same world coordinates and Vulkan view-projection; it is explicitly illustrative, not a physical sign or depth-occlusion proof. With the TV HUD enabled, the two bottom panel dimensions are reduced by 25%; the backplates are separately blended at opacity 0.52 while glyphs remain opaque.