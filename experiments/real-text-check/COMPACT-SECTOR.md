# Compact beauty-sector legend (opt-in)

Use `PLANETARY_COMPACT_SECTOR_HUD=1` with `--sector-beauty --sector-margin`.
It replaces the four large legacy warnings only in the beauty material view;
the diagnostic `--sector-provenance` and default paths retain every original
word and vertex. The compact version is a true Segoe UI text panel from the
existing FreeType path with antialiased glyph coverage, dark opaque lacquer
and a gold accent. It explicitly identifies illustrative placement, assumed
color, unknown/black unobserved areas, hypothetical margin/contact unknown
and the visual-only exterior whose contact is unchanged. At 1280×720 its
extent is (1002,624)–(1270,710), 2.5% of the frame. It also fits 540×200
above the lower edge and below the existing top robot HUD. A camera aimed
at the lower-right corner can still show terrain behind the opaque panel.

No new UI library, shader, descriptor, or texture. The existing per-fence
Mars HUD vertex upload is reused; capacity increases only if this option
is active before the first draw, and the compact mesh is cached by viewport.
The default globe allocation/calls are unchanged.

## Root GPU capture

Use the same complete scene launch in the prior Body PBR receipt, optionally
without the sector route for an inexpensive static check:

```powershell
$p='C:\PlanetaryLocalData\Planetary-CompactSectorHud-20261224'
$exe="$p\src\PlanetaryExpeditions\bin\Release\net11.0\PlanetaryExpeditions.exe"
$demo='C:\PlanetaryLocalData\Planetary-Jezero-Local-Demo'
$tiles='C:\PlanetaryLocalData\Planetary-Jezero-CTX-Distant-20261220\data\cache'
$sector=@('--sector','C:\PlanetaryLocalData\Planetary-RotorExposure-20261223\artifacts\sol3-lego-seed-garden-dense','C:\PlanetaryLocalData\Planetary-HybridRayContact-20261223\artifacts\sol3-near-reference','--sector-beauty','--sector-margin')
$cli=@("$demo\experiments\jezero-pilot\scenes\sol46-illustration.json",'--terrain',"$tiles\jezero-landing.json",'--neighbor',"$tiles\jezero-landing-south.json",'--distant',"$tiles\jezero-ctx-distant.json",'--seconds','2','--hidden')
# Keep the existing complete-scene flags, including fixed wheel/Body materials.
# All four launches must use the same deterministic fixed robot view.
$env:PLANETARY_ROBOT_VIEW='pair'
# Run sequentially after checking no Planetary process; use new output folders.
$env:PLANETARY_COMPACT_SECTOR_HUD='0'
& $exe @cli @sector --capture-dir "$p\artifacts\COMPACT-HUD\gaia-01\off"
$env:PLANETARY_COMPACT_SECTOR_HUD='1'
& $exe @cli @sector --capture-dir "$p\artifacts\COMPACT-HUD\gaia-01\on"
& $exe @cli @sector --sector-provenance --capture-dir "$p\artifacts\COMPACT-HUD\gaia-01\prov-on"
$env:PLANETARY_COMPACT_SECTOR_HUD='0'
& $exe @cli @sector --sector-provenance --capture-dir "$p\artifacts\COMPACT-HUD\gaia-01\prov-off"
```

Compare the deterministic **robot-00.png** fixed pair views: changes allowed only inside
the old real-font warning boxes (reported by RealTextCheck) or the compact
panel extent, and provenance OFF/ON must be pixel identical. Inspect
actual camera composition; the HUD must not make a false measurement claim
or obscure the rover in the chosen scene. Use the full route only after the
static check. Do not use the first live frame `01-applied.png`: the live
camera's ground settling depends on elapsed frame time, and actual captures
showed 1–3 mm differences in eye height. That original strict test failed
outside the HUD boxes and is retained as a RED witness, not tolerated by
widening the mask. The deterministic pair uses `RobotPilot.View(stage,"pair",0)`
and a new `WalkCamera` with no settling tick, at identical source, robot
placement, camera choice and Sun. The launch owner must confirm those
conditions; the verifier cross-checks the capture logs and single fixed robot
frame, but the logs are not an independently registered camera matrix.

`python experiments/real-text-check/verify-compact-sector.py artifacts/COMPACT-HUD/gaia-01 --fixed-pair`
checks actual 1280×720 captures at 1× MSAA with the CPU-measured rectangles
(old x27..832, y185..301; new x1002..1270, y624..710; one pixel tolerance).
