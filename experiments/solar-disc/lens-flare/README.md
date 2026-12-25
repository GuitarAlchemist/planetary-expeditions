# Film-only, visibility-witnessed lens ghost

A deliberately small **offline** experiment. It does not generate scene content, modify the Vulkan renderer, change the atmospheric halo, or perform a calibrated NASA instrument simulation. There is no depth-of-field effect. The unmodified PNGs remain the evidence for the rendering harness.

## Protocol

1. Replay one cinematic shot at the same **fixed simulation tick** twice, with the same camera, Sun, terrain, scene recipe, shader binaries, render resolution, and settings. The **only** render setting allowed to change is the SolarDisc toggle. Capture the beauty without HUD, overlays or a reference-image comparison. Do not use ordinary NASA fidelity diagnostic captures.
2. The recorder must create independent acquisition metadata for each capture, including the exact PNG SHA-256, its commit and pinned content hashes. Both contexts must agree. SettingsSHA256 excludes only the SolarDisc toggle; the toggle itself is separately required as "off" and "on". Record a digest of a canonical, complete settings snapshot, not a description or a manually fabricated value. SceneSHA256 must bind the actual data/assets/recipe/state. ShaderSHA256 must bind the full shader set, including the available solar-disc shader, regardless of its toggle.
3. Declare projected Sun center and narrow/wide semiaxes in pixels, or null for a behind-camera Sun. The tool independently checks these against the pinned camera and unit scene-Sun direction using the same mean-Martian-distance disc dimensions as the existing solar-disc experiment. A wildly grazing projection is refused.
4. Run explicitly in the repository root:

```powershell
go run experiments/solar-disc/lens-flare/main.go -manifest pair.json -off raw-off.png -on raw-on.png -out cinematic-only.png -enable
```

Without -enable the output is the exact raw ON PNG bytes, after validating the evidence. The output path must not already exist. The receipt goes to stdout. Any missing/altered context, mismatched PNG, nonopaque pixel, negative solar contribution or difference outside the conservative projected disc mask returns NOT_MEASURED, exit 2, without writing an image.

## Manifest v1

JSON has a Version integer 1, an Off object and an On object. Each contains SolarDisc ("off" / "on"), PNG_SHA256 (lowercase SHA-256 of that exact input file) and a Context object with the following fields:

| Property | Value |
| --- | --- |
| Kind | Exactly "cinematic-beauty-no-hud", no NASA or diagnostic comparison |
| Shot, Tick | Nonempty unique shot name; nonnegative fixed simulation tick (explicitly required, including zero) |
| SourceRevision | Full 40-hex git revision |
| SceneSHA256, SettingsSHA256, ShaderSHA256 | Recorder-pinned 64-hex digests as described above |
| Width, Height | Raw pixel dimensions (maximum 8,388,608 pixels) |
| Eye, Target | Three finite coordinates each, in Planetary world units |
| ToSun | Three finite values; normalized vector extracted from the actual light used by the renderer |
| VerticalFovRadians | Camera vertical field of view in radians |
| Disc | { X, Y, NarrowRadius, WideRadius } in raw pixels, or null only for behind-camera |

These are **required recorder facts**, not instructions for retrospectively asserting capture provenance. Equal declarations are necessary, not sufficient to authenticate an untrusted capture. The tool rejects unknown/duplicate JSON keys, invalid/changed pins and mismatched hashes. The existing Dec23 solar-disc capture CSV contains view geometry but not this full film-specific acquisition receipt.

## Optics and limits

The changed positive pixels after all scene draws are the evidence for a visible solar signature. Ellipse coverage is supersampled; the reported VisibleFraction is an observed geometric-signature estimate, not proof of physical visibility or photometry. A saturated pixel can conceal solar contribution; this conservatively suppresses the effect rather than inventing visibility. RelativeEmission uses linear-display RGB differences, not an HDR irradiance estimate. Both quantities scale the weak ghost. No positive signature, behind-camera Sun, offscreen center, optical-axis center, or disabled effect means the exact unmodified PNG bytes. The single green-tinted compact ghost lies opposite the Sun along the line through the camera center; its peak linear addition cannot exceed 0.025. It fades near the edge, uses a fixed smooth compact support and never touches pixels outside that support. It is an artistic lens reflection, not haze or extra sunlight.

The current renderer has separate near/far depth passes. The matched pixel test is specifically meant to observe final occlusion rather than relying on only the final near depth. It does not resolve cloud/sun interaction defects or a hidden solar signature due to white clipping. Never carry this effect into a NASA comparison, material training set, or QA reference. The next work is a trustworthy matched cinematic acquisition and temporal review on the RTX 5080; CPU success is not a live-flare or frame-time claim.

## Reproduce

```powershell
go test experiments/solar-disc/lens-flare/main.go experiments/solar-disc/lens-flare/main_test.go -v
go test experiments/solar-disc/check.go experiments/solar-disc/check_test.go
```

CPU fixtures: fully visible and partially occluded, hidden, behind camera, optical axis, OFF exact bytes, deterministic replays, compact output support, bounded strength, exclusive new output path, changed frame/camera/settings/scene, reversed toggle, digest mismatch, missing facts, wrong NASA context and invalid projected center, unrelated exterior difference, darker contribution, nonopacity, dimensions, behind-camera difference and duplicate/malformed JSON are covered. No synthetic fixture is presented as a NASA or Vulkan film image.

**Actual cinematic result: NOT_MEASURED.** Historical solar smoke ON/OFF captures were found with their projection CSVs, but lack this manifest's cinematic capture-specific evidence. No raw capture was altered or promoted.
