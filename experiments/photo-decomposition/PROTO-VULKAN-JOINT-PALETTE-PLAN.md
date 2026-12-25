# Vulkan joint spectral variation coupon — frozen before captures

Use actual Planetary Release terrain shader and executable from b3b2de7
runtime build, copied to a disposable artifact directory. Never edit the
worktree's application source or binary shaders. Make a fixed synthetic
terrain with 4x4 equal rounded mounds, camera and Sun unchanged. Use the
Maaz dark-natural-surface reference's median RGB broadband R* as constant
baseline, and first sixteen joint recipe samples for candidate mound colors.
These are illustrative RGB shader inputs only, not PBR albedo or CIE color.
Geometry, background color, lighting, shader expression and camera stay
identical; compare only color lookup. Use a separate diagnostic green mask
pass based on each mound's horizontal radius (conservative over actual
height predicate), identify connected components if supported, and compare
A/A and B/B exact image replay. Require 16 covered components, no changed
pixel outside conservative mask, candidate per-mound mean RGB diversity
strictly greater than baseline. Two masks/changes and measured image hashes.
This validates actual Vulkan color variation, not Mars visual realism;
no scene promotion or GPU timing. Use one GPU process at a time.
