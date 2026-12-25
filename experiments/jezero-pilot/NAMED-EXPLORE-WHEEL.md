# Named exploration wheel and real model portraits

No separate thumbnail renderer/pipeline or invented generic robot icons.
The CPU prepares 80x52 unlit orthographic portraits once at scene setup
from the already-loaded Perseverance body/wheel and Ingenuity body/leg/rotor
triangles. Phobos and Deimos use the exact same pinned, checked NAIF 401/402
shape payloads as the scene's measured moon renderer. The portraits depict
illustrative fixed views, not camera telemetry. The existing unlit overlay
consumes run-length quads for the miniature, before sector fill. No images
or derived asset payloads committed.

Wheel proper names: Ingenuity launches flight; Perseverance enters existing
rover driving mode (only when RoverDrive is available); Phobos and Deimos
retain their distinct destination actions. Scope is no longer a redundant
wheel sector. Up scroll still enters Scope directly from Jezero, downward
scroll above minimum zooms out, and a further down event at minimum goes
back through LeaveTelescope. A multi-notch event from above minimum
saturates at minimum without closing; only the next event closes and it
is not forwarded to wheel logic. Escape remains available.

RealText/Segoe UI renders the proper names, French translates only
Deimos to Déimos; the existing legacy block fallback remains functional
when an installed font cannot be used. No new font family or dependency.

## CPU checks (2026-12-24)
- explore-check: 140 PASS; exact four named sector selections,
  unavailable Rover absent, redundant Scope absent, reverse wheel boundaries.
- real-text-check with private robot and moon asset caches: 87 PASS; four distinctly rasterized
  silhouettes (537 Ingenuity, 1188 Perseverance, 2469 Phobos, 2305 Deimos
  covered samples), exact repeated model/overlay rendering and bounded
  screen geometry at 1280x720, 540x320, 600x800.
- CPU preview: artifacts/wheel/cpu-wheel.png, SHA256
  a917bfc20b0ab42225c88dbbe98b7f693f7b0eba70b1e94d9795042cc46db7c4.
  Repeated preview byte-identical. This is CPU-rasterized screen geometry, **not a Vulkan capture**.
- Application build succeeds with existing warnings only.

To reproduce the CPU preview:
    dotnet run --project experiments/real-text-check -c Release -- <private robot asset cache> <private measured moon cache> artifacts/wheel/cpu-wheel.png

Runtime presentation in the interactive Vulkan scene remains unmeasured. The tested labels are visual, not a native UI accessibility tree.
