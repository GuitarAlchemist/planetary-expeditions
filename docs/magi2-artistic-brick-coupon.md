# MAGI-2 as an offline artistic reference for BRUTAL site bricks

**Status:** Experimental, successful image-to-video proof of concept on Pangboche and replicated on Gavarnie, with mixed artistic value. Not a native hybrid-rendering result; no production feature is enabled.

## Goal

Use a real BRUTAL render to explore plausible visual surface treatments, then independently implement and evaluate selected ideas in the procedural brick/material renderer. The authoritative mesh, camera, terrain height, collisions, robot physics and scientific provenance remain in BRUTAL. Synthetic video does not establish a geological fact or a physically valid scene. Keep the source render and generated reference separate.

## Experiment (2027-01-02)

The input was an existing 3840×2160 native Pangboche R04 raster capture (procedural triangle meshes and materials; no Gaussian splats). It is a renderer output, not a NASA photograph. Select a reproducible terrain coupon with the central rock mound: crop 1920×1056 at x=960, y=800, then Lanczos-scale to 640×352. Preserve the input hash and camera/render provenance in a private receipt. Example preprocessing:

```sh
ffmpeg -i pangboche-r04.png -vf "crop=1920:1056:960:800,scale=640:352:flags=lanczos" -frames:v 1 coupon.png
```

Run offline in ComfyUI 0.50.0 with the MAGI-2 plugin revision `e9ad29a064f9653784d7f49b0df6c2ae82d0c092`, MAGI-2 model revision `fe39e0a6d0e597fe7bbad452e1021af36359c092`, locally quantized `qtip_15_mix_sharded`, PyTorch 2.14.1+cu130. First-frame encoding requires official [Wan2.2 VAE](https://huggingface.co/Wan-AI/Wan2.2-TI2V-5B/blob/921dbaf3f1674a56f47e83fb80a34bac8a8f203e/Wan2.2_VAE.pth) (revision `921dbaf3f1674a56f47e83fb80a34bac8a8f203e`, SHA-256 `20eb789667fa5e60e7516bf509512f6cb61f01b0aa0695eadaea930c13892b36`). Verify the weights before loading; enforce weights-only deserialization and offline execution. No model weights or media are part of this repository.

The eight-node API graph was:

1. MAGI2LoadModel (RAM cache auto, effective 20 GB; VRAM cache 0; experts per batch 16; token chunk 512; prefetch/direct I/O enabled).
2. MAGI2W4A8TextEncode: prompt for fixed-crop documentary-style terrain, keep camera and rock placement, explore fine angular grains, shallow fissures, settled dust and contact shadows; no new objects, no music.
3. **LoadImage → MAGI2EmptyLatent.first_frame** (Wan VAE; 640×352, 2 s, 12.5 fps, batch 1).
4. MAGI2Sampler (Euler, `magi2_shifted`, seed 42, 8 steps, Exact, top-k 8, video shift 7, audio shift 3; Flash H8 option fell back to memory-efficient attention on Windows).
5. MAGI2Decode (video TurboVAED and audio decoder; decode tile 256).
6. CreateVideo from decoded images and FPS **without the audio port**, then SaveVideo H.264.

Reject unknown node inputs, invalid assets and resource shortfall before submitting exactly one prompt. Keep distinct source/output names. Archive workflow, model/version fingerprints, actual catalog, queue/history, log, resource samples, output hash and decoded frame count privately. Avoid concurrent GPU work. This run used a local RTX 5080 (16 GB), not a hosted model.

## Observed result

- One run succeeded: 25 H.264 frames, 640×352, 12.5 fps, 2 seconds, no audio stream; 1,967.838 s (~32 min 48 s).
- Maximum sampled system GPU memory used: 8,677 MiB; peak process working set ~26.06 GiB. About 751 GB physical G disk reads and 753 GB process read bytes (different counters, not both attributable to the SSD alone).
- First decoded frame versus the input coupon SSIM 0.979040 (YUV444; one frame only, not a geometry or temporal measurement).
- In frames 12 and 24, the terrain is visibly more granular, the mound shows fine fissures and the rocks have stronger local contrast. Rock layout is broadly recognizable, but some stones, silhouettes and shadows change. These examples are suggestive art references, not an accuracy benchmark, and are not ground truth.
- **No improvement to BRUTAL's native shader, splat renderer, frame rate or collision behavior was measured.** No MAGI output was used for training or fitting a model.

## Cross-site replication: Gavarnie (2027-01-02)

An existing native Earth Expeditions RTX summer-noon capture (1920×1080, IGN-derived terrain and illustrative foliage; **not a photograph**) was cropped 960×528 at x=960, y=0 and Lanczos-scaled to 640×352. The input differed from Pangboche, but the local model, seed 42, eight denoising steps, sampler, two-second duration and 12.5 fps were retained; the prompt requested limestone detail and stable terrain framing.

- The single offline run succeeded in 1,969.880 seconds, with 25 decoded H.264 video frames (640×352), no audio stream.
- Sampled system GPU peak 8,724 MiB; process working set peak 26.07 GiB. The physical disk read counter increased by approximately 751 GB and process read bytes by approximately 754 GB; these are different counters.
- The first-frame SSIM proxy against the source crop was 0.908857 (YUV444, not a geometry or temporal fidelity metric).
- Qualitative inspection of frames 0, 12 and 24: the cliff silhouette and framing remained broadly recognizable, but foliage brightened/changed and some fine rock detail softened. This is less persuasive than Pangboche as inspiration for rock microdetail, and does not establish a visual improvement. Preserve the native ground geometry and use independent real references.
- No native BRUTAL shader/splat changes, geometry, physics or performance were validated by this generative experiment. No output used for training, fitting or optimization targets; private provenance and raw artifacts retained separately.

## Proposed BRUTAL/IX/ComfyUI loop

A future read-only `planetary.brick.coupon.v1` contract should export a canonical brick manifest, content digests and actual camera/render witness, with optional GLB mesh/texture and normal/depth views only when genuinely exported. ComfyUI should consume verified reference images; no claim MAGI-2 directly accepts GLB or 3D coordinates. IX can orchestrate deterministic candidate parameter changes and compare fresh BRUTAL captures to immutable real references. Blood can verify graph structure independently, never authorize effects. Keep the same camera/exposure/light, reference and region mask. Record CPU/GPU cost; compare image detail and temporal stability, preserve terrain/collision semantics and require native RTX tests and independent review before any promotion. A/B/A comparison at the same camera pose and 60 FPS target are future acceptance goals, not this experiment's result.

Potential adjustments for human review: subscale color and normal variation in procedural soil, fine stone-edge crevices, contact occlusion, separate far/near LOD, and a visual-only splat layer anchored to measured/approved geometry. Don't blindly copy generated shadows into albedo. Compare with independently licensed NASA photography for Mars; for Gavarnie preserve IGN terrain geometry and use licensed photographic references appropriate to limestone, water and foliage.

## License and constraints

[MAGI-2 official model card](https://huggingface.co/sand-ai/MAGI-2) and [MAGI Model Community License](https://github.com/SandAI-org/MAGI-2#license): noncommercial research only under current terms; commercial use needs a separate license and using MAGI-2 outputs to train/fine-tune/distill other models requires written permission. Use generated references for **human artistic inspection only**. Do not train/fine-tune a renderer, neural model or fit Gaussian splats from these generated frames without the necessary permission. Use independently licensed, real reference assets for any such fitting. No generated media, weights, host paths or raw telemetry are published here.

Next: verify the bounded brick/material/splat contracts on native BRUTAL comparisons, with a sealed fixed-camera harness and independent review. The Gavarnie replication is complete; its visual value remains mixed.