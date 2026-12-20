# Replay the tile join

For a tester who did not write the code. This is one cycle of [the QA plan](qa.md), with the build and commands pinned. **Independent QA: not done yet.** The author's own runs, in [the milestone](first-milestone.md#two-tiles), do not count as such.

## What is under test

Historical reference from 2026-12-20: the author recorded these hashes before committing, with the working tree based on `fece5da`. Record the actual commit and build hash for each independent replay.

| File | SHA-256 |
|---|---|
| `src/PlanetaryExpeditions/bin/Debug/net11.0/PlanetaryExpeditions.dll` | `7659adfc6df53dc292ea0bf7d760f756b6c738c045f19ee0fc0b8fa7fabc832a` |
| `data/cache/jezero-landing.f32` | `5f0dbb0b69272fb482cb68a54cd9743de28f421cd0fb0512789e1e9f9b8c6802` |
| `data/cache/jezero-landing-south.f32` | `6eb969234c0fcbc21429d058ea73ffa33c938daa40f79ecef630b7980cc9dbef` |
| `scripts/Test-Join.ps1` | `529b7e2e4cbabc50a39d41e69b41732c6fb63360f2576b05629b46b71e5d48d2` |
| `scripts/WalkWindow.ps1` | `a117f8e8ae042a5caa0c0e4a0d972be8312bd3b06aaad3193f12c641251b176c` |
| `tools/checks/terrain.go` | `d7291de2d6521142645392502c7938ce823cdee75847a3fe1215ad4bf3709d66` |
| `tools/checks/check_ground_view.go` | `c10599f6f455757b457e5e0599a9fcffa3e5b18e8f46c4bf6757ee175fa21674` |
| `tools/checks/check_tile_join.go` | `77846d16c4475d63894b4fb83cd9ea9ce8003904cd67b2bf8115cf57afd9661d` |

A full rebuild in this folder gave the same DLL. A commit or another folder can change its hash without any change to the code.

The author used .NET SDK 11.0.101, Go 1.27.1, PowerShell 7.6.11 and an RTX 5080 with driver 617.42.

## Replay

Close any open Planetary Expeditions window, then run these from the repository's root:

```powershell
dotnet build src/PlanetaryExpeditions -warnaserror
pwsh -NoProfile -File scripts/Test-Join.ps1 -OutputDirectory artifacts/qa-join
```

If `data/cache` is empty, import [both tiles](../README.md#import-the-landing-terrain) first. Four windows show for about a minute; leave the mouse and keyboard alone meanwhile. The output directory keeps the author's evidence in `artifacts/join` from being replaced.

| Window | Expected |
|---|---|
| The real pair | Crosses the join, turns round, comes back and resets. Five captures and the frame-by-frame trace PASS. |
| Missing neighbor | `NEIGHBOR Rejected`. Stops at the first tile's edge, 254.513 m south. |
| Altered neighbor, one byte changed | `NEIGHBOR Rejected`. Stops at the same edge. |
| Neighbor with three rows of missing data | `NEIGHBOR Applied`. Stops about 1 m past the join, before the gap. |

The output has **two FAIL lines that are expected**, each under a heading that says "control ... must fail". The script ends with a PASS line and exit code 0, or stops at the first problem with exit code 1.

More invalid neighbors are tried without a window: another datum, model, frame or edge height, and samples that are not numbers. All 41 cases must print PASS:

```powershell
dotnet run --project experiments/walk-camera -- data/cache/jezero-landing.json data/cache/jezero-landing-south.json
```

## The dark band is deliberate

In the last window the ground has a gap, through which the sky shows. This writes a copy of the capture with a "TEST NO DATA" callout. The capture itself is not changed, and no check reads the copy:

```powershell
go run tools/checks/annotate_no_data.go tools/checks/terrain.go artifacts/qa-join/hole/03-applied.png artifacts/qa-join/hole/qa-preview-no-data.png
```

## Result

| | |
|---|---|
| Tester | |
| Date | |
| DLL hash matches | |
| `Test-Join.ps1` exit code | |
| Walk-camera cases passed | |
| Seen in the windows | |
