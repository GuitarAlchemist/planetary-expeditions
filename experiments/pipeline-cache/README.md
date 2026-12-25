# Persistent Vulkan pipeline cache — opt-in

The pinned Ahwoo.Brutal.Vulkan 2026.10.2 bindings already expose
CreatePipelineCache, GetPipelineCacheData_Count/Write and DestroyPipelineCache. No package
upgrade or optional Vulkan 1.4 extension is required. This uses the core Vulkan pipeline
cache, **not** VK_KHR_pipeline_binary or VK_EXT_graphics_pipeline_library, and does not
change shader compilation or rendering algorithms.

Set PLANETARY_PIPELINE_CACHE=1 for a normal Jezero or monocycle launch (not the regional
CLI, whose clean-process guard deliberately refuses inherited PLANETARY_* variables).
Off is default: no file, cache object or timer; shared Pipeline() passes a null cache as
before. On creates one VkPipelineCache after device selection, supplies it to all normal
renderer graphics pipeline creations, and destroys it before the logical device.
NearInputGpuWitness is an independent diagnostic and deliberately unchanged.

The local driver blob is saved only on clean renderer disposal, under
%LOCALAPPDATA%/PlanetaryExpeditions/vulkan-cache-v1/<vendor>-<device>-<driver>-<uuid>.bin.
Nothing in the repository; a file is at most 16 MiB plus 48-byte envelope. The envelope
checks magic, driver version, exact length and payload SHA256; the Vulkan header checks
version 1, header length 32, vendor/device and pipelineCacheUUID. These detect incidental
damage, not maliciously recomputed files. No importing or distributing cache blobs.
Malformed/truncated/oversized/mismatched data is ignored; failed cache creation retries
with empty data and then null cache. A same-directory temp and replacement preserve an
older valid blob until a new one is written; last writer wins. Driver-key changes may
leave old files (per-file bound, not aggregate quota); no automatic deletion of user data.
A crash may lose the latest cache work. Driver-internal cache behavior remains independent.

## CPU evidence

From repository root:
  dotnet run --project experiments/pipeline-cache -c Release

2,124 checks: roundtrip, identity/magic/length/header rejection, each single-byte
corruption and each prefix truncation, wrong header even with recomputed digest, opt-in,
atomic replacement, on-disk cap, and source lifecycle checks for HDR and cache integration; no Vulkan instance/device. Release app build
succeeds against pinned bindings.

## Prior isolated witness and acceptance still required

An earlier isolated RTX 5080 native Vulkan 1.4 cold/warm pair saved and seeded
30,088 bytes and captured identical PNG SHA-256. For three graphics pipeline
creations only, recorded create_ms fell from 5.30 to 0.68 ms. This is not a
benchmark, proof of cache hits or a claim of faster scene startup. It is not
a GPU measurement of this public integration tree. Repeat the acceptance
procedure below before generalizing.

Use identical scene, viewport, flags, capture path choices and same GPU driver in each run.
Set PLANETARY_PIPELINE_CACHE=1 and use a new test cache key by moving aside just the
existing matching cache file if present (keep a backup). Normal exit is required.

1. Cold run: log must show cold/bytes=0, first successful present, saved bytes.
2. Warm run: identical settings; log must show seeded/nonzero bytes. Repeat at least
   five pairs; preserve logs. Vulkan driver may legally ignore a seed; do not claim hits.
3. Corrupt a copy of the app cache envelope (one byte), replace the isolated test cache,
   run again: cold and successful capture. Restore backup afterward if applicable.
4. Compare pixel output of same fixed camera and exact shaders with cache disabled and
   enabled. Cache must not change pixels. Do not disable the driver's own cache globally.
5. Compare median and range of shaders_ms (ShaderC+layout, unaffected), scene_and_window_ms
   (CPU scene/file/window), renderer_ctor_ms, device_to_first_present_ms (includes cache
   loading and later setup), create_ms (sum of real vkCreateGraphicsPipelines calls),
   count of pipelines at first present, and final create_ms/count after clean shutdown.
   First present refers to the successful API call, not monitor scanout or frame latency.
   For visible loading/stutter also measure wall time to first visible frame externally.
   CPU data cannot prove a warm speedup or fix the loading bar.

The cache helps repeated pipeline compilation only. If timings point to terrain upload,
shader compilation, or per-frame buffering, diagnose that stage separately. Pipeline
binary and GPL would be a distinct design/extension negotiation experiment, after this
baseline is measured.
