# Sol4 mesh-rock spectral tint diagnostic (frozen)

Use existing real Jezero HiRISE terrain, Sol4 photo-inspired procedural
rock meshes (not surveyed individual rocks), stock RockLook texture,
roughness and lighting. Copy only runtime files into disposable output.
No default renderer changes; candidate modifies existing rock-look RGB
before shading, with world-anchored smooth groups around the 30 larger
placement centers read from the exact ClusteredRocks source. Assign first
30 deterministic joint Maaz dark-rock samples to centers using fixed order.
Use relative sample/median factor square root, clamp [0.85,1.15] per channel,
fade smoothly to unity at group radius (1.25x half diagonal). Normalize
linear luminance per fragment. This preserves the existing roughness,
texture, luminance and light, and does not infer new albedo. Group labels
are approximate zones, not physical rock identity or geological map.
Two fixed cameras (existing Sol4 foreground and close ray receiver view),
identical assets, terrain, Sun, flags, shader geometry/lighting. Run A/B/A/B
and original ROCK_MASK (magenta) for each pose, no atmosphere so mask exact.
Require nonzero A/B color change, exact repeats and zero changes outside
rock mask. Negative deliberate global ground-color mutation must be seen
outside mask. Report total changed pixels, changed rock coverage and RGB
residuals, visual board from real Vulkan captures. No semantic material,
performance, motion, or scene promotion claim from this diagnostic.
