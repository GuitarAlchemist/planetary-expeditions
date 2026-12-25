# Perseverance source constant metals (CPU VALIDATED / GPU HOLD)

The NASA/JPL-Caltech [Perseverance GLB](https://science.nasa.gov/3d-resources/mars-2020-perseverance-rover/) is pinned to SHA-256 `10db7c03a5e63a5a3b3e7baa6243aa4918ba045fa8ff0a731d0217491adc727f`.

This pass replaces the legacy per-vertex-color lighting of **only opaque constant metallic materials** on four source objects: `suspension`, `turret_obj`, `rtg`, `Body_Parts`. The omitted metallic factor in glTF is the specified default 1, not an inferred laboratory measurement. The source defines their base color and roughness, including aluminum (0.277), gunmetal (0.35), grey_brushed (0.945), array gold trim (0.20), gold (0.50). Total 49,668 triangles, 149,004 source vertices, 22 disjoint original spans. The Blender CPU bake verifies exact positions, normals and order against legacy vertices, and material counts against source primitives.

No source material has a base/MR/normal texture in this selected subset. A two-pixel constant array with 1px mip stores the source factors (sRGB-encoded base, linear roughness/metallic), validated independently by the runtime from the pinned GLB. The required unused neutral normal descriptor is never sampled. The existing shared GGX shader, its environmental reflection atlas and sun-shadow response are used, not new invented textures or a new light. **Textured foil_orange, gray krinkle, other normal-mapped/extension materials, the painted Body panel, wheels and Ingenuity are unchanged.** Source values are 3D asset authoring parameters, not calibrated reflectance.

Opt in with `PLANETARY_ROVER_METAL_PBR_DIR=<local payload>`. Without it the original draws remain unchanged. Wireframe and shadow take the exact original full mesh; the opt-in color draw leaves gaps in source order, replaces selected spans, then retains the existing separately opt-in body and wheel paths, and forwards the same parked/driving pose push constants. `PLANETARY_ROVER_METAL_PBR_PROBE=ids` selects twelve distinct magenta/green ID codes; `values` reports base red, roughness, metallic. Probes are diagnostic, not production exposure.

## CPU reproducibility

Use the existing offline source asset cache; the output directory must be new. No download or GPU needed. From repository root:

```powershell
& $blender --background --factory-startup --threads 2 --python-exit-code 1 --python experiments/jezero-pilot/bake/bake-perseverance-metal.py -- $sourceGlb $oldBodyF32 $freshMetalPayload
dotnet run --project experiments/walk-camera -c Release -- --metal-pbr $originalRobotAssets $freshMetalPayload $terrainJson
dotnet run --project experiments/shader-check -c Release
dotnet build src/PlanetaryExpeditions -c Release
```

Observed local bake manifest SHA-256 `bfb91d8b20288d928bc7d7750e29fb0059cddbe84d500667f9b5d77c1c131dd6`, geometry SHA-256 `cc32b631adf410d3ca304d9f6e6cd7b722e0aecf08fdfb66567a6ff3ee836e6a`. CPU parked-rover geometry checks include rehashed span, position, layer, base and metallic contamination mutants. All 19 pre-existing shader digests match base `6d11d2e`. Metal beauty/ID/value compile; beauty reads base, MR, environment and shadow, not a normal texture. The three arrays together contain 720 bytes of derived local constant data, with geometry 5.36 MB. No source or derived asset is committed. Respect NASA/JPL asset provenance and third-party terms.

## Root-owned GPU validation before promotion

HOLD: do not turn on by default or interrupt the user's open scene. When explicitly available, use same camera/solar/exposure, with Body and wheel settings held fixed. OFF/ON one metal toggle, beauty/values/IDs, near and opposite views. Preserve all pixels outside the exact ID mask and separately compare the original shadow pass. Observe high and low Sun, exposure clipping and material-dependent reflected fill, including grey_brushed vs aluminum vs gold. Include driving and wireframe cases. Occluded source IDs remain NOT_MEASURED; no claim of photorealism or performance until measured. Textured foil is a separate candidate.

## Extended source metals: mast, arms and cameras (CPU VALIDATED / GPU HOLD)

The initial four-object selection left many source metal pieces on the old
flat vertex-colour path. The same pinned NASA GLB identifies fifteen **opaque
constant metal** layers throughout the non-wheel rover body. No albedo, normal
or metallic/roughness images are invented. The three newly included constant
source materials are `aluminum.003`, `aluminum.001` and `iron`; the twelve
previous layer IDs retain their order and all their original assignments.
The existing painted `Body` panel and wheel material routes stay independent.
Textured foil, krinkle, painted plastics, glass and extension materials remain
unchanged; this does not claim all NASA materials are complete.

The expanded bake covers 86,182 triangles (65.5% of the 131,505-triangle body)
versus 49,668 (37.8%), an additional 36,514 original triangles. Geometry,
normals, source order, silhouette, collision, and full shadow/wireframe mesh
are untouched. The renderer precomputes disjoint draw intervals across the
painted panel split; adjacent metal spans are merged without reordering.
The exact shader modules, BRDF and prefiltered synthetic environment are
unchanged. No new light, normal detail or measured BRDF is claimed.
The draw count increases from 23 to 117 across the full ordinary body interval;
GPU latency/FPS and animated driving remain to be measured, not assumed.

Build this expanded local payload with the same script and an additional
`--expanded` argument after the new output path. The regular three-argument
invocation still regenerates all five legacy payload files byte-for-byte.

```powershell
& $blender --background --factory-startup --threads 2 --python-exit-code 1 --python experiments/jezero-pilot/bake/bake-perseverance-metal.py -- $sourceGlb $oldBodyF32 $freshExtendedMetalPayload --expanded
dotnet run --project experiments/walk-camera -c Release -- --metal-pbr $originalRobotAssets $freshExtendedMetalPayload $terrainJson
```

Local expanded manifest SHA-256 `922c7634b86ca5d7ca6f2777d07ae30fc3eeedc63f558479262ceafabbd52717`;
geometry SHA-256 `5152bff127a2a8d1f2e7fdedfae76f042699e12699c5c5c32a9645ada0e828`.
The expanded source-order spans are pinned by a canonical SHA-256 and validated
against the separately decoded original vertex stream and all fifteen source
material factors. The CPU tests partition the actual mesh into exact metal and
ordinary intervals, with and without the existing painted Body/wheel pass,
verify all previous assignments survive, and reject rehashed geometry, span,
layer, base and metallic factor mutations. No data files are tracked.

For GPU A/B, keep every other launch argument/environment fixed and switch
only `PLANETARY_ROVER_METAL_PBR_DIR` between the original validated 12-layer
payload and the expanded 15-layer payload. Pin weather time and solar/exposure,
leave the original Body/wheel payloads enabled. Use `PLANETARY_TELESCOPE_REPLAY=closeup-metals-v1`
with `--hidden --capture-dir <fresh>` and the standard terrain+neighbor arguments,
without `--view` or another replay. It captures four real telescope images at
12x and ~71.5x, on two fixed aims tested against the original rover geometry;
range/bearing may be held fixed or disabled. Also keep the existing
`closeup-robots-v1` for broad negative controls, or the Body near/opposite
scene cameras when inspecting total coverage. A same-build original-payload
capture should first match the prior version; do not promote if it fails.
An expanded ID-probe capture (`PLANETARY_ROVER_METAL_PBR_PROBE=ids`) uses
the same formula as before; 15 distinct IDs fit the original 16-code range.
Mask both A/B outputs by the **newly selected region**, not the entirety of
metal coverage, and retain old metal/terrain/Ingenuity pixels. Assess clipping,
contrast between source roughness values, and GPU cost; this is a candidate,
not yet a photorealism or performance claim.
## Source thermal foil / krinkle (CPU VALIDATED / GPU HOLD)

The pinned NASA rover GLB also contains `foil_orange` (source material 33,
roughness 0.23636, default metallic=1), `gray_krinkle` (28, roughness 0.50,
metallic=0), and `black_krinkle` (42, roughness 0.73182, metallic=0). Their
base colours and roughness are constants. They reference a real 512x512
WebP tangent normal texture with glTF scale 2 and TEXCOORD_0. All three image
references contain byte-identical source data, SHA-256
`74ea208d3d49600e918776910e0688dd6530bcb8a2b1fbeb0397e25fbafe54a5`.
The extension shares that one map (1,398,100 bytes including ten mips),
not three redundant maps. It does not create a displacement, metallic,
roughness or albedo image. The normal scale is applied once before the
normalized mip packing. The gray/black insulating surfaces remain dielectric.

This additional 18-layer payload covers 88,477 triangles, including 2,295
new original source triangles in five spans: orange foil (141), gray
krinkle (1,464), black krinkle (690). **Only 2,213 have nondegenerate UV0**;
80 orange triangles on arm/arm.003 and 2 black antenna triangles have
degenerate source UV0. The shader's existing `detailNormal` tangent guard
keeps their geometric normals. UV1/2 are not substituted or invented. The
CPU check counts these source limitations and verifies no geometry change.
Existing 15-layer payload geometry and texels remain exactly identical
within the expanded asset, and the original eight material shader modules
compile to exactly the same bytes when foil is disabled. The normal selector
only admits layers 15..17; prior 15 layers retain geometric shading normals.
The ordinary body draw count grows from 117 to 121; performance is not yet
measured. Constant factors reflect the source 3D asset, not a measured foil
BRDF or a calibration against rover photography.

Generate a fresh local directory (no data in Git); `--foil` includes the
expanded metal geometry and constant texels. The second command completes
its normal atlas and hashes; an incomplete payload is refused.

```powershell
& $blender --background --factory-startup --threads 2 --python-exit-code 1 --python experiments/jezero-pilot/bake/bake-perseverance-metal.py -- $sourceGlb $oldBodyF32 $freshFoilPayload --foil
python experiments/jezero-pilot/bake/bake-perseverance-foil-normals.py $sourceGlb $freshFoilPayload
python experiments/jezero-pilot/bake/verify-perseverance-foil-bake.py $sourceGlb $oldExpandedMetalPayload $freshFoilPayload
dotnet run --project experiments/walk-camera -c Release -- --metal-pbr $originalRobotAssets $freshFoilPayload $terrainJson
```

The independent verifier compared all 258,546 previous vertices (all nine
words), constant texels, 45 scalar samples from ten mips, and rejected 41
samples of an unscaled-normal mutant. Derived normal atlas SHA-256
`364476b1874662d34d92a08c5b50a24eed295f47ea994b8fe99304a196fd7410`,
UV-bearing geometry `9d6aa67255283e30f02dbf29031413972470f2055f63914bcd4d1c34e0e25bbc`,
manifest `4907fab672a79fa429caa4f18a614967059f858927f98cf9dabed90c19e29295`.
Runtime pins the normal and geometry hashes, source image hash, factors and
span table; rehashed mutations to normals/UVs must still be refused.

For a root-owned hidden A/B, retain all existing rendering/exposure/weather
settings and toggle only `PLANETARY_ROVER_METAL_PBR_DIR` between 15-layer
expanded and this 18-layer payload. `PLANETARY_TELESCOPE_REPLAY=closeup-foil-v1`
uses two zooms for each of the three original source witnesses, with no
`--view`, using existing measured terrain/neighbor args and a fresh capture
folder. Expected `telescope-foil-orange-{modest,high}.png`, `-gray-...`,
`-black-...`. The source UV0 support of each centre ray is checked on CPU.
The optional 18-layer `ids` probe encodes `(layer+1)/32` (old 15-layer probe
uses `/16`), so decode IDs with the appropriate divisor rather than compare
probe colours directly. Compare beauty outside newly selected layers as
negative controls; validate visually and measure performance before making
claims. No Vulkan work or live renderer restart was attempted here.
## Optional scene-sky chromaticity witness for metallic reflections (CPU candidate / GPU HOLD)

At runtime the source constant-metal pass uses the local `jezero-environment.rgba16`
roughness-prefiltered, synthetic environment. Its original baked linear R/B is
2.64 at the zenith, 2.57 at the horizon, and 4.52 at the ground pole; it is not a
measurement. For the selected suspension source `gunmetal`, R/B of the glTF
base factor is 1.06; a copper cast here need not mean the material is copper.
The selected suspension layers in the 18-layer payload have no actual copper
or bronze IDs. This is an illumination issue, not permission to recolor the
NASA asset. NASA's Sol 46 WATSON portrait PIA24542
([source](https://science.nasa.gov/photojournal/perseverances-selfie-with-ingenuity/))
is an independent qualitative comparison, not matched-pose radiometric truth.

Set `PLANETARY_ROVER_METAL_LIVE_SKY=1` with the existing opt-in metal payload
and `PLANETARY_ATMOSPHERE=1`. `liveSkyReflection=True` in the metal startup line
confirms the variant. Off by default; ID/value probes stay bit-identical. Only
metallic source spans above the local reflection horizon can change. The sky
chromaticity comes from the same `dustySky` function and palette as the visible
atmosphere, smoothly blended toward zenith for larger roughness. The original
prefiltered illumination luminance is preserved (Rec.709 linear Y), as are
below-horizon ground reflections, dielectric krinkle, source base factors,
roughness, normals, geometry, direct shadowed sun, Fresnel and descriptor ABI.
This is **not** a GGX convolution of the live cloudy sky, nor a physical Mars
BRDF or calibrated reflectance; it is a bounded optical consistency witness.

Test independently with `dotnet run --project experiments/shader-check -c Release`
and compare exact fixed-camera, fixed-light off/on beauty, values and IDs. Probe
at high and low sun with the same wheel/body flags; verify all nonmetal pixels
and below-horizon cases exact. Keep GPU and photorealism promotion HOLD until
that A/B and temporal/performance check take place; do not seize the live GPU.
