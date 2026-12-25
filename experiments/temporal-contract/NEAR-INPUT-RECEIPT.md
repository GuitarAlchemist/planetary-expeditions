# Near-only temporal input witness

Scope: a synthetic opaque ground and a translating rigid mover, not Jezero
terrain or DLAA/DLSS. The normal app does not allocate or use this witness.
No new dependencies, SDK or vendor API.

## Measured CPU proof

TemporalContract Release command (from repo root):

    dotnet run --project experiments/temporal-contract -c Release --no-restore

42 PASS (30 baseline + 12 new). Software triangle rasterization projects actual
TemporalFrame matrices and interpolates the surface; independent double
precision pinhole ray/plane oracle owns expected visibility and values.
3 x 6,279 samples = 18,837; ID/color/depth/vector agree, including static
alternating jitter, 1 m camera pan and 1 m object translation. Signed anchors:
+80 px at 10 m for camera pan; -160 px at 5 m for rigid mover. A revealed
near point has zero motion but changed previous visible ID. Outside opaque
near geometry the ID is zero (invalid coverage, not a claim about the sky).
The software HUD-color negative only tests the comparison contract: the
real application HUD has not been moved to a separate pass or observed.

Red controls: actual source sign flip caused FAIL for the camera pan
(-79.99997 instead of +80), source restored byte-exact, rerun passed.
Compiled vertex output locations {0,1,2}, fragment MRT locations {0,1,2,3};
actual shader recompile with ID relocated to slot 4 rejected. Wrong ID/color,
cleared depth, motion sign and HUD poisoning independently fail comparison.

8 km point: .100 px expected; near-projection inverse of far depth gives
>.86 px; cleared depth gives .800 px. All far/sky inputs remain excluded.

## Runtime candidate (compiled, GPU NOT_MEASURED)

Use the app's existing Brutal Vulkan dependencies. No window/surface.
One 640x480 graphics pass, 1x, four aligned debug color attachments:
RG32F motion in pixels, R32F common projected depth, RGBA32F debug
material (not scene beauty), R32_UINT visible object ID, with a private D32
depth test. Shader motion.vert variant shares the existing temporal uniform
and actual pose transform. Zero ID means no valid near fragment; no far
pass is silently represented by clear depth. Readbacks sample the same
oracle and compare the identical-scene repeat attachment bytes. No actual
HUD renderer here: the repeat is NOT a real GPU HUD-invariance test.

App Release build 0 warnings, 0 errors; exact GPU command from checkout:

    & src/PlanetaryExpeditions/bin/Release/net11.0/PlanetaryExpeditions.exe --temporal-near-witness experiments/temporal-contract

Only root owns GPU execution. A failure is a failure, missing support is
NOT_MEASURED. A success would establish only the isolated near raster
witness, not the engine's actual frame or SDK compatibility. The seven
existing renderer prerequisites remain missing. The real scene must still
compose near/far/sky consistently, separate HUD and world labels, export
actual pose and history resets, validate reveal/disocclusion, and compare
against MSAA2 with independent performance measures. No promotion.

Logs (local, not in Git): temporal-near-cpu.log, temporal-near-mutant.log,
temporal-near-gpu-build.log.

## Independent real RTX verification

On RTX 5080 queue 0, root ran the actual opt-in --temporal-near-witness
at 886fc4896e96af491fe2eecf810a03e871e11095, exit 0. Four aligned MRT
readbacks, each 6,279 pixels: still 1,564 covered, pan 1,564,
mover 1,762, identical repeat 1,762; all match independent pinhole.
Identical repeated pre-composition attachments are byte-exact (HUD
renderer not attached). This is real offscreen GPU near-only evidence,
not the actual Jezero renderer, HUD compositing, far/sky/depth coverage,
or DLAA/DLSS execution. No validation layer or GPU timing claimed.
Log temporal-near-rtx.log.

## Combined local candidate

First full CI rejected the old one-pipeline MSAA source invariant,
because the new explicit offscreen diagnostic has its independent 1x
MRT. Scope corrected to exactly the diagnostic file and explicit CLI
entry plus three 1x sample declarations, while preserving the single
scene pipeline assertion. Mutated its RasterizationSamples to 2x:
MSAA guard failed; restored source bytes exactly, green. Full integrated
CI exit0, 745 PASS lines. Actual combined RTX near witness repeated
all four attachment tests. Normal Jezero fixed Drone replay before/after
all six PNGs byte-identical. DLAA still not activated.
