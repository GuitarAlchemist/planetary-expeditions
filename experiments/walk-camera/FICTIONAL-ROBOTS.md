# Fictional inspection robot experiment

Opt in using `PLANETARY_FICTIONAL_ROBOTS=1` on the ordinary local Jezero
walking scene with original NASA rover assets, native geographic terrain
and `PLANETARY_REAL_TEXT=1`. The two original procedural meshes are
fiction (not NASA designs or datasets), explicitly labeled in English or
French. They remain separate from the NASA rover/Ingenuity. No launch in
measured stereo sectors, synthetic scenes, hidden captures or regional
multiworld playback. No navigation/control protocol or real device access.

- **Dog:** four two-link inverse-kinematic legs, diagonal gait (0.84s
  stride; 61% stance), 0.62m/s circular inspection path, 0.14m swing
  clearance. A planted foot stays fixed in world X/Z and is sampled from
  supported ground. It refuses invalid ground or infeasible IK.
- **Serpent:** twelve articulated 0.25m horizontal links trail a 0.37m/s
  circular inspection path with a lateral yaw wave. Each node/midpoint
  must have finite support; steep links are withheld. Vertical differences
  can vary the 3D link length slightly.
- Distinct small inspection zones next to the original parked rover are
  intentionally illustrative. Broad rover/helicopter proximity exclusion
  hides a conflicting fictitious pose; no mesh-accurate continuous
  collisions, physical weights, motor torque, slip, stability or control
  dynamics are claimed. Robot parts are original Blender-designed industrial meshes with an authored GGX palette.
- The solver is pure, fixed-tick kinematics, not dynamics. It does not
  pretend to simulate reduced gravity. For future dynamic locomotion use
  the existing planetary `Stage.Gravity` seam, with Mars g ≈ 3.71 m/s²:
  mass is unchanged, weight = mass × g. This prototype changes neither.
- Renderer: one small capped host-visible vertex buffer per frame slot,
  updated only after the corresponding fence and shared by color/shadow
  passes. 20 Hz mesh snapshots; one static notice upload per window size.
  This is a build-only rendering path until a later visual/GPU witness.

CPU:
```
dotnet run --project experiments/walk-camera -c Release -- --fictional-robots <native-landing.json>
```

32 checks pass: deterministic 1200 samples at 60Hz, two robots, 36966
vertices, outward normals/triangles, exact two-link lengths and grounded
stance, fixed horizontal serpent links, no overlap in flat witness,
unknown/nonfinite ground and actor exclusion. Native Jezero HiRISE
ten-second witness: both robots present 600/600, measured stance contact
error 0.000000m. Release application build succeeds; no GPU or live scene
was launched.

## Explicit single-window hidden capture witness

The ordinary hidden/diagnostic mode remains off. To request only this
illustrative local witness, set the distinct variable
`PLANETARY_FICTIONAL_ROBOTS_CAPTURE=1` and use the original single HiRISE
landing tile, `--hidden` and a new/empty `--capture-dir`. The real text
and original NASA robot assets are required; measured stereo, ridge,
neighbor, alternate camera, lunar fixture, competing capture/probe and
regional modes refuse before opening a window. The original scene
configuration supplied by the caller controls the Sun.

One invocation generates two fixed overview pictures at ticks 0 and 60,
and separate quadruped and serpent closeups plus a crawler broadside at tick 60:

- `fictional-overview-0000.png`
- `fictional-overview-0060.png`
- `fictional-quadruped-0060.png`
- `fictional-serpent-0060.png`
- `fictional-serpent-side-0060.png`
- `fictional-quadruped-profile-0060.png` (neutral)
- `fictional-quadruped-standing-0060.png` (neutral three-quarter)
- `fictional-quadruped-clear-design-0060.png` (same pose/camera, different illustrative 35-degree Sun)
- `fictional-receipt.json` with simulation ticks, view coordinates and
  actual captured-file SHA-256 hashes (written only after all captures).

The notice is mandatory; no silent omission. The 32 CPU tests include
the exact capture domain, eight deterministic camera plans, complete
frustum coverage of both robots in the two overview views with an 8%
margin, and all articulated joints in the closeups. No visual or GPU
claim is made before running the command.

Example on the local PC, from this worktree, PowerShell:

```powershell
$env:PLANETARY_FICTIONAL_ROBOTS_CAPTURE='1'
$env:PLANETARY_REAL_TEXT='1'
$env:PLANETARY_ROBOT_HUD='0'
$env:PLANETARY_ROBOT_VIEW='pair'
$env:PLANETARY_TEXT_LANG='fr'
$env:PLANETARY_ROBOT_ASSETS='C:\PlanetaryLocalData\Planetary-Jezero-Robots-Pilot\assets'
& .\artifacts\fictional-robots-refined-build\PlanetaryExpeditions.exe .\scenes\mars\jezero\blue-sky-dunes.scene.json --terrain C:\PlanetaryLocalData\Planetary-Jezero-CTX-Distant-20261220\data\cache\jezero-landing.json --hidden --capture-dir .\artifacts\fictional-refined-proof
```

Optional known visual-only regional backdrop: pass
`--distant <jezero-ctx-distant.json>`; it does not participate in contact.
Use a clean process environment without other Planetary diagnostic flags.

## Deterministic locomotion video (separate opt-in)

Use the original native landing tile and known source robot assets. Explicitly
set `PLANETARY_FICTIONAL_ROBOTS_VIDEO=1` instead of
`PLANETARY_FICTIONAL_ROBOTS_CAPTURE`; both flags at once, visible mode, no
shadows, or competing capture missions are rejected before GPU setup.

```powershell
$env:PLANETARY_FICTIONAL_ROBOTS_CAPTURE=$null
$env:PLANETARY_FICTIONAL_ROBOTS_VIDEO='1'
$env:PLANETARY_REAL_TEXT='1'
$env:PLANETARY_ROBOT_HUD='0'
$env:PLANETARY_ROBOT_VIEW='pair'
$env:PLANETARY_TEXT_LANG='fr'
$env:PLANETARY_ROBOT_ASSETS='C:\PlanetaryLocalData\Planetary-Jezero-Robots-Pilot\assets'
& .\artifacts\fictional-robots-video-build\PlanetaryExpeditions.exe .\scenes\mars\jezero\blue-sky-dunes.scene.json --terrain C:\PlanetaryLocalData\Planetary-Jezero-CTX-Distant-20261220\data\cache\jezero-landing.json --hidden --capture-dir .\artifacts\fictional-video-proof
```

One hidden render session yields two eight-second sequences:
`dog/frame-0000.png` through `frame-0119.png` and
`serpent/frame-0000.png` through `frame-0119.png` (1280x720, 15 fps).
Ticks 0, 4, ..., 476 come from the original 60 Hz simulator, no interpolated
frames. Each view tracks the moving subject; the illustrative 35-degree Sun
stays constant for both clips. One fixed world-space directional shadow map
per clip is preflighted over its actual casters and conservative reference
plane projections, rather than moving the map with every camera frame.
The genuine fictional overlay remains present. Full PNG SHA-256 hashes,
ticks, poses, views and lighting appear in `fictional-video-receipt.json`
only after both clips complete. Dimensions, frame count, and disk budget
are checked; at most 2 GiB total PNGs, 16 MiB per frame, no retained image
sequence in RAM.

Encode the verified PNGs externally, silently (the app does not invoke FFmpeg):
```powershell
ffmpeg -framerate 15 -i .\artifacts\fictional-video-proof\dog\frame-%04d.png -frames:v 120 -c:v libx264 -pix_fmt yuv420p -an .\artifacts\fictional-video-proof\dog.mp4
ffmpeg -framerate 15 -i .\artifacts\fictional-video-proof\serpent\frame-%04d.png -frames:v 120 -c:v libx264 -pix_fmt yuv420p -an .\artifacts\fictional-video-proof\serpent.mp4
```

37 CPU checks pass, including every 240 planned frame's full subject mesh
coverage, distinct motion, continuous camera, and fixed directional shadow
coverage. Minimum per-frame subject motion: dog 0.041 m, serpent 0.025 m.
Shadow map radii for the known landing tile: 5.11 m and 5.00 m respectively.
Four actual invalid CLI preflights were verified, no GPU initialized.
Actual rendered frames and encoded video must still be verified on RTX.

### German Shepherd variant

Keep all the existing explicit capture/video flags and additionally set
`$env:PLANETARY_FICTIONAL_DOG_BREED='german-shepherd'`. Use the new
`artifacts\fictional-robots-breed-build\PlanetaryExpeditions.exe` and a fresh
capture directory, for example `artifacts\german-shepherd-proof`.
Unsetting the breed flag or setting it to `malinois` restores the exact default
Malinois mesh and poses. The capture receipt identifies the breed; the same
15 fps video command works with the alternate animal. 43 CPU controls now
include 600 native German Shepherd poses and complete camera/video validation.

### Fast independent locomotion choices

Enable `PLANETARY_FICTIONAL_DOG_GAIT=run` for either canine breed, and/or
`PLANETARY_FICTIONAL_SNAKE_GAIT=fast` for the longer crawler. These selectors
only alter an already enabled fictional exhibit. Use
`artifacts\fictional-robots-fast-build\PlanetaryExpeditions.exe`
and the same explicit still or video mode in a new capture directory. Both
selectors default to `patrol` (old trajectories/poses); unknown names are refused.
Selections can be combined or used independently and are recorded in the receipts.

- Dog run: measured horizontal 1.800 m/s instead of 0.62; route radius 3.4 m
  in its separate supported zone, gait period 0.54 s, stance fraction 44%,
  nominal stride 0.972 m and swing lift 0.19 m. Stance lock is retained.
  Short intervals with all feet in swing use a bounded equal-height aerial
  arc with illustrative Mars gravity 3.71 m/s², not a full dynamics model.
- Fast crawler: 18 x 0.25 m modules (4.5 m long chain rather than 3 m),
  measured 0.900 m/s instead of 0.37, radius 3 m on its distinct supported
  path and wave frequency 5.8 radians/s. The old 12-link crawler and its
  0.37 m/s patrol are unchanged.

The combined fast witness remains bounded under the 45,056-vertex capacity.
Both breeds and the 18-link crawler achieved 600/600 native poses. Dog
stance center error zero; 67 sampled airborne instants over each ten-second
inspection, minimum reach reserve 0.071m, sampled limb-center separation
0.164m (Malinois) and 0.223m (German Shepherd). Crawler non-neighbor centers
remain >=0.488m and sampled native tread clearances +2.3..+3.6mm. The 120
frame video preflights preserve unique motion and full mesh framing, with
minimum step 0.120m for dog and 0.060m for crawler. No actual dynamic gait
certification or visual result is claimed by CPU tests.

### Natural four-beat walking profile

For either breed set `PLANETARY_FICTIONAL_DOG_GAIT=natural-walk` instead
of patrol or run, using `artifacts\fictional-robots-walk-build\PlanetaryExpeditions.exe`.
The original slow patrol and running profile are unchanged. The new walk
uses a lateral four-beat sequence (LH, LF, RH, RF) with 72% stance,
0.68m/s motion and 1.20s cycle. Nominal per-leg stride is 0.816m versus the
default 0.521m (+57%); cadence is lower. The swing uses a quintic easing
position and squared-sine lift to ease into and out of support. Foot stance
remains world-locked. Small body phase/pitch and tail counter-sway are
illustrative; the sensor head remains horizontal in pitch. No force
balance, energy or animal dynamics certification.

Both breeds passed 600/600 native poses, at least two stance feet at
every sampled instant, sequential touchdowns, exact support, and full
120-frame video preflight. Minimum reach margins 0.051/0.053m, sampled
nonneighbor limb distance 0.155/0.208m, takeoff/touchdown step <=0.0001m.
Pitch range 0.040 radians, tail sway 0.150 radians. The 62 CPU controls
verify prior variants plus this independent gait.

The more distinct German Shepherd revision uses
`artifacts\fictional-robots-distinct-breed-build\PlanetaryExpeditions.exe`;
set `PLANETARY_FICTIONAL_DOG_BREED=german-shepherd` as before. The new dog's
full torso is 1.416 m long and 0.594 m wide; original Malinois/serpent
assets remain unchanged. The shared patrol, fast gait and natural walk
continue to pass, including the revised body and tail.

### Gallop profile and single-subject video

For either breed use `PLANETARY_FICTIONAL_DOG_GAIT=gallop` and the executable
`artifacts\fictional-robots-gallop-build\PlanetaryExpeditions.exe`.
Other gait profiles remain unchanged. This is a distinct paired-contact
gallop-like bound (rear touches at 0 and .10 cycle, front at .52 and .62),
2.800 m/s measured, 0.48-second cycle, 1.344m stride, 31% stance, 0.23m lift.
A bounded Mars gravity (3.71 m/s²) arc applies in the aerial phases;
stance compression, 12° pitch range, 11% axial extension range, head
pitch stabilization and tail pitch counter-motion are illustrative
kinematic cues, not validated animal or articulated-spine dynamics.

The mesh has a single torso, so the gallop extension is intentionally a
bounded whole-torso scale surrogate with its hip mounts moved consistently;
it does not purport to simulate a flexible structural spine. Both breeds
sampled 600/600 native poses with 126 fore-pair, 126 rear-pair and 66
airborne instants, measured zero stance error, minimum reach reserve
0.061m / 0.086m and sampled inter-limb spacing 0.188m / 0.289m.
All 120 frames were preflighted per breed, movement >=0.187m per frame.

To avoid rendering an unwanted clip, explicitly set
`PLANETARY_FICTIONAL_VIDEO_SUBJECT=dog` or `serpent` alongside
`PLANETARY_FICTIONAL_ROBOTS_VIDEO=1`. Unset or `both` preserves the previous
two-clip default. The selected clip only is planned and captured; receipts
carry the exact selected subjects and clip count. Invalid values or a
subject selector without the video mode fail before GPU setup.
