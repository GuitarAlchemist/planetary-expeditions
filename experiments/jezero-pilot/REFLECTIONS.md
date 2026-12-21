# Jezero: scene-aware Ingenuity reflections (local pilot)

The mode is opt-in: choose `PLANETARY_ROBOT_MATERIALS=scene-env` with the parked
`pair`, `material`, `material-ref`, or `shadow-pair` view. The older `env`
and material probe stay available unchanged. Flight views retain the existing
rendering: the textured aircraft is currently built at its parked pose and must
not be drawn over the separately updated moving aircraft.

The six existing HDR layers approximate rough reflections of bright sky above
and russet ground below. They are synthetic hemisphere radiance, not a mirror
of the nearby terrain or a NASA radiance measurement. The new mode dims them
with solar elevation and adds a broad warm tint on the sunward part of the sky.
The sun's sharp reflection still comes from the existing direct lighting.
Perseverance remains on the original vertex-color path; no new rover textures,
shadow algorithms, or cockpit controls are part of this pilot.

## Verify it locally

Use one fixed `material-ref` camera and the same asset cache and terrain data.
Compare `env` to `scene-env` at solar azimuth 85°, elevation 25° and -19°.
For the contact-shadow sanity check, capture the lit scene with and without
shadows, each with and without Ingenuity (set `PLANETARY_HELI_VISIBLE=0`).
`Compare-IngenuityReflections.py` compares the images labeled in the script,
checks that the rest of the frame stays identical across reflection modes and
isolates darkening caused by the craft. Pixels near the silhouette are evidence
of near-object shadowing, not numerical proof of individual feet touching ground.
