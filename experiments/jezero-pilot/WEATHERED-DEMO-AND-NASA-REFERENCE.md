# Integrated Jezero visual demo and real-photo comparison

The opt-in Launch-Weathered-Jezero-Demo.ps1 uses the 992d1ac binary and
290d387 QA choice: nonradial caps, weathered shoulders, MSAA2.
It uses a fresh child process with explicit flags, not global settings.
The actual distant CTX relief (591731 cells), Jezero HiRISE and neighbor
tiles, procedural atmosphere, ice-cloud sheet and Sun disk are enabled.
The atmosphere, clouds, light and rocks are illustrative (not observed
weather or individual surveyed rocks). Flight uses the existing virtual
Ingenuity YAML recipe. No default mode or public repository change,
no claim the earlier temporal geometry gate passed.

Two successful Vulkan runs: stable 30-frame walk and 192-frame
flight (recipe landed; last manifest Mode Parked, 192 hashes verified).
Combined silent H.264 video 1280x720, 15fps, 222 frames, 14.8s.
30 walk frames are slowed to 15fps, 192 flight frames at recipe rate.
Decoded flight sample checked, mean RGB encode error 1.62 levels; video
is a visual demo, not input for metric gates. Video SHA256
367ae619b99946f535bc406fda2a97a51a881674094808df17a64524e7d596ee;
manifest 3a304764c901fdd7f563ce3518da75b9b0988caa0eba8973001b75f86d12a0cd.

## NASA visual audit (advisory, no matched photometry)

Actual photo sources:
- [Sol 4, PIA23727 Mastcam-Z panorama](https://www.jpl.nasa.gov/images/pia23727-perseverances-mastcam-z-first-high-resolution-panorama/)
  NASA/JPL-Caltech/ASU/MSSS.
- [Sol 1152, PIA26335 Neretva Vallis](https://science.nasa.gov/photojournal/perseverances-view-of-neretva-vallis-river-channel/)
  NASA/JPL-Caltech/ASU/MSSS; a different site, only an atmospheric/large-scale reference.
- [Sol 46, PIA24542 Perseverance and Ingenuity selfie](https://science.nasa.gov/photojournal/perseverances-selfie-with-ingenuity/)
  NASA/JPL-Caltech/MSSS, obtained from the official NASA display image:
  https://assets.science.nasa.gov/dynamicimage/assets/science/psd/photojournal/pia/pia24/pia24542/PIA24542.jpg?fit=clip&h=941&w=1280
  SHA256 26a3e9105f1c84e06d616868b101388ea55a90ecc38aafbd74e36d46a184f894.

The board uses local display JPEGs (Sol4 and Neretva) and the official
NASA selfie, with raw Vulkan captures. Crop boxes/hashes and sources
are in the comparison receipt, no colour transformations beyond
display resizing. Different pose, illumination, projection, image
processing, and location; not a per-pixel comparison or albedo estimate.

Findings, in priority order:
1. NASA Sol4 shows clustered stones, many more intermediate-size
   fragments and a visibly gritty substrate, plus local smooth drifts.
   Our scene is too sparse and repeatably smooth. Local weathered slab
   geometry improved, but the population, scale distribution and
   centimeter-to-meter terrain detail matter more than more cap tuning.
2. Real dark stones cast crisp, strongly contrasted shadows and have
   light/dark rock faces. Our broad shadows and rock tonal range are
   less convincing. Test local contact/visibility and material families
   with the existing IDs and oracle, rather than darkening everything.
3. Neretva's warm haze and textured layered slopes contrast with
   our smoother far terrain. Actual geological sites differ, so this
   is a cue about texture/atmosphere, not a geometry error score.
4. The Sol46 real selfie reveals bright white panels, metallic surfaces,
   dark joints, dust and tracks. Our robots read as mostly gray,
   with less material variation and broad soft shadows. Same subject,
   not the same viewing angle or exposure. Prioritize PBR and surface
   detail using verified NASA textures before arbitrary post-processing.

Board SHA256 f907dd25d19f492a4e540f7578a0fbd07a608f33bbc7d7180eef6e64749cecd7.
Receipt SHA256 16b995c315f2aa4c6f4dc8185e5dcd302460bc0d9d9bbcb8e5740e044114f284.
Artifacts: jezero-integrated-weathered-walk, jezero-integrated-weathered-flight,
jezero-integrated-nasa-comparison-v2. Reproduce board with
compare-integrated-nasa.py. Recommended next: derive site-conditioned
population/scale recipes from stereo geometry and independent photos,
then compare held-out ground regions and actual material/lighting.
