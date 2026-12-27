# Optional 2× multisampling

`PLANETARY_MSAA=2` or `Launch-JezeroPilot.ps1 -Msaa 2`. Unset, empty, `off`, or `1` keep the previous one-sample render. Invalid values and unsupported color/depth sample capabilities fail explicitly. The window pass resolves its multisampled color into the same swapchain capture; the shadow map stays single-sampled. No shader variants, new package, or NVIDIA-specific layer are required. The extra color and depth attachments live with the swapchain. The two frame slots share these attachments on one queue; the multisampled pass dependency orders prior color/depth writes before reuse. Approximate extra memory is 12 bytes/pixel (11 MiB at 720p, 42 MiB at 1440p), before alignment.

## Reproduce

```powershell
dotnet run --project experiments/msaa-check -c Release  # CPU checks, no GPU
# Use two distinct built application DLL hashes and a new output folder. One GPU owner.
dotnet run --project experiments/msaa-check -c Release -- ab --baseline <old-exe> --app <new-exe> --assets <robot-cache> --terrain <terrain-cache> --out <new-directory> --sizes 1280x720 --factor 2 --seconds 9
# The same fixed 30-frame capture at 1440p OFF can serve as a 2x reference for a 720p walk without another GPU run.
dotnet run --project experiments/msaa-check -c Release -- score <720p-off> <720p-on> <1440p-off> <new-edges.csv>
```

`--plan` prints the intended runs; `--pictures-only` explicitly omits timing. Unknown commands are refused, not silently treated as CPU checks. The offline score requires three separate folders and byte-identical camera/light pose logs, matching dimensions and nonempty independently selected edge pixels. PNG decoding validates CRC and completeness. The score compares spatial RMS error in display levels to the larger view averaged in linear light; the reference itself selects edge pixels. It does not measure temporal shimmer or distinguish all geometry edges from painted texture edges (shader derivatives differ with size). Times are fixed-scene keyed GPU pass durations (not the 30-frame moving capture), with the first 120 frames omitted; invalid/gapped, all-zero or inconsistent sum rows are refused. Size is confirmed in the separate image capture under the same requested setup, not every timing frame. Base and candidate DLL hashes are recorded, not inferred from names.

## Shared display depth dependency (2026-12-26)

The single-sample display framebuffers reuse one depth image across frame slots. The external subpass dependency now orders earlier color/depth writes before later depth reads/writes in both 1x and 2x modes. Attachment descriptions and selection are unchanged. See the [Khronos synchronization examples](https://docs.vulkan.org/guide/latest/synchronization_examples.html), depth attachment reuse.

CPU verification on the exact public main baseline `71c99e9`: build the application in Release, then run `dotnet run --project experiments/msaa-check -c Release`. The corrected dependency's literal mask and 1x/2x equivalence passed, together with the remaining checks (89 PASS lines, exit 0). The earlier empty source-access dependency fails the new structural oracle. An independent source review found no blocking issue. Actual RTX validation, paired fixed-camera temporal captures, and whether this fixes any reported artifacts are **NOT_MEASURED**; no visual or performance improvement is claimed.
## Actual RTX 5080 evidence, 2026-12-23

- 720p and 1440p: 30/30 frames each identical between the previous build and new OFF, all three camera/light receipts equal; every still group is bit-identical. Original factor-3 reference was desktop-clamped (3840×2130 and 7680×2130) and thus NOT_MEASURED, not a smaller false pass.
- Reusing the actual 1440p OFF capture (exact same pose/light log) as the valid 2× reference for 720p: mean spatial edge RMS 20.815 → 9.378 display levels, closer 30/30 frames; elsewhere 1.650 → 1.603. The 1440p edge score still lacks a valid larger reference.
- Exploratory screen-space temporal residual against the same 2× reference: moving transitions mean edge residual-change RMS 18.17 → 9.01, outside edges 2.12 → 2.06; not world-space reprojected shimmer. Raw comparison saved separately, not a permanent gate.
- Fixed scene: 720p p50 1.019 → 1.035 ms, p95 1.025 → 1.041 ms. 1440p p50 1.210 → 1.279 ms, p95 1.216 → 1.297 ms. Four candidate OFF/ON repetitions around old runs; one old 720p repetition drifted, so not a valid performance baseline. 1440p ON repetitions retained 340/423 valid frames. No FPS claim; all 12 timing receipts independently validated using the keyed collector.
- 56 CPU PASS after adversarial hardening; unknown CLI argument exits 2. No default change. The live resize and cross-effect composition have separate checks.

Integration witness on the combined branch: three actual destination runs with measured moon shapes, regolith, clouds, atmosphere, French FreeType text, and dust toggled. MSAA1+Dust, MSAA2+Dust, MSAA2 without dust all completed; Jezero before/return byte-identical in each, 16/16 lunar PNGs byte-identical with only dust toggled under MSAA2. No Vulkan validation layer was installed (`vulkaninfo --summary`); live resize/minimize is still a separate unmeasured UI check.
