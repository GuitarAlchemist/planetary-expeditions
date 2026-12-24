# Relief sizes in mm (diagnostic)

Measures how wide, long and high ground relief is on a height grid, using
measured heights only. CPU, Go standard library.

    go -C experiments/relief-morphology test -v ./...
    go -C experiments/relief-morphology run . -mask <mask.bin> -out <worktree>/artifacts/<folder>/sol3.json

Give full paths: `-C` changes the folder. Results from the Sol 3 file come from
NASA data: keep them in the ignored `artifacts/`. What that file is:
[sol3-coupon](../sol3-coupon/README.md).

## How

- **Opening**: lowest height in a flat square, then highest of those. It removes
  what is narrower than the square and leaves an even slope alone.
- **Standing up** is height minus opening. **Hollow** is closing minus height,
  worked out as the same thing on the ground turned upside down.
- **Shape**: joined places at least 3 mm above the opening. Its width is the
  narrowest side of a box turned around it. Under 2 times as long as wide is
  `compact`, 3 times or more is `long` (a ridge or trough), else `between`.
  These limits, and the least width of 3 cells, are chosen, not measured.

## Measured, UNKNOWN, made up

Made-up heights are dropped on reading. Two passes of radius r look 2r away, so a
result is UNKNOWN if any height within 2r is not measured or is off the grid. A
shape that touches an UNKNOWN place is `cut`: its size is only a lower bound, so
it is counted but left out of the sizes.

- `coverage`: known results as a share of measured heights.
- `certain`: share of results that no missing height could change. It is always
  at least the coverage. It is shown only to say how strict the 2r rule is: the
  places it adds depend on the heights, which would bias averages.
- `same-places`: the mean over places known at every size, the only mean that
  can be compared from one size to the next.

## Limits

- **Whole shapes lean small.** A wide shape is more likely to be cut, and
  the hidden backs of rocks are missing. Read the sizes with the `cut` count
  and the coverage. They are not a size distribution of the ground.
- The box overstates the width of a bent ridge. Touching rocks count as one.
- A width is good to about 2 cells and a height to 1 mm on the test scenes, which
  have no noise. The error of the real stereo heights is not included.
- The Sol 3 file is one patch seen from one place. It says nothing about Mars in
  general, minerals or materials.
