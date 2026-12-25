# Full-scene integration candidate (CPU gate)

This is a launch contract, not a successful GPU result. Build the complete
application in Release. Keep the running application untouched until the GPU
owner has released it. Start only one renderer.

## Interactive candidate

Use a new owned copy of the previously accepted scene JSON with schema 2,
the exact same Sun and Marker, and `"RockToneGain":1`. Do not edit the live
scene file when preparing this candidate. Its neutral gain preserves the
previous rock-tone intention; pixel equivalence remains to be measured.
A local plan may carry the exact executable, argument array, environment
and original/copy hashes; such machine-specific paths do not go into Git.

The following environment is the intended maximum-quality **existing** Jezero
foreground configuration, with new renderer experiments disabled:

| Setting | Value |
|---|---|
| PLANETARY_ROBOT_ASSETS | original validated robot asset directory |
| PLANETARY_ROVER_WHEEL_PBR_DIR | validated wheel payload directory |
| PLANETARY_ROVER_BODY_PBR_DIR | validated body payload directory |
| PLANETARY_ROBOT_VIEW | drone |
| PLANETARY_ROBOT_MATERIALS | scene-env |
| PLANETARY_ROBOT_HUD | 1 |
| PLANETARY_LOCAL_SOIL | 1 |
| PLANETARY_SKY_STUDY | 1 |
| PLANETARY_ATMOSPHERE | 1 |
| PLANETARY_MARS_CLOUDS | 1 |
| PLANETARY_MARS_WEATHER_MOTION | 1 |
| PLANETARY_FOREGROUND_ROCKS | 1 |
| PLANETARY_ROCK_PATCH | sol4 |
| PLANETARY_RELIEF_PEBBLES | 1 |
| PLANETARY_PEBBLE_SHAPES | families |
| PLANETARY_REAL_TEXT | 1 |
| PLANETARY_TEXT_LANG | en |
| PLANETARY_SOLAR_DISC | 1 |
| PLANETARY_MSAA | 2 |
| PLANETARY_NATURAL_ROCK_FLANKS | 1 |
| PLANETARY_NATURAL_COBBLE_FACETS | 1 |
| PLANETARY_ROCK_LOOK | 1 |
| PLANETARY_FLIGHT_INSTANCED | 1 |
| PLANETARY_MARS_GLOBE_HUD | 1 |
| PLANETARY_FINE_SHADOW_MAP | 1 |
| PLANETARY_ROVER_WHEEL_REFLECTION | 0 |

Clear inherited PLANETARY_* variables in the new renderer's environment
before setting the table; do not set global or persistent environment variables.
An unset weather second allows normal scene time progression (pin it instead
for a controlled comparison). Argument array:

```text
<owned-neutral-scene.json> --terrain <jezero-landing.json>
--neighbor <jezero-landing-south.json> --distant <jezero-ctx-distant.json>
--view <accepted-foreground-rocks.view.json>
```

Window may be maximized. This is the current Jezero scenario, not a claim
that optional moons or calibration fixtures are available. Never start a
second renderer merely to test the plan.

## Independent opt-ins, not default promotion

- Wheel reflections: compare `PLANETARY_ROVER_WHEEL_REFLECTION=1` against 0
  with the same valid PBR payload and the wheel verifier. This is an
  approximate prefiltered environment, not ray tracing.
- Cinematic rails: `PLANETARY_DRONE_VIDEO_SHOTS=orbit-v1` only in a hidden
  scripted film with 15 or 30 FPS capture; not the interactive scene.
- Camera survey: `--sector-route` and `--sector` require the matched Sol 3
  inputs. Do not reuse the foreground-rocks --view for that route. The
  CPU receipt and candidate tone plans cannot certify Vulkan frames.
- Cast: the local plan and preview are separate experiments. No bridge
  is started and no external exposure is enabled.

The known dependency on old YamlDotNet remains confined to trusted bundled
recipes; an external recipe interface is not authorized by this integration.

The integrated rover prototype requires no separate environment flag in the
ordinary supported terrain: G enters driving and G/Escape returns to the
walk. Enter alone does not quit; Escape asks for confirmation while walking.
Stereo-sector traversal stays walking-only for the rover, since it has no
swept-volume contact over that millimetre-scale surface. The virtual drone
refreshes its rover exclusion center at takeoff. Offline lens ghost
processing remains film-only, disabled unless specified and withheld from
NASA comparison inputs.
