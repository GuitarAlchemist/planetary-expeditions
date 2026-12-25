# Directional sampling of the existing soil textures (opt-in)

## Problem and scope

The landing scene's shallow ground views blur the already authored detail into
horizontal bands. The soil's common repeat sampler (`VulkanRenderer.LocalSoil.cs`)
has trilinear mips and no anisotropy. At grazing incidence, the two screen-space
UV derivatives define an elongated pixel footprint. An isotropic mip has to blur
the resolved transverse axis as well as the unresolved long axis. That is a
sampling problem, not evidence for additional Martian sand grains.

`PLANETARY_DIRECTIONAL_SOIL=1` enables a narrowly scoped alternative, only on the
ordinary local-soil beauty branch. It evaluates the two principal axes of the
UV Jacobian in texel units, uses four symmetric taps along the long axis and a
trilinear mip with effective isotropic width `max(1, minor, major / 4)`. The
effective anisotropy is capped at four; the existing sampler remains in use for
magnification and low anisotropy, with a smooth transition from ratio 1.5 to 2.5.
The local soil's albedo layers and its material-selection data share the same
footprint. No new texture, random grain, geometry, atmospheric effect, Vulkan
feature, push constant, descriptor, or native source color is introduced. Real
rock materials, measured patches protected by the normal renderer, shadows,
labels, moons, distant meshes and robot textures are not deliberately changed.
This is not GPU hardware anisotropic filtering or exact EWA reconstruction.

The source textures are the two existing procedural Blender look-development
tiles (`jezero-soil-albedo.rgba`, `jezero-soil-data.rgba`), not NASA reflectance.
Do not promote a reduction in their filter error into a NASA photorealism score.
Actual Bright Angel's existing source comparison is an independent reminder of
the remaining material/light mismatch: its 726,606 conservative supported
pixels have Vulkan luma correlation 0.4902, versus 0.9996 in the intentionally
same-photo CPU replay. The latter is not relightable albedo. Enchanted Lake's
473,064 supported pixels are a different camera and scene. We did not derive
material parameters by fitting either reference. The new feature preserves
invented detail already present rather than inventing detail in unknown areas.

## CPU evidence

`experiments/shader-check/DirectionalSoilCheck.cs` checks the mathematical
footprint, direction rotations, degenerate footprints, continuous blending,
analytic sine-wave averages (including the unresolved long-axis wave), and
compiles the actual shader variants. The optional asset witness reads the
actual mips packed by the app, converts the albedo to linear light and averages
periodically wrapped level-0 bilinear samples over the full projected pixel
parallelogram. Its 48×48 dense integration (convergence checked at 96×96) is
independent of the four-tap approximation or mip stack. The isotropic CPU
reference is `max(length(dx), length(dy))` trilinear LOD, **not a bit-exact model
of a vendor's implicit textureGrad algorithm**. Fixed random seeds, 256
footprints per material layer and payload, long axis 8–48 texels, short axis
1–3 texels, random footprint and screen rotations. The preregistered acceptance
threshold is at least a 5% RMS reduction on all four payload/layer cohorts.

Run the ordinary shader checks without requiring local assets; the external
data gate is explicitly `NOT_MEASURED` in that case. To test against a genuine
local pilot cache and the original shader folder:

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:PLANETARY_DIRECTIONAL_SOIL_ASSETS='<existing pilot assets directory>'
$env:PLANETARY_DIRECTIONAL_SOIL_BASELINE='<shader output folder from 71a7aff before this change>'
dotnet run --project experiments/shader-check -c Release
```

The pre-change output folder must contain the generated terrain-contract.glsl.
No remote data or new packages are required by this optional witness. Assets
are not part of the commit. The locally inspected SHA256 receipts are
`BB1A1907018F9046708F5B4843EE84DFEF857C12E1AEE305FBC997DD029EB0EC`
(albedo) and `1E989A3D71FBB98CA62FBFEE8DDB6E4399021376C94B1FD6173187D2AF01D5E5`
(data). Both are 2,796,200 bytes: two 512px RGBA layers and ten packed mips.

| Texture / layer | Isotropic RMS | Four-tap RMS | Reduction |
| --- | ---: | ---: | ---: |
| Albedo dust | 0.004897 | 0.001703 | 65.2% |
| Albedo basalt | 0.004384 | 0.002312 | 47.3% |
| Data dust | 0.024484 | 0.013444 | 45.1% |
| Data basalt | 0.043093 | 0.023107 | 46.4% |

Another 16 translation-only phase tracks per cohort with 16 equal sub-texel
steps each (1,024 steps total) compare the change between frames to the change
in the independent dense box integral. Temporal-delta RMS drops by 17.6%,
23.7%, 6.3% and 18.1% in the same order. All four meet the predeclared direction
of improvement. This isolates texture phase error; it does not exercise Vulkan
motion vectors, actual screen/orientation changes, or the procedural grain.
All 227 shader-check PASS lines, including 16 exact pre-change OFF SPIR-V
comparisons and 16 enabled/diagnostic confinement comparisons, succeeded.

These error units are linear luma for albedo and the scalar red channel of the
data texture; they are not pixel appearance of the scene. No GPU or calibrated
NASA source material inference occurred here.

## GPU gate (parent only, after active renderer has closed)

Use the integrated candidate's existing scene plan, assets and cache without
changing the user's active window. Reuse its fixed `--view` fixture: the
foreground-rocks art camera is illustrative, **not registered to a NASA photo**.
Hold scene file, camera, dimensions, MSAA, Sun, weather second (18.5), shadows,
all other flags and GPU constant. In fresh output directories render:

1. OFF, repeated OFF, ON, repeated ON, using the parent's hidden launch harness.
   The only intentional change is `PLANETARY_DIRECTIONAL_SOIL=1`; unset = OFF.
2. Inspect matched ground-only crops near the foreground and around grazing
   angles. Check that the scene geometry, silhouettes and sky/robot masks are
   unchanged (sky and robot colors should be byte-exact if the replay is exact).
   Include a top-down close-up and the high-magnification scope control: an
   isotropic/magnified footprint must not invent detail. Use the same capture
   provenance and source-pose CSVs, not arbitrary images.
3. Repeat a short camera walk at fixed `dt` and known Sun/clock, compare the
   anti-aliased temporal deltas and median/p95 GPU time with equal warmed frame
   windows. Stop if temporal error rises visibly, sampling cost is excessive,
   the material-selection border flickers, or unchanged controls regress.

Compare nearby illustrative ground against real NASA visual references for
texture appearance only. The available registered reference pair uses
different geography (Bright Angel Sol1175, Enchanted Lake Sol424), optical
centers and illuminations: do **not** claim a pixel error improvement from a
landing-site art camera versus those references. A true source-matched A/B
requires composing the candidate into the native registered context branch and
rerunning its exact camera, source support/provenance masks and calibrated
images; that branch's protected native measured surface may be unaffected by
this local-soil option. Thus source-matched photometric promotion is HOLD, as
is claims of GPU temporal stability or performance until real measurements.
