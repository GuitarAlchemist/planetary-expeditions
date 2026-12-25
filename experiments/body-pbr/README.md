# Source-based Perseverance main Body panel (HOLD)

This is the original node named `Body`, not all rover meshes. It uses
2,785 source triangles (2,745 textured) at original emitted vertex
offset 39,945 in the legacy body stream. Six **opaque dielectric**
materials from the same pinned NASA/JPL-Caltech
[Perseverance GLB](https://science.nasa.gov/3d-resources/mars-2020-perseverance-rover/)
are retained. All six have explicit metallic factor zero, including
`mars_2020_04_aluminum_r`. There are no source normal or
metallic-roughness maps for this object. Do not guess metallic shine,
normal detail, glass or other unsupported properties.

Five actual native 1024 px base maps plus constant painted white
are sampled per fragment, not collapsed to vertex colors. Complete
linear-light mip chains occupy 33,554,424 bytes. The MR and unused
neutral normal bindings use 120 bytes each (six two-pixel layers and
mips); the compiled Body shader does not read normalMap. The existing
opaque BRDF and illustrative live Sun fill are unchanged. No extra
illumination is invented. Source 3D material data is not laboratory
reflectance or calibrated photography.

Only the exact original Body color span changes. All other body
meshes, wheels and their own independent PBR toggle, Ingenuity, all
shadow draws, collision and original geometry remain intact.
The new Body toggle is `PLANETARY_ROVER_BODY_PBR_DIR=<local payload>`.
Raw GLB and all derived textures/geometry stay local; credit and original
media guidance remain documented in the Jezero pilot.

## Offline bake and verification

```powershell
python experiments/jezero-pilot/bake/bake-perseverance-body-textures.py $sourceGlb $freshBodyPayload
& $blender --background --factory-startup --threads 2 --python-exit-code 1 --python experiments/jezero-pilot/bake/bake-perseverance-body-geometry.py -- $sourceGlb $oldBodyF32 $freshBodyPayload
python experiments/jezero-pilot/bake/verify-perseverance-body-bake.py $sourceGlb $oldBodyF32 $freshBodyPayload
dotnet run --project experiments/walk-camera -c Release -- --body-pbr $originalRobotAssets $freshBodyPayload $terrainJson
dotnet run --project experiments/shader-check -c Release
```

Independent source verifier checks chosen GLB image IDs, decoded
linear/sRGB data and samples each mip; validates every small MR/normal
texel, actual source material triangle counts, and exact original
eight-thousand vertex position/normal/order span. Source mutants swap
atlas, misencode white, change default roughness, and invent metal.
CPU app witness uses the actual parked model and rejects rehashed
wrong span, vertex position and nonflat material layers. Compiled shader
checks retain source normal geometry, including a actual normal-map
contamination mutant; wheel and ordinary shader digests remain identical.

## Root-owned GPU scope

Reuse the existing wheel A/B runner and verifier with `-Target body`
and `--target body`, and a fresh output directory. Use
`experiments/body-pbr/near-view.json` or `opposite-view.json`
with `-NearView`. Optionally provide the already validated wheel payload and
its exact manifest SHA as `-FixedWheelPayload` and
`-FixedWheelManifestSha`; both Body OFF and ON then retain exactly
the same wheel rendering. Without those options, wheel rendering remains
OFF in every pass.

```powershell
& ./experiments/wheel-pbr/Capture.ps1 -Target body -Executable $exe -Assets $originalRobotAssets -Payload $freshBodyPayload -ManifestSha $bodyManifestSha -TerrainCache $tiles -WideView $wideView -NearView ./experiments/body-pbr/near-view.json -Hud $localizedHud -Out $freshOutput -Views @('near','absent') -Suns @('high','low')
python experiments/wheel-pbr/verify.py $freshOutput $freshBodyPayload --target body
```

The six exact ID codes bound visible Body pixels. All beauty/value/ID
pixels outside must be exact, values must report source channels, and
absent rover must match. Occluded source IDs are **not measured**; require
another view instead of declaring all six validated. This is not a
photorealism score, performance or temporal measure. Promotion remains
HOLD; no public payloads, no concurrent GPU runs.
