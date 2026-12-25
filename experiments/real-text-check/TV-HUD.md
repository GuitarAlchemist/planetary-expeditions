# Opt-in couch-readable Planetary HUD

Baseline `76607e7`, no changes to scene, shaders, camera controls, routes, or asset data. Intended for 4K framebuffer cast down to 1280×720. Enable only when desired:

```powershell
$env:PLANETARY_REAL_TEXT = '1'
$env:PLANETARY_TV_HUD = '1'
$env:PLANETARY_TEXT_LANG = 'en' # or fr
# launch the existing scene as usual
```

Two dark high-contrast plates at the bottom, 44 reference-pixel inset, 30px type (minimum 26px) on a 1280×720 reference canvas. RealText/FreeType vertices scale uniformly to 4K; no new shader, font package, or GPU pipe. The 5 Hz sample uses actual simulated camera position/direction and ground height, a planar range to the virtual Perseverance where known, and the existing telescope rangefinder when enabled. Distances are not spacecraft telemetry. The local orientation of the moons is explicitly a simulated frame. No current Mars solar time or sunset interval is fabricated; the present Sun lighting is user-controlled and not an astronomical clock.

Hide the TV overlay during wheel, quit dialog and location map, preserving those controls. If the real font is missing or the viewport is too narrow, retain ordinary overlays. The existing location badge remains clickable. Tiny wheel labels, full 3D route landmarks, actual trajectory speed/acceleration and a coherent astronomical clock are follow-on contracts, not features asserted here.

Entering a distinct moon scene adds an upper-center 50px **PHOBOS / DEIMOS** (French DÉIMOS) title for five seconds, with 30px “Mars view (illustrative)” / “Vue sur Mars (illustrative)” subtitle. This identifies the actual successful destination and its reset arrival viewpoint; it is not a statement about the live celestial direction or the current camera after turning. The lower-left uppercase destination label persists after expiry. Neither repeated updates nor menu open/close extend the title. No fabricated orbital or solar telemetry.

## Evidence

```
dotnet build src/PlanetaryExpeditions/PlanetaryExpeditions.csproj -c Release
dotnet run --project experiments/real-text-check/RealTextCheck.csproj -c Release
```

Checks: exact opt-in; representative heading/distance/height; unknown ground/vertical direction; minimum font size, contrast, safe insets and panel non-overlap in EN/FR across 4 worlds × 5 modes at 720p/4K; deterministic vertex replay and exact scaled vertex positions; no fabricated clock. Candidate remains **HOLD** for GPU and physical couch readability. Reopen with a fixed camera and approved single GPU slot, compare baseline and candidate OFF at equal 4K resolution/pose/Sun/seed/assets/timestep using exact PNG hashes. Candidate ON: use independently declared two-panel bounds and existing location badge to mask changed HUD, require unchanged world pixels elsewhere (except the stock HUD replaced by this opt-in), then capture same HLS 720p frame and verify actual TV reading with the owner. No GPU or TV command used for this CPU prototype.
