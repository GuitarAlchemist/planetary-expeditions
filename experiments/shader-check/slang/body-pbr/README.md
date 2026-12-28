# Optional Slang Perseverance Body material coupon (research only)

Baseline [71c99e9](https://github.com/GuitarAlchemist/planetary-expeditions/tree/71c99e909db11be0bbab85086080ae379a1150c3). The coupon ports one existing `pilot/ingenuity.frag` specialization used by `VulkanRenderer.BodyMaterials`: the six opaque Perseverance Body layers, geometric normals, scene environment enabled, no detailed environment and no material/ID probe. Other Ingenuity, wheel, foil, metal, soil and probe shaders remain untouched. This is not an engine migration, a visual improvement, or a claim about material realism. There is no runtime selector or production code change.

## Reproduce without GPU

Prerequisites: Windows x64; .NET 11; Python 3 standard library; the already-generated `terrain-contract.glsl`/`.hlsli` from the existing project generator; and the exact pinned standalone Slang v2026.24.2, ShaderC and SPIRV-Tools binary paths. The script does not obtain or install these tools. Public source blob pins and toolchain SHA-256 checks refuse a different baseline. The generated contracts must match the tested Windows byte identities; if they differ, inspect the generator rather than weakening the check. An existing public checkout at the baseline suffices; no private assets required.

From repository root, set `$slangc`, `$shaderc`, `$spirvTools`, `$generated` to the existing exact tool paths and generated-contract directory, then:

```powershell
$experiment = 'experiments/shader-check/slang/body-pbr'
python "$experiment/compile.py" --repo . --slangc $slangc --shaderc $shaderc --spirv-tools $spirvTools --generated-contract-dir $generated --output "$experiment/out"
dotnet run --project "$experiment/BodyPbr.csproj" -c Release -- "$experiment/out"
dotnet run --project "$experiment/BodyPbr.csproj" -c Release -- "$experiment/out" mutant
```

The output directory must not already exist. `compile.py` compiles the exact source-derived GLSL and independent Slang stage, validates both with native SPIRV-Tools Vulkan 1.1, checks stage/input/output, flat qualifiers, matrix stride/push offsets and actual active image sample opcodes. The generated contract is reused rather than creating a second host ABI. ShaderC emits inactive descriptors for normal/environment; Slang omits them from this limited specialization. Active set0/binding0 shadow and set1/bindings0–1 color/data remain combined samplers. Slang uses `Depth=2` (unspecified) on color images vs GLSL `Depth=0`; [SPIR-V OpTypeImage specification](https://registry.khronos.org/SPIR-V/specs/unified1/SPIRV.html) defines comparison by sampling instruction. The verifier explicitly checks non-Dref implicit color samples and Dref implicit shadow sample, rather than ignoring type differences. It does not create a native Vulkan pipeline.

## Evidence at tested public baseline

- 1,536 deterministic finite shading-function inputs (including 24 explicit horizon, front/back, metallic fractions, and near-antiparallel orientation cases), actual compiled Slang function vs exact algebra extracted from public GLSL and independent double oracle. Exact antiparallel `v+l=0` is undefined in both sources and not claimed. Maximum absolute error `1.43835e-5`, maximum relative error `3.78701e-5`, cross-language difference `0`; tolerance abs `2e-5` or rel `1e-3`.
- Three separately compiled source mutants refused: omitted GGX roughness square (case 3 expected `0.078984489` vs actual `0.0818773`), wrong material binding, missing flat input qualifier.
- The bounded CPU SPIR-V interpreter is derived from the repository's `experiments/shader-check/SpirvMath.cs`, with finite-value call/Reflect/Phi support needed by this witness. Unsupported instructions fail rather than inventing GPU execution. The numeric fixture evaluates only the out-of-line PBR shading function, not the whole fragment/sampling/PCF wrapper.
- Compile and static host-ABI compatibility only. Native texture sampling, image format/sRGB/mip behavior, PCF, actual raster, image equivalence, timing and runtime admission remain NOT_MEASURED/HOLD. Before any opt-in, matched same-frame source body A/B, day/night fixed inputs, depth/coverage and per-pass latency are required; the default GLSL path stays unchanged.

No compiler binaries, generated SPIR-V, terrain data, textures, model assets, or host-specific paths belong in the source commit.
