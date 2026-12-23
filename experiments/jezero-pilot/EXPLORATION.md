# Jezero exploration wheel

With the existing robot pilot running (see [README](README.md)), hold **Tab**,
point towards a card and release to select. A tap with no selection holds the
wheel open; click a card direction to select, or use **Escape** or a second
Tab tap to cancel. The center is neutral. Walking input pauses while the wheel
is open. Available actions depend on the scene and installed pilot assets.

- **Walk** restores the original walking pose.
- **Orbit** circles the stationary Perseverance, while **Sweep** takes a low
  side-to-side shot facing it. Escape returns to the exact previous eye and
  aim without closing the app. The render settings are not changed.
- **Scope**, **Phobos**, **Deimos**, and **Drone** dispatch to the existing
  scene actions. Direct **O**, **F6–F8**, and **F** remain available.
- The menu does not open inside the telescope, on a moon, or during virtual
  flight. It is a desktop keyboard/mouse prototype, not a touch menu.
- **Space** hops 0.1 m straight up while walking, at Jezero and on the moons.
  Only the time changes with gravity: 0.46 s on Mars (3.73 m/s²), 11.8 s on
  Phobos (0.005773) and 17.9 s on Deimos (0.002503). There is no steering in
  the air. In flight, Space still makes Ingenuity climb. The wheel, the
  telescope and the drone wait until the hop has landed.

Cinematic paths use the same measured ground lookup as walking. Missing
terrain cancels the shot. The four line samples help with local clearance;
they do not prove continuous collision avoidance, foreground rock occlusion,
or photo registration.

## Replay

CPU: `dotnet run --project experiments/explore-check`.

GPU: set `PLANETARY_EXPLORE_SMOKE=1`, run the existing robot pilot scene with
`--hidden --capture-dir <directory>`, and compare `explore-0-walk.png` and
`explore-4-restored.png`. The smoke also records the wheel, orbit and sweep.
It calls the same selection handlers and draws actual Vulkan frames; it does
not simulate native input events. The menu uses the existing screen-space
labels and adds no assets, shader code, or dependency.

Interaction reference: Observatory's Godot `curio_wheel.gd` at
`claude/observatory-rtx-0.3.2`. This is a fresh implementation; time slowdown
and world objects were not carried over.
