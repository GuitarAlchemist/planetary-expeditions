# Native Navcam observed-ground coupon — diagnostic, HOLD

This separate fixed-camera Vulkan diagnostic uses actual local Mars 2020 Navcam stereo samples. It does not alter the ordinary terrain, the Sol 3 pinned coupon, or the regional traversal. No NASA data, calibration files, photographs, generated mesh, or capture is committed.

## Reference and integrity

- Sol 91, 2021-05-23T07:39:23.537Z, site/drive/pose 4/136/4. NASA/JPL-Caltech Navcam, CAHVORE model. The source group is `0091_0675027409_621…_N0040136TRAV12014_0A01LLJ`, PDS v2.0. [Stereo archive DOI](https://doi.org/10.17189/x2k7-1v48); [calibrated archive DOI](https://doi.org/10.17189/yvkm-rx37).
- Obtain the official XYR and XYZ left products, and RAD left and right products, with their XML labels. The eight file sizes and MD5 digests were checked independently against the PDS registry during acquisition; 138,258,840 bytes, SHA-256 entries in the local `receipt.json`. The loader independently checks byte lengths and SHA-256 against the receipt. This validates local integrity, not the authenticity of an arbitrarily substituted receipt. Preserve the registry records with the products.
- Actual receipt SHA-256: `4d96903e08054a960585fda341fc5aecf071a95c057eab051623b9ca3c41f919`. XYR `.IMG` SHA-256 `adc88b1391bb0d3962996215c20db514975c6dc78c73bf8e55ec0260fdea0cd8`; XYZ `.IMG` SHA-256 `a29925e46994247cceb0ea0ef09273992a5c16f040cb09e29fafd23557ae9f8f`.
- The loader checks the four acquisition IDs, CAHVORE centres/baseline, ROVER_NAV to SITE frame, finite normalized quaternion, data dimensions/type and matching valid native geometry. It rejects missing/nonfinite coordinates and companion-frame disagreements over 0.2 mm. A 75 mm maximum edge and 10-degree minimum view incidence prevent bridging long discontinuities and edge-on faces; these thresholds are provisional geometry filters, not error bounds.

## Reproduction (Windows PowerShell)

Keep the source files in a private ignored artifacts folder. The current local reference has `xyr.xml`, `xyr.IMG`, `xyz.xml`, `xyz.IMG`, `nlm-rad.xml`, `nlm-rad.IMG`, `nrm-rad.xml`, `nrm-rad.IMG`, `receipt.json`, and `scene-site4-sun.json`.

```powershell
$src = 'C:\PlanetaryLocalData\Planetary-Gaia-NativeCorridor-20261225\artifacts\sol91-pds-reference'
$exe = '.\src\PlanetaryExpeditions\bin\Release\net11.0\PlanetaryExpeditions.exe'
dotnet build src\PlanetaryExpeditions\PlanetaryExpeditions.csproj -c Release -p:RestoreLockedMode=true
& $exe --native-coupon-selftest
& $exe --native-coupon-check $src
# This command requires a GPU. Run in a clean child shell without PLANETARY_* overlays.
& $exe "$src\scene-site4-sun.json" --native-coupon $src --hidden --seconds 2 --capture-dir "$src\render-test-1"
```

Use a fresh capture directory for another run. `scene-site4-sun.json` is an ordinary Schema 1 scene with Sun Azimuth 276.86°, Elevation 51.6117° (the SITE_FRAME_4 label values), and marker East/North zero. The check and selftest return before shader loading or Vulkan initialization.

## Evidence

- Native XYR/XYZ common support 3,380,640 points (68.78% full image), one differing support pixel. Baseline 0.424386 m. Median sampled range 4.30 m; median adjacent distances 3.22 mm horizontal and 5.94 mm vertical. This is sampling, not measurement precision.
- The selected central foreground crop admits 1,060,970 of 1,105,920 samples (95.94%); 2,086,460 triangles. Triangles join only adjacent observed corners. All three missing-corner masks, a too-long edge and a nonfinite corner are rejected by the CPU selftest. A receipt SHA mutant for `xyr.xml` returns exit 2, `digest or size xyr.xml`; the original returns 0.
- RTX capture was obtained in the initial prototype at `render-test-1/01-applied.png` (SHA-256 `4daa37520eee4271b7290ea0a5b47bc9af455d8554d98bd67f5dd2bcca8ec5de`). Keep the image and raw products private and ignored. Post-capture input hardening is CPU-tested; no new GPU capture of this revision is claimed.

## Limits

The source camera is **CAHVORE**; this diagnostic uses its centre and label-specified ROVER_NAV-to-SITE transform, then an illustrative centred perspective looking at the observed crop. No CAHVORE pixel reprojection or geographic registration has been validated. No unobserved/backside points are reconstructed. Interpolating between three native observations does not create a new measured point. The uniform shader colour is illustrative, not sampled RAD, albedo, roughness or mineralogy. This is a geometry witness, not a NASA likeness score or proof of the historical rover route. The full-mission LEGO corpus and independent held-out acquisition are future work.
