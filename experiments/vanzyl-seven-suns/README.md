# Van Zyl seven-suns CPU coupon (HOLD)

One Mastcam-Z photometry cube at Van Zyl Overlook, site 3 / drive 2046, sols 63-65. No GPU, renderer, shader or material changes. This is a diagnostic, not a photorealism or intrinsic-material admission.

- Source: [PDS Mastcam-Z photometry archive](https://pds-geosciences.wustl.edu/missions/mars2020/m2020_mastcamz_photometry.htm), DOI `10.17189/v5ac-jg94`, product `urn:nasa:pds:mars2020_mastcamz_photometry:data:zl1_0063_0672518756_943iof_n0032046zcam03117_034085a03_photometry::1.0`.
- Data authors: Jeffrey R. Johnson (JHU/APL), Bianca Margara and Alexander Hayes (Cornell University). [Archive description, 2025-09-15](https://pds-geosciences.wustl.edu/m2020/urn-nasa-pds-mars2020_mastcamz_photometry/document/mastcamz_photometry_archive_description.pdf). The cube derives stereo geometry and multispectral calibrated I/F, not intrinsic albedo. No source data, textures, or altered images are distributed with this code.
- Detached XML label specifies 107 BSQ bands, 1648 samples x 1200 lines, `IEEE754MSBSingle`, offset 59328 bytes; band names are checked from the label. Zero invalid/missing values (except the bivalued NAN mask, where zero means valid), non-finite, and grazing angles excluded. Geometry is rover site frame; I/F dimensionless and angles degrees.
- Fixed ROI `(x=640,y=768,w=128,h=128)` sampled each 4 pixels, selected without seeing I/F. Choose holdouts on valid geometry alone: maximum median phase and median incidence. Geometry split receipt written **before** reading any I/F, fit receipt before downloading held I/F.
- Compare Lambert `A cos(i)` and a single shared mix `L` with `A[(1-L)cos(i)+2L cos(i)/(cos(i)+cos(e))]`. Each pixel has its own amplitude fitted on 5 training illuminations; select `L` on a fixed 0.01 grid by train squared log residual. Reject two-term geometry with singular value ratio less than 0.02 per pixel. The simple coupon intentionally does not fit a phase term or claim roughness. Scores are separate median absolute log residuals on each held illumination; threshold is <=0.10 and 25% improvement in both. An independent shadow mask and atmospheric correction are absent, and the ROI is not a validated material family, so even a favorable numerical result cannot promote a material.

## Reproduce (Windows CMD, repo root)

```
mkdir artifacts\vanzyl-seven-suns
curl.exe --fail --max-time 30 --max-filesize 30000 --output artifacts\vanzyl-seven-suns\source.xml https://pds-geosciences.wustl.edu/m2020/urn-nasa-pds-mars2020_mastcamz_photometry/data/sol0063/zl1_0063_0672518756_943iof_n0032046zcam03117_034085a03_photometry.xml
go -C experiments/vanzyl-seven-suns test -v
go -C experiments/vanzyl-seven-suns build -o ../../artifacts/vanzyl-seven-suns/coupon.exe .
artifacts\vanzyl-seven-suns\coupon.exe artifacts\vanzyl-seven-suns
```

Do not download the 846 MB full cube. The reader requires HTTP 206, exact Content-Range and Content-Length, identity encoding and the fixed expected total; aborts before reading if any mismatch. Cumulative label plus range budget <=150,000,000 bytes. Each range receipt records band, observation source ID, exact bounds and SHA-256; cached repeat uses the same files, writes deterministic receipts, and performs no network request. To establish fresh provenance, use a new empty cache directory and a newly downloaded label; compare SHA-256 of the receipts. Raw files and generated receipts stay under ignored `artifacts/`.

## Actual observation 2026-12-24

Label SHA-256 `67e9d47f0d6552c6812387a1779fabd400c48cc8cf67e4bb52970aff7cbba776`. Total label/ranges 19,289,782 bytes; 23 ranges of 837,696 bytes. 708/1024 geometry samples, 708 passed rank, train and holdout positivity. L1 800 nm. Partition uses zero-based indices in JSON (train 2..6, holdout 0 and 1); table is one-based. Fit L=0.79.

| Held illumination | Median phase | Median incidence | Lambert | Mixed LS | Verdict |
|---|---:|---:|---:|---:|---|
| 1 (max phase) | 126.5434 | 63.2732 | 0.097889 | 0.340622 | Worse (3.48x) |
| 2 (median incidence) | 95.6905 | 32.1689 | 0.141924 | 0.141934 | No improvement |

**HOLD**. The higher training flexibility does not transfer to a new illumination. Lambert is not validated intrinsically either. Follow-on: independently mark cast shadows, locate material classes, compare calibrated direct/diffuse geometry, and only then test phase-aware fits. No changes to shader defaults, no scene-wide generalization.


Offline replay twice using unchanged cached ranges: geometry split SHA-256 024bfad6dcf232a3d6b9d35fa9cba5bac659c377a9d06936058c7d1a21b2a74f; fit 161c1b41b04e1f3829b939b9a81c2bb831cc6f46be08e6805de41416e3fcff55; final result e8a2d5f0b51e64fc4d1ba2825df78f51c6a2fefc182a9daff533ae8f8dedda97. Tests pass for exact range, rejected 200, wrong range/total/length, budget, mask/angle rejection, degenerate geometry, known mix, and held-out mutation independence.

## Independent geometry-only cast-shadow diagnostic (follow-up)

The label records site 3 / drive 2046 / pose 70 and processing `RAD TO IOF (Dust Corr.)` (CWGRADCAL06). The producer thus declares dust correction; this is not an independent cast-shadow mask or a measured direct/diffuse lighting split. Per-illumination Sun vectors are not directly included in this label. The incidence angle backplanes and archive normal vectors imply those directions; we fit on the left half of the expanded geometry and verify predicted cosines on the right half. This is an internal consistency check of the derived PDS data, not an independent measurement of the Sun.

Run from the repo root after the previous coupon:

```
artifacts\vanzyl-seven-suns\coupon.exe --geometry-check artifacts\vanzyl-seven-suns
artifacts\vanzyl-seven-suns\coupon.exe --shadow-validation artifacts\vanzyl-seven-suns
```

Expanded support x=512..1023, y=640..1023, stride 2: 40,975 valid stereo samples of 49,152. Median edge length 5.38 mm; p95 54.68 mm; mesh/derived-normal median absolute dot 0.805. The archive's coordinate frame is north/east/down, and normal components are signed in the actual data. Sun direction for illumination 1 `[0.058036,0.790944,-0.609130]`; illumination 7 `[-0.062755,0.157439,-0.985533]` with held-spatial cosine error p95 below 1e-7.

The ray witness uses visible-surface XYZ triangles only; no invented back faces. Fine and coarse grids are two samplings of the **same** stereo geometry, not independent sensors. A triangle must have complete native-neighbor support, edge length <=25 mm (2-pixel grid) or <=40 mm (4-pixel grid), and each archive normal must agree with the face normal in absolute dot >=0.5. Require interior intersection 15–500 mm toward the Sun with both grids, hit distances agreeing to <=15 mm. No-hit, holes, and unsupported distant obstructions are UNKNOWN, **never clear or sunlit**. Synthetic tests exercise an exact blocker, rear ray, self-hit, degenerate and missing triangles, and rank-deficient solar direction.

We found 70/708 local positive witnesses in the historical ROI, 124/876 in the fresh spatial ROI under illumination 1 and 58/885 under illumination 7 before requiring all-seven geometry. Fresh validation was predeclared: x=832..959, y=768..895, disjoint from the historical ROI; train on illuminations 2–6, hold out 1 and 7. Illumination 7 is new as a holdout. Geometry receipt recorded before fresh I/F access; mixture fit receipt recorded before reading fresh held I/F. Criterion: at least 20 positive witnesses and 20 UNKNOWN samples per holdout, median signed log(prediction/observation) difference (positive minus UNKNOWN) >=0.10 on both fresh held illuminations. This diagnostic cannot promote a model even if favorable because UNKNOWN is a heterogeneous group, not a clear control.

| Region / illumination | Positive / UNKNOWN | Mixed LS signed median positive | UNKNOWN | Difference |
|---|---:|---:|---:|---:|
| Historical 1 | 70 / 638 | 0.41040 | 0.33262 | +0.07778 |
| Fresh 1 | 124 / 752 | 0.46700 | 0.38815 | +0.07885 |
| Fresh 7 | 57 / 819 | 0.08965 | 0.09255 | -0.00290 |

Fresh fit L=1 (boundary). The criterion fails: local blockers do not adequately explain the high-phase error, which also appears across UNKNOWN pixels; absence of a clear-control mask prevents causal claims. No model changes or intrinsic material admission. Investigate phase dependence and diffuse/atmospheric terms in independent, identified material regions, not by tuning against these holdouts. The original benchmark remains preserved.

Conservative byte accounting <=99,286,400 bytes (includes repeat/cache reads and pre-existing geometry); no complete cube. Offline replay yields the same `shadow-validation.json` SHA-256 `cdbe95a20de962367b238a4617e7a0bb0fb777b7d11206e29bc5379ed30b4573`.
