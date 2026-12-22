# PROTOTYPE: broken edges on the blocks near the eye (MARS-FRACTAL-LOD-01)

On top of MARS-ROCKLOOK-01. `PLANETARY_PEBBLE_LOD=1` replaces the nearest blocks of MARS-VOLUME-01 with finer meshes: level 1 breaks off their corners, levels 2 and 3 dent the edges with one and two octaves of `FractalSlabOutline`. It needs the relief pebbles, the `families` shapes and `PLANETARY_PEBBLE_BLOCKS=1`. Without the variable the image does not change.

The levels are made once, with fixed seeds, and uploaded behind the ordinary mesh. Each frame only picks which vertices to draw, for the picture and for the shadow map alike. A block gets a level from its width in pixels (14, 28, 60) within 12 m of the eye, and leaves it at 85% of that size. At most 40 blocks and 3000 more triangles are drawn per frame, in at most 81 draws per pass. Turning on the spot changes nothing.

A `StageMesh` holds the vertices and the ranges of their levels, never changes, and refuses ranges that cut a triangle or leave their part of the mesh. The levels in use belong to the uploaded copy, so a mesh loaded again starts from the ordinary stones.

`fixed1`, `fixed2` and `fixed3` hold all blocks at one level, for comparisons.

Limits: the levels switch at once, without a blend. The sizes were chosen for a window 720 pixels high. In a taller one more blocks ask for detail, so the budget runs out and some switch while larger. Only the blocks change: the other pebbles keep their straight edges. A blind reader saw the difference close up, hardly at a distance, and noted small spikes on a top edge and thin strips on a side. The shapes are invented, not measured rock.

`dotnet run --project experiments/walk-camera -c Release` checks the levels, their footprint and the budget.
