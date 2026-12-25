# Source-based Perseverance wheel materials (HOLD)

The downloaded NASA/JPL-Caltech [Mars 2020 Perseverance Rover model](https://science.nasa.gov/3d-resources/mars-2020-perseverance-rover/)
is pinned by `Get-RobotSources.ps1` to SHA-256
`10db7c03a5e63a5a3b3e7baa6243aa4918ba045fa8ff0a731d0217491adc727f`.
The former bake stores only interpolated RGB values; this loses the
original material identities, roughness, metallic and tangent-space
normal data. The wheels alone have three opaque source materials:

| Source material | Triangles | Base | Metallic | Roughness | Normal |
|---|---:|---|---:|---:|---|
| 3 aluminum | 23,616 | original linear factor | 1 (glTF default) | 0.27727 | none |
| 12 aluminum_black | 43,200 | original linear factor | 1 | 0.30 | none |
| 26 hub | 1,200 | native 256 px map | 1 | 0.40 | native 256 px map, scale 0.6 |

Author-supplied 3D material data is not a calibrated measurement of the
real rover on Mars. The existing illustrative opaque BRDF and scene
fill are reused; no new reflectance or light hypothesis is inserted.
The two plain aluminum materials retain their original geometric normals
exactly, avoiding even a neutral-map quantization bias. For the hub,
the existing shader reconstructs tangent space from UV derivatives.
All 1,200 hub UV triangles are nondegenerate in the actual bake.

Only the 68,016 wheel triangles in the ordinary rover color draw are
replaced. Position, normal, order, original body, shadow mesh and parked
pose/collision are unchanged. A separate four-layer (three materials
and probe) 256 px array per channel costs 4,194,288 bytes total, plus
the existing environment format and wheel vertex stream. No expansion
to the rest of the 47-material GLB, or its unsupported glass/clearcoat/
transmission extensions. The opt-in directory and derived assets must
remain local; do not redistribute them. See the original NASA source
and media guidance referenced in the Jezero pilot README.

## Local offline bake and gates

```powershell
python experiments/jezero-pilot/bake/bake-perseverance-wheel-textures.py $sourceGlb $freshPayloadDir
& $blender --background --factory-startup --threads 2 --python-exit-code 1 --python experiments/jezero-pilot/bake/bake-perseverance-wheel-geometry.py -- $sourceGlb $legacyWheels $freshPayloadDir
python experiments/jezero-pilot/bake/verify-perseverance-wheel-bake.py $sourceGlb $legacyWheels $freshPayloadDir
dotnet run --project experiments/walk-camera -c Release -- --wheel-pbr $originalRobotAssets $freshPayloadDir $terrainJson
dotnet run --project experiments/shader-check -c Release
```

The bake uses the existing Blender/Pillow/NumPy path without rendering
or downloads. The verifier independently parses the pinned GLB, verifies
payload SHA-256 and numeric samples across all nine mips, checks
positions/normals and counts, and catches source-channel, sRGB and
tangent normal scale mutants. CPU app witness checks the actual emitted
parked geometry and rejects re-hashed wrong vertex or non-flat ID.
Compiled shader tests check the existing vertex/push/descriptor ABI,
the Fresnel function and hub-only normal-map gate; actual texture
sampling and tangent derivatives still need Vulkan verification.

## Root-owned actual Vulkan A/B

```powershell
& ./experiments/wheel-pbr/Capture.ps1 -Executable $exe -Assets $originalRobotAssets -Payload $freshPayloadDir -ManifestSha $manifestSha -TerrainCache $tiles -WideView $wideView -NearView $nearView -Hud $localizedHud -Out $freshOutput -Views @('near','wide','absent')
python experiments/wheel-pbr/verify.py $freshOutput $freshPayloadDir
```

The four matched visible-rover passes are OFF, beauty, exact visible
material ID, and sampled material-value probe. 1× MSAA keeps ID pixels
unambiguous. The verifier requires zero differences outside visible
wheel IDs in all candidate/probe images, correct encoded roughness/
metal and constant base red (with one code tolerance), source hub base
range, all three source IDs actually observed, and absent-rover exact
equality. This still does not measure realism, temporal stability, or
capture-free GPU cost. Retain HOLD until those are evaluated; no public
assets or automatic promotion.

### Optional directional wheel reflections (illustrative, HOLD for GPU)
The wheel pipeline already bound the six-layer half-float Jezero environment, but its
beauty shader ignored it and used a generic sky/ground gradient. With an existing
wheel PBR payload, set `PLANETARY_ROVER_WHEEL_REFLECTION=1` **before launching** to
sample that environment using the reflected view direction and the source material's
roughness. Nothing changes on the six dielectric body materials. Direct sunlight,
shadow visibility, base color, roughness, hub normals and geometry are unchanged.
The baked sky/ground has no individual rocks, measured radiance, or mirrored rover.
This is a prefiltered lighting approximation, **not ray tracing or live hot reload**.

CPU check (no new dependencies) and matched Vulkan captures when the GPU is free:

```powershell
python experiments/wheel-pbr/check-reflection-probe.py "$originalRobotAssets/jezero-environment.rgba16"
& ./experiments/wheel-pbr/Capture.ps1 -ReflectionOnly -Executable $exe -Assets $originalRobotAssets -Payload $freshPayloadDir -ManifestSha $manifestSha -TerrainCache $tiles -WideView $wideView -NearView $nearView -Hud $localizedHud -Out $freshOutput
python experiments/wheel-pbr/verify.py $freshOutput $freshPayloadDir --reflection-only
```

Both A and B use the same NASA wheel payload. Compare near/wide with low/high Sun
and the rover-absent controls. Require no pixel changes outside the wheel IDs,
identical material-channel probes, and inspect near-camera glints before promotion.
