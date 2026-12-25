# Location-conditioned spectral references (frozen follow-on)

Reuse the exact v4 CSV and existing quality masks/day split. Group within
explicit dataset FORMATION and existing five annotated surface families,
using the same per-pointing median. Never assign blank formation from
rover position or infer a geological boundary. Keep unclassified separate.
For each named formation/family, report independent train/reserved groups.
At least 10/5 groups respectively are required to report calibration
p10/median/p90 and held-out RGB interval coverage, otherwise NOT_MEASURED.
No per-location refit classifier. Reference spectra are R* proxies, not
base-color textures or material ID. Emit typed data shape suitable for a
future Lego observation port, with source digest, formation, family,
filter order, sample counts and HOLD. No panorama masks, extrapolation to
other planets, or runtime activation. Focus display on Maaz, Seitah,
Neretva Vallis and available crater rim rock families; show missing soil
location support explicitly. Reproduce twice and retain all observations.
