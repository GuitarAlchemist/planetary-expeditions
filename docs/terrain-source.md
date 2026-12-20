# Which terrain covers the landing site

Checked on 2026-12-20 against the [NASA landing reference](https://psg.gsfc.nasa.gov/apps/mars/), 18.4447 N, 77.4508 E.

## The first candidate does not cover it

The PDS label inside `DTEEC_048842_1985_048908_1985_U01.IMG` gives planetocentric latitude, longitude positive east, and a western edge of 77.46147725 E. The landing reference is 0.0107 degrees further west: sample -603 of an image that starts at 1, or about 600 m outside. The product's map centre, 18.5 N 77.52 E, gave no hint of this.

## The Mars 2020 mosaic does

| | |
|---|---|
| Product | `JEZ_hirise_soc_006_DTM_MOLAtopography_DeltaGeoid_1m_Eqc_latTs0_lon0_blend40` |
| Source | [USGS Astrogeology](https://astrogeology.usgs.gov/search/map/mars_2020_terrain_relative_navigation_hirise_dtm_mosaic), DOI [10.5066/P9REJ9JN](https://doi.org/10.5066/P9REJ9JN). USGS asks users to cite the authors (Fergason et al., 2020). |
| Extent | 18.3068 to 18.6693 N, 77.2229 to 77.5840 E, 21400 x 21488 pixels |
| Coordinates | Planetocentric latitude, longitude positive east, sphere of radius 3396190 m |
| Projection | Equirectangular, true scale at the equator, 1 m pixels |
| Elevation | Metres, MOLA topography relative to the geoid |
| At the landing reference | Column 13506, row 13313, -2569.83 m |
| No-data pixels in the 512 x 512 tile | 0 |

One map pixel is 1 m north-south but only 0.9486 m east-west on the ground at this latitude, because the projection is true to scale at the equator. Treating pixels as square metres would stretch the terrain by 5 %.

## Axes

NASA publishes the [rover's positions with their elevations](https://mars.nasa.gov/mmgis-maps/M20/Layers/json/M20_waypoints.json). At 154 of them, spread over 770 m of relief, the mosaic's median difference is 0.03 m (95th percentile 4.0 m). Reading the mosaic upside down gives 76 m, and shifting it by 100 m gives 3 to 4 m. NASA's landing waypoint has -2569.91 m; the mosaic has -2569.90 m there.

This proves the coordinates are read correctly. It does not independently prove the elevations' accuracy: NASA may have taken them from this same mosaic.

`tools/TerrainImport` repeats the check on each import with 15 of these points, kept in `scenes/mars/jezero/control-points.json`.
