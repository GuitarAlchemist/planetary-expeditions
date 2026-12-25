# Targeted Sol4 group closeup — PASS for this pose, overall HOLD

Frozen geometry-selected camera plan 6bb5cc0, same source tint code as
original diagnostic d5810c4. No change to tint strength, material, shader
mask threshold, geometry or lighting. Actual HiRISE height under eye and
target calculated from local tile with bilinear interpolation, camera
world-anchored; 1.2m above ground, aim at first slab group. Six actual
Vulkan captures. 30,078 rock mask pixels, 20,573 changed (68.40%), zero
outside mask; A/A and B/B exact PNG/pixel replays. Ground leak mutant
444,494 outside pixels, correctly detected. Mean absolute RGB on changed
pixels 1.243/255, max 5: deliberately subtle, not major realism gain.
All rock mesh logs identical. The original receiver pose's 1-LSB outside
mask remains a failure, so no global promotion. A future candidate needs
stable per-object identity and exact isolation across poses rather than
increasing this tint arbitrarily. Actual target render is a comparison of
photo-inspired modeled rocks, not observed Mars albedo.
Receipt SHA256 b7eca90016c4032c89cb3ada86470d378cf6ed30890ad0afa57a7abeeea56616. Board SHA256 72a7c6865e7d657a975db1902ce9145ed435cdc1a91c3ecc727971f501f79d24. Reproduce existing script with --targeted-view. Artifacts are local, no changes to primary renderer.
