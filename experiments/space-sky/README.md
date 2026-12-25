# Mars from the moons: a textured analytical disk and real star map

The prior visual from Phobos/Deimos used a sphere with 40×80 tessellation and
invented surface colors whenever no `PLANETARY_MARS_TEXTURE` was given (as
in the live launch receipt). Even with its pinned Viking texture present,
the sphere was shaded as ordinary ground with the moons' ambient/sky term
and shadow map. Its color was sampled only at vertices. The actual source
data already existed locally, so the fix does not require another download.

## Reversible options

- `PLANETARY_MARS_DISC=1` and `PLANETARY_MARS_TEXTURE=<existing pinned 1024x512.rgba>`:
  skip only the globe triangle suffix in the measured moon mesh, preserve the
  exact ground and camera, and draw a smooth analytical angular disk using a
  per-fragment texture. Calculate the visible near sphere intersection at the
  original illustrative center direction (22° up, north). Angular radius
  follows the mean orbital range, as before (~42.4° diameter from Phobos and
  ~16.6° from Deimos). The original visible longitude convention is unchanged;
  north is the local sky-up direction, **not** a claimed epoch / observed prime
  meridian. Sun uses the same scene light vector as ground; night hemisphere
  remains opaque dark, no constant ambient. A bounded small day-side limb
  scattering approximation is illustrative, not a quantitative Mars atmosphere.
  Per-pixel angular silhouette, smooth coverage, no invented polar cap;
  surface markings and any seasonal cap come from the source map only. The
  disk is not a shadow caster. Without the explicitly opted-in feature the old
  sphere stays exactly as it was. Missing or changed pinned data refuses the
  selected mode, rather than pretending to show the real image.
- `PLANETARY_SPACE_STARS=<existing pinned 4096x2048.rgb>`: on either airless
  moon, draw Deep Star Maps 2020 before the solar disk and before Mars, then
  the normal ground. The map's ICRF/J2000 plate-carrée RA rises to the left,
  north at top; there is no epoch-correct local rotation, ephemeris, exposure
  calibration or camera simulation. Display exposure (0.30 linear) is selected
  to remain subdued beside the planet and Sun. No synthetic/random stars.
  Absent path means old dark background. A provided invalid path/hash is an
  explicit error. This does not change the Jezero atmosphere or its sky.

Both source maps stay in the user's existing asset cache. Mars Image Texture:
[NASA/JPL-Caltech, Viking images processed by USGS](https://science.nasa.gov/3d-resources/mars/).
Pinned source JPEG SHA256 `12EC6BF02EBD42A246EDC778CB2CE8C595B4D9F0892BADF0BFFF8ABB2303C780`,
display texture `D3656989ABDA6827D3172EF5EAF3A6594898C0C1E3F18CF7A6C04444E5B2EA29`.
[Deep Star Maps 2020](https://svs.gsfc.nasa.gov/4851): NASA/GSFC SVS, visualization
Ernie Wright (USRA), Gaia DR2 ESA/Gaia/DPAC. Source EXR checksum from original
import receipt `69b841cd048c2ef35543eb1c5819b322530e78aa4b0cab97ec1de3ef56a4ddcd`,
previous verified display RGB `0CB9980F6F3F17BBE491C5045C56F01CB7DC2F6F1F867748FD3D8CD16407AE5B`.
Do not redistribute these data or imply NASA endorsement; credits/terms must
remain attached to the data and any public release must review rights.

The new path needs two full-screen triangles per active moon for each enabled
pass, one sampled sRGB image each, 2.8 MB for Mars and 44.7 MB for stars with
rectangular linear-light mips (base texels unchanged). Old packed robot and
terrain texture uploads use the same extent/mip/count as before. No new SDK
feature, dependency, network call, capture, GPU benchmark or restart required
for the CPU tests. GPU frame cost remains unmeasured.

## CPU/compile checks

```powershell
dotnet run --project experiments/shader-check -c Release
dotnet run --project experiments/walk-camera -c Release -- --space-sky-check <measured moon shapes folder> <mars rgba> <star rgb>
```

The latter run checks the real input caches, exact native ground prefix when
the old textured sphere is removed, camera and collision equality, 1000
independent ray/sphere residuals per moon, known angular diameters, level-zero
source preservation, linear-light mip energy (black+white -> sRGB 188), and
invalid-input refusal. See `THIRD_PARTY.md` for asset attribution.

Local receipt: 13 CPU checks and 211 shader checks passed; Release application
build succeeded with zero errors and three existing warnings. The measured
moon ground mesh prefix remained exactly equal: Phobos 219,368 -> 141,528
triangles and Deimos 211,035 -> 133,195 (77,840 globe triangles removed each).
The analytical ray/sphere residual was below 1.8e-7 of the normalized centre
distance across both 1,000-ray sweeps. The source hashes and all 1,024 sampled
star-map texels passed. The CPU-only source-map projection in local artifacts
is an algorithm witness without the actual Vulkan ground, and is not a
screenshot or NASA observation. The existing camera's initial elevation can
crop the very top of Mars on Phobos; the user can tilt up to see the full disk.

## Visual gate (parent only, once the live renderer is closed)

Use the existing integrated fixed moon panorama / F6, F7, F8 or mailbox
replay; keep all other flags and inputs identical. First use the viking cache
with both new flags off, then Mars disc only, then stars; verify both moons
and return Jezero byte-exact with the camera/GPU/clock held. Compare old and
new planet limb, surface marks, angular size (no forced minimum), proper
dark hemisphere and no stars through it; the measured ground horizon must
occlude both sky maps. Capture away from the planet also; star map should
follow the camera without moving with its translation. Inspect motion and
GPU timing before promoting. This CPU/compile patch is **not** a GPU proof or
a time-matched observation.
