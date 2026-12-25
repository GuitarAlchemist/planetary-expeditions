# Portable beyond Mars: what the Lego DAG may reuse

Keep the same typed graph, evidence gates, seeds and deterministic recipe
machinery. Source adapters differ: a stereo raw pixel grid, an orbital
DTM/mesh, lidar, radar, or a spectral map are distinct observation kinds.
Each port carries target body, native frame/epoch, units, support geometry,
resolution/uncertainty, source digest and validity mask. Explicit transforms
are required for cross-acquisition/coordinate comparisons. No link across
bodies, and no extrapolation below source resolution claimed as measured.
Atmosphere, gravity, materials and local illumination are separate body
properties; absence of atmosphere differs from missing atmospheric data.
A radar backscatter product is NOT optical albedo; gas giant clouds are
volumetric, not solid height patches. Do not fit one Mars material to all.

## Actual source transfer, CPU only

`world-portability.py` reuses the local-plane geometric idea on the two
pinned original OBJ shape models already cached for Planetary (source
hashes from [measured-moons](../jezero-pilot/MEASURED-MOONS.md)). This is a
native-mesh adapter rather than a raster-grid adapter: native unique edges,
km -> m, 256 deterministic one-ring centers, no densification.

| Body / frame | Original triangles | Native edge p05 / median / p95 (m) | One-ring plane RMS p05 / median / p95 (m) |
|---|---:|---:|---:|
| Phobos / IAU_PHOBOS | 274874 | 84.61 / 118.53 / 177.81 | .522 / 1.680 / 5.466 |
| Deimos / IAU_DEIMOS | 5040 | 117.46 / 534.31 / 831.44 | 3.675 / 13.744 / 48.246 |

Not comparable roughness: both have radically different support, and
neither resolves astronaut-scale rocks or grains. The much finer Sol3
Mars geometry cannot be transferred as measured lunar material. Every
source remains separately tagged, all microrelief/material/world pose
NOT_MEASURED. Self-test plane/perturbation passed, actual receipt repeat
byte-identical SHA256 `113b04b36d5d5ceae337d56d84e77757fcccb80dedeeb37817fb4bcf4d4a5a69`.
No source assets copied into Git; no renderer or default changes.

Next body candidates from primary data archives: [LROC NAC stereo DTM](https://pds.lroc.asu.edu/data/LRO-L-LROC-5-RDR-V1.0/LROLRC_2001/DOCUMENT/ARCHSIS.PDF)
for Earth's Moon; [Phobos HRSC 100 m DEM](https://astrogeology.usgs.gov/search/map/phobos_mars_express_hrsc_dem_global_100m)
plus actual shapes above; [Mercury MESSENGER local stereo DTMs](https://astrogeology.usgs.gov/search/map/mercury_messenger_mdis_dtms_fassett_2016);
[Bennu OLA lidar maps and imagery](https://science.nasa.gov/svs/asteroid-bennu-3d-models/)
with independent normal-albedo products; [Venus radar elevation](https://fdp.astrogeology.usgs.gov/fdp/venus/),
optical comparison requires a distinct sensor adapter and atmospheric model.
These catalogue choices are not numerical validations beyond Phobos/Deimos.
I would use the Moon as next DTM adapter, not add planet-specific workflows.

## Executed same-graph multi-world adapter

`dotnet fsi lego-reconstruction.fsx --worlds <Sol3-near-receipt> <native-moons-receipt> <output>` now executes the same validated DAG three times.
Both source receipt hashes are bound before adapting them into a single
WorldGeometry port. Body, frame, source, support kind and units preserve
the observation meaning: Mars uses horizontal/vertical raw neighbor
medians, while mesh observations use the undirected native edge median
(repeated, not directional). The identical `world-recipe@1` generates
three distinct HOLD recipes; cross-world/frame/source merge is refused.
Material, gravity, atmosphere, illumination and below-native-scale detail
remain NOT_MEASURED. No renderer or synthesized terrain. Actual JSON
repeat SHA256 `2602b243b479c5a5b85833fea54112bebbe1461b617df79a0c61602b67d193b7`;
the old Sol3 recipe still matches `fa0e38951120c37e5323f7290f54b0ed0a37aff08a5ace6433a9420eb88a794a` byte-for-byte.
This proves geometry recipe portability, not surface fidelity on every
planet. The next adapter could use an LROC lunar DTM without changing
`world-recipe@1`.
