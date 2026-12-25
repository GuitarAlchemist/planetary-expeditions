# Neural material coupon v1 (experimental)

## Question
Can a tiny learned field run in the same Vulkan fragment pass that produces an ordinary procedural material? This is a narrow, deliberately synthetic precursor to neural materials: **not** a diffusion model, ComfyUI graph, downloaded model, NASA reconstruction, full PBR material or Tensor-core acceleration.

A bounded UV coupon maps local UV to linear base RGB and perceptual roughness (packed in RGBA32F for inspection, never composited as alpha). The ground gets the coupon; the moving occluder and uncovered pixels retain their exact previous diagnostic outputs. Material OFF evaluates the original analytic function; ON evaluates the trained field. Normal gameplay is unchanged.

## Reproduction (CPU only)

From repository root, with the existing pinned .NET / Ahwoo.Brutal.ShaderC packages:

    dotnet run --project experiments/temporal-contract -c Release --no-restore -- --neural-coupon

Offline retraining (explicitly rewrites the weights, so not a test prerequisite):

    dotnet run --project experiments/temporal-contract -c Release --no-restore -- --fit-neural-coupon

Architecture: 2 inputs, 24 fixed ReLU units, 4 linear outputs. 24 x 3 fixed hidden parameters, 25 x 4 fitted parameters. Fit = pivoted least squares with ridge 1e-6 on a 17 x 17 train lattice; no stochastic training or external runtime. Exact FP32 model weights in weights.csv, LF/UTF8; SHA256 DEBFF655D11D22570786118A52978BA4DCCACED71ECAFD56A8F40F346B2A8A93. The checker requires the frozen artifact SHA256, compares the refitted predictions against it (maximum difference 2e-5), reports exact refit bytes separately, then compares the actual inference against the independent double-precision analytic target at 1763 disjoint UV points. Cross-CPU/OS bitwise fitting identity is not claimed.

CPU receipt: 7052 channels, RMSE 0.004124, worst absolute error 0.016911 (normalized channel units). Zeroing the learned output layer raises RMSE to 0.416571 and is detected. Both fragments and the actual local-UV vertex shader compile using ShaderC. This is approximation, not greater visual quality than the target.

## Actual Vulkan proof (separate gate, one GPU slot, no timing yet)

    dotnet build src/PlanetaryExpeditions -c Release --no-restore -m:1
    src/PlanetaryExpeditions/bin/Release/net11.0/PlanetaryExpeditions.exe --neural-material-witness experiments/neural-material

Reuses the existing near-input offscreen diagnostic, no new Vulkan extension or production renderer path. Runs OFF and ON at 640 x 480, still, 1m pan, 1m mover and exact repeated mover. At sampled ground pixels, the independent pinhole oracle reconstructs local UV from depth and camera, then measures actual GPU RGB/roughness against both the analytic target and CPU model. Masks, motion and depths remain checked separately by the earlier temporal witness. Requires nonzero ground samples, all material channels finite and within [0,1], CPU agreement <=2e-5, ON target RMSE <=.018/max <=.075, OFF target RMSE and max <=2e-5. Repeated MRT bytes must match exactly.

Status: GPU NOT_MEASURED until the actual command exits zero. No performance, shader throughput, fidelity beyond this synthetic material, temporal stability on Jezero, actual DLAA/Streamline, FP16, cooperative vector or Tensor-core claims. The next meaningful step after GPU validation is a real material coupon from a versioned texture/PBR reference, comparison against conventional interpolation, and measured runtime cost on the same trajectory. Avoid a full renderer integration before that evidence.

## Actual Vulkan witness, RTX 5080 (2026-12-23 evening)

At d94c46c, the real offscreen CLI completed with status 0. OFF and ON
each produced four attachment readbacks for four poses; synthetic UV
coverage 1150/1150/1348/1348. OFF analytic RMSE ~0.000001; ON per-pose
RMSE 0.004521 / 0.004292 / 0.004197 / 0.004197, max <=0.016780.
CPU/GPU inference agreement max <=2.176e-6. Repeated attachments exactly
identical; near invariants passed. See artifacts/evening-neural-gpu.log.
This proves FP32 inference of a fitted synthetic material coupon on actual
Vulkan, not use of Tensor hardware, a real scene material, a generative
NASA texture, or frame cost. Performance NOT_MEASURED (Rattle build active).
