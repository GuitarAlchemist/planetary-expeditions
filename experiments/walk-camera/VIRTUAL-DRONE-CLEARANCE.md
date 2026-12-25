# Virtual Ingenuity overhead envelope
This is an illustrative simulation only, with no physical aircraft or control system.
The previous virtual 1.9 m horizontal exclusion was infinite vertically and
stopped W even when the camera/operator had climbed to 14 m. The production
virtual envelope uses the maximum norm of actual local rover mesh vertices
(2.29245 m on the NASA mesh), scaled maximum rotor radius (~0.65634 m) and
0.28 m margin. Its radius is therefore ~3.229 m (never below the former limit).
Roof clearance is at least 2.6 m above the sampled rover origin, raised when
actual local bounds require it. These conservative bounds include any model
attitude, not a precise swept mesh or validated physical flight rule.

The aircraft must be above this roof when crossing the footprint; it cannot
descend through it or request a landing above it. A rejected landing requires
moving outside the footprint before retrying. The scenic planner can plan an
outward escape from overhead but will not end there or enter a new footprint.
The existing terrain support, geofence and ceiling still constrain the virtual
trajectory. No route is allowed on unknown ground. HorizontalSpeedMps is the
actual X/Z displacement divided by the integrated (clamped) simulation dt,
not the nominal requested speed; parked actors report zero.

CPU checks:
- `--flight-pulse-evidence <terrain.json>`: low-altitude W blocked for 120/120 ticks;
  high reported pose moves 1.298 m in .75s, 2.671 m/s; local/remote landing refused
  overhead; descent stops at roof, then clear and park.
- `--drone-traverse-check <terrain.json> <assets>`: existing native route completes
  25.150 m, deterministic replay and original radius/support.
- `--robot-mailbox-check <artifact-folder> <terrain.json> <assets>`: real roof
  refusal, bounded escape, existing successful landing and original pulse tests.
