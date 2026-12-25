# Ingenuity rotor-exposure prototype

Enable `PLANETARY_FLIGHT_INSTANCED=1` and `PLANETARY_ROTOR_EXPOSURE=1` together. Default is unchanged.

A two-blade rotor at the visual nominal 2537 rpm repeats its pattern at 84.5667 Hz. Instantaneous sampling aliases it to +24.5667 Hz at 60 Hz and -5.4333 Hz at 90 Hz. Correct rpm does not by itself remove this illusion.

This prototype bakes a phase-independent angular-average veil from the two actual local rotor meshes. It is a long-exposure illustration rather than an exact finite-shutter integrator (one 180-degree pattern period is 11.825 ms if blades are symmetric). It estimates the union of projected silhouettes, not summed triangle opacity. Each ring's coverage is sampled at 360 azimuths; opaque triangles within 0.105 m of the axis remain crisp hubs. A dedicated premultiplied veil pipeline depth-tests without depth writes. The body, flight pose, wireframe, original sharp shadow pass and parked opaque blades are unchanged. The disk approximation loses blade pitch, exact vertical movement, specular details, partial sweep and phase; transparent sorting, silhouette edge quality and atmospheric composition are not yet proved. No claim about real flight dynamics.

CPU/shader acceptance (from repo root):

    dotnet run --project experiments/shader-check

Optional asset check: set PLANETARY_ROTOR_CHECK_ASSETS to the actual existing pilot asset directory. The shader check then bakes both actual rotors and prints vertex counts, alpha maxima and cold CPU bake cost.

GPU acceptance still required before promotion:
- identical deterministic virtual poses at 60 and 90 Hz; compare short close exterior A/B sharp versus exposure; no camera blur;
- compare the stationary parked image, fuselage pixels outside conservative rotor projection, and shadows independently;
- report static and moving alias residual and GPU median/p95; no simultaneous GPU session;
- inspect at least one low viewing angle and one overhead angle. Reject if flat disks appear unnatural or sorting/depth becomes visible.
- test against the mobile PBR branch before composition: this branch is based on the earlier feedback candidate and not PBR-aware.

Observed 2026-12-23: app build 0 warnings/0 errors; ShaderCheck exit 0, 136 PASS (including both asset checks, 60/90 Hz sweep coverage difference 0.005556). Asset 1: 3396 hub vertices, 23040 veil vertices, peak opacity 0.194, CPU bake 308 ms. Asset 2: 3300 hub, 23040 veil, peak 0.197, bake 290 ms. This is initialization cost, not GPU cost. GPU NOT_MEASURED.

## GPU smoke result: HOLD (visual)

RTX 5080, 1280x720, MSAA 2, Sol4, VariedPebbles, Atmosphere, Clouds, SolarDisc; instanced flight both, only rotor exposure toggled. Hidden launch via Launch-JezeroPilot.ps1, 2026-12-23, both runs exit 0. Same flight positions/modes in both logs. Files under artifacts/rotor-gpu/off and on.

- Initial parked, landed, onboard PNGs SHA256-identical, 0 changed pixels.
- Chase: 23,384 changed pixels, bbox inclusive (500,279)-(779,388), max 193 RGB code values.
- Orbit: 32,535, bbox (497,263)-(781,414), max 141.
- Survey: 30,823, bbox (500,264)-(779,412), max 154.
- Changes visually localized around rotor projections. No independent body mask; overlapping silhouette changes are expected. No claim of all body pixels preserved.
- Human/agent still inspection: sharp blades visibly present OFF, while the averaged veil ON is barely visible against brown terrain. Helicopter can appear blade-less; not good enough to promote. No large opaque disk observed.
- 23/24 GPU timing rows respectively; unequal view frame counts, no matched performance estimate. GPU cost and temporal 60/90 Hz replay NOT_MEASURED. Rendered static views do not prove temporal stability.

Next variant should use bounded finite-shutter angular arcs (phase-aware partial sweep) and revisit shadow sampling, rather than artificially boost opacity. Use the same static and fixed-cadence moving witnesses. No integration.

## Finite-shutter variant (prototype, GPU not measured)

The former full-cycle veil at 78a8ccf remains a historical HOLD. This variant uses
the same opt-in flags, but samples a centered 1/120 s shutter at the flight
presentation's nominal 2537 rpm. The angular sweep is 126.85 degrees, represented
by 127 evenly spaced one-degree silhouette samples per output azimuth. A circular
average preserves the angular mean instead of boosting opacity. A 40-ring,
360-segment mesh retains empty angular gaps; it is posed by the same existing
flight vertex transform, including rotor angle and opposite rotations. The hub,
body, parked blades, wireframe and sharp shadow pass are unchanged. This is not
a simulation of rolling shutter or blade deformation; it is a projected local
surface approximation, with one fixed nominal angular velocity during flight.
No temporal stability or GPU performance claims are implied.

Independent rectangular two-blade witness uses analytic intersection of angular
intervals, not the production silhouette sampler. At radius near 0.4 m,
maximum absolute coverage error 0.003242, center 0.086614 (quadrature gap 0).
Mean coverage agrees within 0.006; phase witnesses at 60/90 Hz pass.
A planted near-full-cycle (179 instead of 127 samples) mutant is rejected by
the same witness (error 0.061453, nonzero exit). Original source restored
byte-exactly. Actual asset checks find 86400 veil vertices per rotor, peak
0.283 coverage (former average 0.194/0.197), and 3396/3300 sharp hub vertices.
This is physically motivated angular occupancy, not a brightness multiplier.
The larger mesh has a potential GPU cost; no timing claim until measured.

Repeat the same hidden Vulkan OFF/ON comparisons with identical flight poses
from the historical test above. Compare the exterior rotor regions, verify
parked/landed/onboard unchanged, visually examine whether arcs make the blades
more recognizable yet less stroboscopic, and keep HOLD until motion and GPU
cost are actually measured. This remains independent of PBR.

### Shorter shutter candidate

The 1/120 s candidate at 93f373a was rendered in Vulkan by the root supervisor:
12 OFF/ON captures, same poses, parked/landed/onboard byte-identical. The
comparison board (artifacts/evening-rotor-gpu/rotor-board.png) still reads as
nearly bladeless in the chase, orbit and survey images. HOLD.

One bounded follow-up uses 1/240 s: 63.425 degrees nominal, represented by
63 samples, with identical geometry, existing material and pose shader.
Analytic rectangular arc error 0.006491; center 0.174603 and gap 0; angular
mean unchanged at 0.061111 (analytic 0.063324). Actual NASA rotor peak
coverage 0.571 each; 86400 vertices each, unchanged from 1/120 s. A planted
127-sample mutation fails the independent arc witness (0.093099). The optics
are still illustrative; narrower shutter can improve recognizability at
the cost of less alias suppression. No arbitrary alpha or color multiplier
and no extra draw calls. Keep HOLD pending one real visual comparison,
motion evidence and timing; no more blind shutter retuning if it fails.

## Adapted candidate on measured-moon integration 76607e7

The older 1/240 s candidate is retained without further arbitrary shutter
retuning. At 30 Hz Cast, the 84.5667 Hz two-blade pattern aliases to
-5.4333 Hz; the nominal rate is not changed. The analytic rectangular shutter
transfer |sin(pi f t)/(pi f t)| at the pattern fundamental is approximately
0.81, so this shorter shutter only partially suppresses aliasing. A still
image cannot establish perceived motion quality.

The current flight PBR path retains the actual source body and copies complete
source material vertices for the sharp hubs selected by the same radius
predicate as the opaque source geometry. The swept region is the original
projected-color diffuse proxy, not a time-integrated PBR material. It uses
the same pose shader variant (including optional visual lean) as the rest of
the helicopter. Parked, landed, shadow-pass and wireframe use the original
draws. With exposure disabled no new pipeline or geometry is created.
Enable with PLANETARY_FLIGHT_INSTANCED=1 and PLANETARY_ROTOR_EXPOSURE=1.
Do not turn on by default: repeat the actual chase, onboard, orbit, survey
and parked A/B on the current renderer at 30 Hz Cast and 60 Hz presentation;
compare fixed camera/time, verify identical out-of-rotor regions, inspect
blade recognition, depth/sorting and sharp shadows. The two prior visual
HOLD results remain evidence against automatic promotion.
Current build: 0 errors, 3 preexisting Sol3 warnings. CPU/shader suite: 231 PASS, actual original NASA rotor meshes 3396/3300 hub vertices and 86400/86400 veil vertices, peak opacity 0.571 each. Analytic overlap maximum error 0.006491; Cast alias response 0.807922; lean variant compiles. Existing shader sources unmodified. No GPU test in this worktree.
