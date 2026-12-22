# PROTOTYPE: painted gravel outlines (MARS-MC-01)

Throwaway. **Question:** which outlines keep the painted gravel from reading as repeated five-pointed stars, with the same places, radii and density?

**Answer: variant 2** (4 to 7 sides, some elongation, slightly tilted tops). At 1 m a blind reader ranked it first in both views, variant 5 second and today's gravel last. From further away nobody can tell.

- `pwsh experiments/gravel-prototype/Run.ps1` measures the twelve variants on the CPU and scores them with DuckDB. No window, no GPU.
- `PLANETARY_GRAVEL_PROTOTYPE=1..12` shows one in the app. Unset, the shader source is unchanged.
- `score.sql` picks two finalists from invented training cells only. The scene's own cells are held out and reported afterwards.
- The stones are invented, not NASA measurements.

Left for a real version: overlapping stones form rings, the painted shadow ignores the outline, and the variant's settings should become plain constants.
