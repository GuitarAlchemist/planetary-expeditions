# Vulkan proof: synthetic spectrum tile coupon, HOLD

Run `python experiments/photo-decomposition/proto-vulkan-spectrum-coupon.py
--receipt <frozen Sol3 receipt> --exe <existing Release executable> --out
<new directory> --oblique`. This uses the existing .NET/BRUTAL Vulkan
app's terrain loader and standard shader, no source modification or shader
extension. S1 calibration recipe, frozen seed43. Export 256x256 float32
heights and local frame; magnify all coordinate axes uniformly x1000,
not vertical exaggeration, to make the small surface visible to a
normal walking-stage camera. Source ID is SYNTHETIC_COUPON_NOT_HIRISE.
No actual Mars location, texture, photometry or sub-resolution claim.

All PLANETARY_ environment overrides removed for the child process only.
Same camera, sun, resolution, no shadows, no foreground rocks enabled.
Two hidden sequential runs on actual discrete GPU with default renderer:
- spectral f32 SHA bbf949e47eca4d977119ee47b4b54815a99977f794e9b0e6ff4ab8e386348d2b;
  PNG SHA be3d07c8203471273f439b08d6e4ad65a88100cfa98adcb842666e4f030d0bf0
- single-band f32 SHA 6d0bee7a0bac972a3477610a74c6b36677ea7d2a2f1f4a29dd10e88ec83c8908;
  PNG SHA df8a3381420c4df74c10272b80ac0062ff06806c4ad7a24dd25425bb2ae63ac5

Both exit zero, one actual capture each, reload logged Applied(1), marker
not shown. Exact repeat of both images and receipt SHA
6fe002f38651e08f0b30b6239679a313652602e3fb27cadb85e4d300d471395e.
Board SHA a28e63f373458700fabcb54ad8c073a3a2c1cce8ad6983648f16c66046a94762.
The original terrain app renders its fixed diagnostic branding even for a
synthetic imported tile; the board crops the same lower region in both
captures to avoid falsely presenting it as HiRISE. Explicitly labeled
synthetic enlargement. Full native PNGs retained in artifacts.

Geometry looks more varied than single-band, still not Martian ground:
material, relief composition, rock silhouettes and shadows not validated.
No GPU performance measurement while Rattle builds. No live scene changes.
Independent Sol16 results remain mixed; HOLD, do not promote default.
