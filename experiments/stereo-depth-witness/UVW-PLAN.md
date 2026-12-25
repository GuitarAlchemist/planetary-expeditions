# Independent NASA UVW normal brick plan

Exact left-eye JPL UVW product same capture, `...000uvw...j::2.0`,
registry MD5 and SHA256 verified. Before reading sample values, verify
raw-grid image, same camera/frame/source pair, dimensions, band order,
missing zero triples and finite vectors. Count unit lengths at tolerance
1e-3 and report deviations. Use only raw-grid overlap with XYR projected
support and all four adjacent geometry points for symmetric centered
horizontal/vertical tangents; no interpolated or hole-filled points. Unit
cross product oriented toward camera (visible side convention); compare
angle to the published unit vector without flipping that vector. Report
angles median/p95 and fraction within 5 and 15 degrees (descriptive, not
promotion gates), missing/degenerate counts. These are different numerical
normal estimators based on the same geometry/exposures, not independent
surface measurements. A normal is not material roughness. Produce a
reference-only display decoded from NASA data, no candidate verdict.
