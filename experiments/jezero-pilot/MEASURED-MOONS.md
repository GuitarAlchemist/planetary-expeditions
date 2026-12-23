# Measured shapes of the Mars moons

The telescope pilot has no spherical proxy. `convert-moon-shapes.py` is a dependency-free (stdlib) offline converter that accepts only the two pinned original OBJ checksums, validates every triangle/index, closed two-manifold edges, consistent outward winding and normalized axes, and emits little-endian Float32 position triples and uint32 triangle triples. No SPICE or Blender dependency at runtime.

| Body | Source | Vertices | Triangles | Axial bounding dimensions | Volume-equivalent radius |
|---|---|---:|---:|---|---:|
| Phobos | PHOBOS_K275_DLR_V02.OBJ, Konrad Willner/DLR, Mars Express HRSC | 137439 | 274874 | 26.12 × 23.39 × 19.48 km | 11.108037 km |
| Deimos | DEIMOS_K005_THO_V02.OBJ, Peter Thomas from Viking Orbiter images, MKDSK by ESA SPICE Service | 2522 | 5040 | 15.89 × 12.72 × 11.06 km | 6.231588 km |

Sources: [NASA/JPL NAIF Mars Express directory](https://naif.jpl.nasa.gov/pub/naif/MEX/kernels/dsk/), [ESA archive mirror](https://spiftp.esac.esa.int/data/SPICE/MARS-EXPRESS/kernels/dsk/), [Willner et al. (2014)](https://naif.jpl.nasa.gov/pub/naif/generic_kernels/dsk/satellites/willner_etal_phobos.pdf), [NASA PDS small-body models](https://pds.nasa.gov/ds-view/pds/viewProfile.jsp?dsid=EAR-A-5-DDR-SHAPE-MODELS-V2.1). The 64-KiB companion .BDS headers identify the source frames as **IAU_PHOBOS** and **IAU_DEIMOS**, with matching triangle counts and kilometre coordinates. The Deimos V02 notes explicitly correct a 180-degree rotation and source longitude treatment; do not use a V01 mesh for observation orientation.

`measured-moon-shapes.json` records original/download and generated checksums, axis conventions, scales and file layout. The only mesh normalization is dividing by volume-equivalent radius; body origin/axes, all sampled concavities and triangle connectivity are retained. Phobos and Deimos have significantly different source density; do not add procedural craters as if mapped observations. The measured geometry is **not** the orientation at a particular observed time or calibrated surface color. To match an actual Jezero observation, rotate the IAU body frame with a stated epoch and ephemeris/orientation and project using the appropriate distance, and light direction in the same frame. Until that is validated any view orientation/absolute illumination remains illustrative.

The public archives are free to retrieve. The archive source and contributors are credited here; an explicit asset redistribution grant for each derived input was not established, so prefer an on-demand licensed-source downloader with hashes and keep fetched/derived assets out of Git pending review.

## Standing on them

F6 and F7 stand where the body's +X axis comes out of the measured shape, with east along +Y, north along +Z and up along +X. The place is chosen for illustration; nobody has landed there.

- **Measured:** the relief, out to the horizon. Its facets are about 120 m wide on Phobos and 500 m on Deimos, so Deimos looks like large flat planes. That is the data's own resolution.
- **Synthetic:** bumps of at most 0.26 m and the soft mottling, near the start only. They fade out between 96 and 128 m, where the bare facets take over. The gray color is assumed.
- **Collision:** the walk reads the same 1 m grid that is drawn. It stops 96 m from the start on each side, and wherever a corner has no data.
- **Gravity:** one mean value for each moon, GM over the mean radius squared, straight down. The real pull varies across bodies this uneven, and so does its direction.
- **Mars:** from this place it would really be almost overhead. It is drawn low in the north to be seen with the ground.

### Opt-in regolith

`-MoonRegolith` (`PLANETARY_MOON_REGOLITH=1`) adds made-up craters, grain and blocks near the start. Without it the ground is the same, byte for byte. **No crater or block here was observed**; only the difference in style follows the moons seen from orbit.

| | Phobos style | Deimos style |
|---|---|---|
| Craters | 110, 1.6 to 16 m wide, crisp, raised rims | 35, 2 to 20 m wide, half as deep, hardly any rim |
| Blocks | 460 at most, 0.18 to 1.5 m wide, angular | 90 at most, 0.15 to 0.8 m wide, more worn, sunk deeper |

- **Ground:** craters and grain are part of the height one walks on. Within 32 m the grid is 0.25 m, and the walk reads that finer grid. It carries exactly where the 1 m grid does, never over missing data.
- **Blocks:** drawn and casting shadows, within 60 m of the start, but not solid. One walks through them; none reaches the eye.
- **Not attempted:** Phobos's grooves. They are far wider than this square, so any drawn here would be made up at the wrong scale.
- **Budget:** at most 150,000 triangles more for each moon.

`-LowMoonSun` (`PLANETARY_MOON_LOW_SUN=1`) moves the Sun from azimuth 138, elevation 38 to azimuth 100, elevation 12, to judge relief by its shadows. Both directions are illustrative.

Checks: `dotnet run --project experiments/walk-camera` needs no files. With `-- --moons <shapes> <native patch>` it also compares the ground with a separate CPU projection of the same facets (`<moon>-near.csv` and `<moon>-macro.csv`). `Test-MoonGround.ps1` presses the real keys on a hidden window; it needs a GPU.

For a separate, stationary GPU measurement, set `PLANETARY_MOON_BENCH=1` and
`PLANETARY_GPU_TIMES=<new CSV path>` on the hidden Destinations replay. Each moon receives 240 fixed-camera
frames after its initial mesh load. The log identifies the 180 post-warmup frame IDs (`frame_begin`,
`frame_end_exclusive`) and the initial creation/upload elapsed time. Join the GPU CSV by frame ID, not line
position. This measures GPU work, not interactive FPS or movement stability; blocks remain cosmetic.
