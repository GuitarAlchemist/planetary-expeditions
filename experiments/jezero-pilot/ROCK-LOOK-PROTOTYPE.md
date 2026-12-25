# PROTOTYPE: rock material for the stones that have a mesh (MARS-ROCKLOOK-01)

On top of MARS-VOLUME-01. `PLANETARY_ROCK_LOOK=1` gives those stones, and nothing else, warm greys, beiges and browns, roughness at three sizes and broken faces at two, anchored in world metres. `mask` paints them magenta, to check that no other pixel changes. Mesh and places do not change.

A scene file with `"Schema": 2` can set `RockToneGain` (0.5 to 1.5, 1 by default) while the app runs. It multiplies the stones' linear colour before their dust film, so the dust, the ground, the painted gravel and the masks keep their tone. It does nothing unless `PLANETARY_ROCK_LOOK=1`. The gain is an adjustment by eye, not a measurement.

The colours start from medians of sunlit rock in NASA image PIA23727 (sol 4), which is processed for display. The material is invented: neither its texture nor its colours are measurements of rock.

A blind reader preferred it to the plain stones in every view, but still found the plain stones' colours a better match for this ground, which is redder than the one in the photograph. The flat painted gravel keeps its old colours.
