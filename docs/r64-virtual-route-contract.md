# R6.4 virtual route profile contract (source-only foundation)

This change extracts the immutable route-profile source from the isolated R6.4 work into the public repository. It does **not** install the R6.4 model, pilot, cockpit, native terrain, fleet routing, or any historical evidence. Nothing reads these settings in the public runtime yet; the current prototype Monocycle is unchanged.

| Setting | Accepted values | Default |
|---|---|---|
| `PLANETARY_MONOWHEEL_R64_VIRTUAL_ROUTE` | `park2`, `south10` | `park2` |
| `PLANETARY_MONOWHEEL_R64_SOUTH10_AUTO_SPEED` | `1`, `2` | `1` |

The profile numbers are local virtual scene coordinates, not geographical coordinates or physical clearance guarantees. The `park2` profile identifies a 2 m reservation; `south10` identifies a candidate 10 m reservation. Parsing `2` is only a request for the future exact local South10 automatic route; it does not authorize manual or remote speed, move an actor, or prove route admission. A future owner must separately bind exact asset, native terrain, full swept fleet reservation, accepted pose, focus/interlock state, and tested terminal stop. Any unknown value or typed profile is refused. No physics or real vehicle performance claim is made.

## Verification

The existing `experiments/explore-check` project compiles the same source file and runs synthetic/profile parser tests as part of the established CPU CI entry point. No GPU, terrain download, local file library, network or external data is needed. Native integration and visual proof remain **NOT MEASURED** on public main.
