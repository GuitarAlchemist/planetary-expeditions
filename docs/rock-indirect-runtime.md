# Opt-in GPU rock LOD indirect draw

The existing CPU `PebbleLod` continues choosing levels exactly as before. The opt-in path builds a list of the **actual** selected coarse/fine rock vertex ranges and unconditional gaps, in the same order as the former direct draw list. The gaps contain the remaining terrain, ordinary geometry and labels; they cannot be culled. A conservative camera frustum tests only rock-world AABBs, with a fixed 5cm guard. No camera frustum is applied to the shadow pass, which retains the original direct draw calls. Wireframe, missing/incompatible LOD, an invalid view or unavailable capability falls back to direct draws.

The renderer already uses a nonindexed triangle-list vertex buffer, so the compute shader writes exact `VkDrawIndirectCommand` **16-byte** slots (`vertexCount`, `instanceCount`, `firstVertex`, `firstInstance`). Only instance count can be zero. No vertex or index data is replaced, copied or regenerated per frame; no mesh shaders, count compaction, occlusion culling or new physics. The device enables `multiDrawIndirect` only if requested and the selected graphics/present queue supports compute and the device supports the feature. The maximum number of commands is bounded by `maxDrawIndirectCount` and 4096. The existing scene material and graphics pipelines are reused. After the per-slot fence, the host fills a bounded mapped entry buffer; a compute dispatch writes the indirect buffer, followed by Compute Shader WRITE → Draw Indirect READ barrier. The first actual indirect draw consumes these commands in the ordinary color pass. Resources are owned and released per renderer, with fallbacks on optional resource/feature failure.

## Combined with native HDR and the graphics cache

HDR still moves screen labels to the native display pass. The culling plan
validates the original unmodified vertex ranges before label splitting so an
invalid label inside a rock range remains a refusal. Valid rock vertex ranges
are not changed by HDR. Culling is applied only in the world color pass
(before tone mapping/HUD); the independent shadow draw order is unchanged.
With the graphics pipeline cache enabled, both HDR graphics pipelines and the
ordinary world graphics pipelines use its original shared factory. The one
compute pipeline deliberately uses a null cache and is excluded from those
graphics-only timing counts. The OFF mode skips the optional compute queue
probe and creates no compute resources or new device feature.
## Qualify when the GPU is free

Use an ordinary Jezero hidden capture or live scene, not the separate regional/telescope/coupon modes. Select exactly the same assets, camera and environment for both captures, with shadows enabled. Example minimal ordinary terrain (fresh output folders):

```powershell
$exe = './src/PlanetaryExpeditions/bin/Release/net11.0/PlanetaryExpeditions.exe'
$scene = '<local scene JSON>'
$landing = '<local ignored jezero-landing.json>'
$env:PLANETARY_LOCAL_SOIL='1'
$env:PLANETARY_RELIEF_PEBBLES='1'
$env:PLANETARY_PEBBLE_BLOCKS='1'
$env:PLANETARY_PEBBLE_SHAPES='families'
$env:PLANETARY_PEBBLE_LOD='1'
$env:PLANETARY_ROCK_INDIRECT='0'
& $exe $scene --terrain $landing --hidden --seconds 2 --capture-dir artifacts/rock-indirect-off
$env:PLANETARY_ROCK_INDIRECT='verify'
& $exe $scene --terrain $landing --hidden --seconds 2 --capture-dir artifacts/rock-indirect-verify
```

`verify` marks every output slot with invalid values before dispatch, then compares **all four GPU-written command fields** against a CPU oracle after the slot fence (and before a capture is saved). `ROCK INDIRECT VERIFY PASS` / final receipt with nonzero verified frame and command counts is required; a zero-frame fallback is not a GPU pass. A failed comparison refuses the frame/capture. Compare the PNGs exactly, verify ordinary and textured-soil branches separately and, if available, repeat a moving view with LOD changes and resizing. `PLANETARY_ROCK_INDIRECT=1` uses device-local commands and no CPU readback; only this mode is appropriate for a later performance comparison. Source `0`/unset keeps the existing graphics path and enables no new device feature.

## Local GPU witness (prototype before public rebase)

On a GeForce RTX 5080, the integrated development prototype passed the fixed-view Jezero textured-soil OFF/`verify` comparison: the two PNGs were byte-identical (SHA-256 `9ba1105eb6baa41b632ab54306afc9ba1c9d96a15a3472bfc90814961d2fd9b7`), 13 frames and 3,042 commands verified exactly, with 182/234 visible slots in the final reported frame. No GPU timing or speedup was measured. The public rebase retains the same compute shader and indirect draw implementation, but that precise rebased tree has not been run on a GPU. This is a bounded, fixed-view witness rather than a general image equivalence proof.

## CPU/compile evidence

- App Release build succeeds with three preexisting Sol3 UTF-8 warnings; no new warning. Invalid environment value returns exit 2 before any window or capture directory.
- `dotnet run --project experiments/walk-camera -c Release -- --rock-indirect-check` creates a small synthetic elevation tile and runs the same app geometry/LOD checks. The canonical CI script includes this CPU-only control; no NASA data or GPU is needed.
- `dotnet run --project experiments/walk-camera -c Release -- --rock-indirect-check <landing.json>`: actual 129 procedural rock ranges, 128 changing views plus 3 fixed LOD levels, at most 235 slots. Every indirect range list coalesces to the exact original ordered direct list **before** culling. 13,320 rock slots discarded in CPU policy, 1,351,842 actual vertex references independently checked outside one common double-precision clip plane, zero false negatives. Gaps unconditional; capacity/level/camera refusal and label-in-rock negative controls.
- `dotnet run --project experiments/shader-check -c Release -- --rock-indirect-only`: shader SHA-256 `c60d19aab8901105d72fc990515cc47963de25719416e4c89ef0c193b526cab5`. SPIR-V checks 48-byte entries, 16-byte commands, push offsets, descriptor bindings, local size 64 and partial-group bounds. Wrong stride, workgroup, descriptor binding and missing guard mutants refused. Repeated compilation byte-identical; check also runs in ordinary shader-check suite.

The tests establish geometry/ABI and conservative visibility, not general appearance or GPU speed. Repeat the Vulkan witness on the exact public build and measure A/B per-frame timing before any default change. Procedural rock range culling is not a claim of NASA-measured stones. No private terrain, render captures or binary builds belong in Git.
