# Sand moved by wind (prototype)

**Synthetic and hypothetical.** The wind, sand and ground are invented. Nothing
is calibrated: not the wind, grain size, air density or threshold. This is not a
prediction for Mars, and it uses no NASA data.

It moves loose sand over a fixed bed with the Exner equation,

    (1 - porosity) * dh/dt = -div(q)

where `h` is the depth of loose sand and `q` the volume flux per unit width.

## Run

    go test -v ./...
    go run . -png ../../artifacts/MARS-WIND-01/heap.png

The picture shows depth before (top) and after (bottom).

## Flux law

On each cell face, with `un` the wind component across it:

    q     = K * max(0, |U|^2 - Threshold^2) * un * cover * slope
    cover = min(1, h / Cover)                       of the upwind cell
    slope = clamp(1 - SlopeGain * rise / run, 0, 2) along the flux

Sand moves less uphill and more downhill. It only moves with the wind: there is
no creep down a slope without wind and no shelter behind a crest.

## Time step

    dt * (|qx| + |qy|) / ((1 - porosity) * cell) * (1/Cover + 2*SlopeGain/cell) <= 1

`qx` and `qy` are the fluxes on flat, fully covered ground. `Step` refuses a
larger step. The limit assumes slope factor 1; downhill it reaches 2, so a thin
cell can be asked for more sand than it holds. Its outflow is then scaled down on
the faces, so the next cell receives exactly what was sent and mass is conserved.

## Reversed wind

`q(-u) = -q(u)` holds on flat, even sand. On uneven ground it does not: the sand
comes from the cell on the other side of the face, and uphill becomes downhill.
What must hold there is symmetry: mirrored ground with mirrored wind gives the
mirrored result. Both are tested.

## Limits

- Without shelter, a heap drifts and spreads. It does not form dunes, ripples or
  slip faces.
- The wind is the same everywhere and does not react to the ground.
- The upwind scheme blurs sharp edges.
- Open borders let sand out but never blow any in.
- Unknown (NaN) bed heights are refused, never read as zero.
- A film thinner than 1e-200 stays in place, to keep rounding from making a depth
  negative.
