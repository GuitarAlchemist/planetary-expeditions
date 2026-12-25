# Sol4 rock spectral tint — first diagnostic HOLD

Frozen plan 33b3db7. Actual HiRISE terrain and existing Sol4 modeled
rock field (36 large pieces, 258 chips, 11,935 triangles plus 601 near
pebbles). Same mesh, source textures and sunlight. Relative, bounded
linear-luminance-preserving tint on the existing ROCK_LOOK branch with
30 world-anchored groups. No primary source changes. All A/A, B/B exact.

| View | Rock mask pixels | Changed | Outside rock | Mutant outside | Gate |
|---|---:|---:|---:|---:|---|
| Sol4 overview | 9,433 | 3,224 | 0 | 439,484 | PASS |
| prior receiver close pose | 2,281 | 1 | 1 | 739,591 | FAIL |

Overview mean absolute RGB residual on changed pixels .592/255, max 4;
subtle effect. Prior close pose aims at the shadow receiver instead of the
large target group. A single outside-mask pixel at (453,216) changed from
RGB(138,107,89) to (139,107,89); do not ignore. No promotion. Follow-up
will freeze a closer camera aimed at a larger group using fixed geometry
coordinates, not alter the tint or relax gates. The original close case
remains FAIL even if a different camera passes. Raster material/lighting
and texture are unchanged by intent, not a true albedo measurement.
First actual receipt SHA256 41ca70919a7d3063e55bf0ac7301e64a882e3f4db16f00c9c9ca0734188918b8. Full captures are under artifacts/mastcamz-sol4-spectral-tint.
