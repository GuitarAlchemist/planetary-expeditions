# Mars Expedition: Jezero

1. Check the DTM label, datum, longitude convention, footprint and no-data coverage against the NASA landing reference. Do not assume that a map center proves coverage.
2. Import a small terrain tile. Keep source coordinates and convert to a local east/north/up frame in metres, with a round-trip check and a test for swapped axes. If the anchor falls in a no-data cell, stop and choose a verified product.
3. Produce one repeatable preview with a clearly labeled landing marker and a ground-level camera. Compare the visible relief against orbital imagery. Keep measured terrain and mission locations separate from reconstructed rocks, dust and lighting.
4. Only then evaluate which interfaces from Brutal to reuse. Keep Brutal unchanged; no vendoring without reviewing licensing. Keep large inputs and generated meshes out of Git; retain product identifiers, source credits and reproducibility metadata.

A checked terrain tile and preview are the first milestone. A rover model, orbit-to-ground animation and additional missions come later.
