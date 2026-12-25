# Vulkan joint spectral color coupon — diagnostic PASS; scene HOLD

Frozen plan ba77a9d. Same synthetic 321x321 terrain, sixteen rounded
mounds and one fixed camera/Sun, actual Planetary Vulkan Release runtime
copied into a disposable artifact directory. Added padding for default
stage admission and corrected provisional view metadata after two startup
refusals. Legacy HiRISE label fragments discarded identically in all
copies; the original shader and executable hashes unchanged. No robot
assets, no renderer code or main scene changed. Broad-band R* values
illustratively supplied as linear shader color input; not certified PBR
albedo, CIE color or NASA terrain realism.

Final seven hidden actual discrete-GPU renders: baseline, empirical,
replay each, conservative horizontal-radius green mask and its repeat,
plus deliberate global color-leak mutant. All exit 0. 16 mask components;
43,994 masked pixels; 26,253 changed pixels; **0 outside mask**. Mutant
changes 226,006 outside mask and is correctly detected. Image arrays and
PNG SHA256 exact on baseline/empirical/mask repeats. Per-mound mean RGB
spread (8-bit display units) 0.82819 -> 4.68105, about 5.65x variation;
a diagnostic measurement rather than a fidelity metric. Same geometry
SHA 4f5c7db98d86298152cd72e12a8202c1f4371ab253478c0f86f9d9b1b2eefaff.
Final board crop enlarges the same mask-derived rectangle in each actual
capture, does not retouch the colors. Source R* family: Maaz dark natural
audit. No timing claim, actual scene and material promotion remain HOLD.

Receipt SHA256: a7377e78070ced107499234ffdce912a7614a327e5f523286868e4114ac0f012. Board SHA256 8c9dbff0fe389cf49de41ec7d54c6280bfdf1f179153e229ba34cce16ecdd5ba.
Run proto-vulkan-joint-palette.py --recipe <joint.json> --formation <formation receipt> --exe <Release exe> --out <new dir>. Actual images and logs in artifacts/mastcamz-vulkan-joint-palette-final.
