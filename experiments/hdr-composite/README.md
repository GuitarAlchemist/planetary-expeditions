# Native HDR scene composite (opt-in prototype)

Inspired by the scene-referred HDR/composite design of the local BRUTAL
Colossus experiment, written against the existing Planetary Vulkan renderer
rather than copying Colossus code or assets. No new package or DLL.

Enable with:

    PLANETARY_HDR_COMPOSITE=1
    PLANETARY_MSAA=off

Ordinary Jezero/cockpit use their existing launch/capture commands with those
two environment values. Regional launch/check has an explicit paired flag
`--regional-hdr 1` instead, retaining the clean-environment guard. Unset,
0 or off uses the original swapchain color pass. HDR refuses MSAA2 rather than
silently changing sample count; diagnostic/provenance shader probes are also
refused. Hardware must support the actual RGBA16F color-attachment + sampled
image combination and color-attachment blending. Native pixel allocation is capped at 3840x2160 pixels total.

## What is actual, and what is not

- Two private scene targets, one per frame fence slot: R16G16B16A16_SFLOAT
  color with COLOR_ATTACHMENT and SAMPLED usage, and its own D32 depth.
  Existing sky, distant/near meshes, actors and atmosphere use that scene pass.
- The scene stores the unclamped float color and transitions to shader read,
  with explicit color-write to fragment-read dependency. No mipchain yet:
  the full-screen native composite uses a bounded symmetric 12-tap highlight
  bloom above scene-linear 1.0, intensity 0.10, using nearest texel sampling.
- ACES-like compact filmic fit (fixed illustrative exposure, not a full ACES
  color workflow or physically calibrated photometry). Native sRGB swapchain
  performs the only display encoding. This is NOT HDR-monitor/PQ output.
- Native-resolution LDR HUD after tone map: existing screen overlay, cockpit,
  alpha veil, TV backplate and telescope are drawn in the final pass. Primary
  mesh screen-space labels are moved unchanged into that pass; their old
  triples become degenerate without moving any world/LOD/painted range.
- One existing pipeline factory, no RT/DLSS/temporal changes or changes to
  terrain elevation/collision. Off mode retains original attachment format,
  MSAA selection, pipelines and HUD path, no HDR allocation or shader compile.

## Evidence and next gate

CPU tests in msaa-check validate opt-in/refusal, native size cap, exact float
attachment/transition, label split/range preservation and source draw order.
Shader-check validates compiled shader interface, 12 ACES levels against a
double-precision oracle, highlight-only bloom and a threshold mutant.
Both shader modules compile before any GLFW initialization in the normal path.
The explicit regional check verifies the same shaders without Vulkan.

An earlier isolated RTX 5080 fixed-camera OFF/ON run recorded 32,785 unchanged
HUD pixels using Vulkan 1.4. That is evidence for the earlier local candidate,
not a GPU run of this public integration tree. Before promoting a new visual
default, inspect sunlight/
metal highlights and robot/cockpit screens, verify resize and clean exit,
and compare GPU p50/p95. The prototype should be held if the glow is too
broad or the fixed ACES fit makes Jezero contrast less faithful. No claim
of frame-rate, temporal stability, or visual improvement without that test.
