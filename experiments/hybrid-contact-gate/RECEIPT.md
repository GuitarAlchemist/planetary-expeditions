# Evening ray result

**The standalone Vulkan ray-query witness is written, compiles and passes its CPU checks. It has not been run on a GPU**, as the mandate requires, so no ray has been traced by Vulkan yet. Its first GPU run may still fail.

Base: `65b62f713e7b6a9a88d1e821b2eaf7d01fc706e7`, branch `proto/hybrid-ray-contact-20261223`. Nothing committed.

## GPU command, for root to run

From the worktree root, after the build below:

```
dotnet run --project experiments/hybrid-contact-gate/HybridContactGate.csproj -c Release --no-restore -- --gpu
```

- Pass: the last line is `GPU WITNESS PASS 6/6 rays` and the exit code is 0.
- Exit code 1: a ray differs from the CPU answer, or Vulkan raised an error. Exit code 3: no capable GPU, with the reason printed.
- Adding `--validate` requests `VK_LAYER_KHRONOS_validation`. I recommend one such run if the layer is installed; I did not check that it is. The program does not count validation messages: read the output, since a PASS can sit beside them.

## What it does

- It checks capabilities first (Vulkan 1.2, ray query, acceleration structure, buffer device address, compute queue, three extensions), then enables only what it uses.
- It builds its own BLAS (12 opaque triangles) and TLAS, dispatches a compute shader with one ray per invocation, and reads the results back. No window, swapchain or image.
- Results start as a marker value, so a dispatch that writes nothing fails.

| Ray | Sun | Query | Expected |
| --- | --- | --- | --- |
| 0.5 m from the box | 30° | 4 m | hit, t = 0.577 m |
| beside the box | 30° | 4 m | no hit |
| 8 m from the box | 5° | 4 m | no hit; raster value kept although the Sun **is** blocked |
| 8 m from the box | 5° | 12 m | hit, t = 8.031 m: the blocker the clipped query missed |
| 8 m from the box | 30° | 12 m | no hit |
| first ray, mask excluding the box | 30° | 4 m | no hit (control) |

## Changed files

All in `experiments/hybrid-contact-gate/`, except this report:

- new: `GpuWitness.cs` (Vulkan), `WitnessScene.cs` (scene, CPU answers, comparison), `contact-witness.comp`
- modified: `Program.cs` (CPU tests, `--gpu`), `HybridContactGate.csproj` (copies the shader), `README.md`
- new: `evening-ray-result.md`

`evening-ray-mandate.md` was already untracked. Nothing under `src/` changed, so default raster behavior is untouched.

## Commands run and results

| Command, from the worktree root | Result |
| --- | --- |
| `dotnet build experiments/hybrid-contact-gate/HybridContactGate.csproj -c Release --no-restore --no-incremental` | 0 warnings, 0 errors |
| `dotnet run --project experiments/hybrid-contact-gate/HybridContactGate.csproj -c Release --no-restore` | every check `PASS`, then `GPU WITNESS NOT RUN (needs --gpu)` |
| same, with `-- --bogus` | refused, exit code 2 |

The CPU checks cover:

- each ray's answer by two separate methods (triangles and slabs), bounded and unbounded;
- nine corrupted result sets and one short one, all refused by the comparison, including "clipped miss reported as full Sun";
- memory layouts of the rays, results and AS instance, and the structure types inside the geometry unions;
- the compiled witness shader's ray query and acceleration-structure binding.

Witness SPIR-V: 3408 bytes, SHA256 `22EE3D3D5EC741A01CB0F389D7F69D6501D88BB738D92A962FCCE5B7DD644D99`.

## Limitations

- Unverified until the GPU run: instance and device creation, the capability probe, AS builds, barriers, descriptors, dispatch and readback.
- The raster values are assumed inputs. No shadow map is involved, and "raster stands" is tested as arithmetic only.
- The witness uses its own compute shader. It does not exercise `contact-ray.frag`, its 1.5 m range or its distance fade.
- One box and six rays, none grazing an edge. This says nothing about rocks, terrain, self-intersection or penumbra.
- Contact only: it can darken, never brighten. This is neither a replacement for the shadow map nor a ray-traced scene.
- The application does not use any of this. The missing seam is in the README, "Runtime next step": device features in `VulkanRenderer.cs`, a caster range from `StageMesh`, and a receiver mask.
- The application's own build and ShaderCheck were not run, since no application file changed.
- No performance was measured or claimed, and no screenshot was made.

## Independent execution by Gaia

Actual RTX 5080 discrete Vulkan GPU, no window: CPU suite rerun exit 0 and
GPU witness exit 0, six of six rays. Ray 0 hit at 0.57735 m;
ray 3 hit at 8.03056 m. The intentionally clipped 5-degree/4 m query
returned no hit and retained raster visibility 0.25. Mask exclusion and
clear 30-degree witnesses retained raster visibility 0.8. No image, real
scene integration, or GPU timing yet. The optional validation run failed
at instance creation with VK_ERROR_LAYER_NOT_PRESENT; no layer was installed.
Logs evening-ray-cpu.log, evening-ray-gpu.log, evening-ray-gpu-validation.log
are local evidence. This is a real GPU query gate, not a production feature.

RAY-EVENING-DONE
