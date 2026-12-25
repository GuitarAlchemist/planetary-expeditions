# Independent JPL operational stereo product comparison (Sol 4)

The official PDS inventory and exact registry LID resolve the left-eye
XYR product version 2.0, J02, same camera/command/time. This is a separate
operational stereo processing pipeline on the same underlying exposures,
not an independent in-situ distance instrument or different acquisition.

Frozen checks before inspecting its points:
1. Verify exact label/data SHA-256 and registry MD5, correct source pair,
   camera parameters, raw projection, and ROVER_NAV_FRAME SITE=1 DRIVE=52
   POSE=16. Validate array layout, signed float endianness, dimensions and
   missing triple (all zero); reject nonfinite values.
2. Use the three pre-existing science witness raw-left coordinates only;
   do not search nearby for an agreeing depth. Nearest pixel is a diagnostic
   with offset and reprojection. Bilinear interpolation is optional only
   when all four support points are valid; show their depth spread.
3. Compute forward depth in the same rectified axis as existing witness and
   Euclidean XYZ residual. Compare to the existing disparity +/-1 pixel
   quantization-only interval, not an accuracy tolerance or acceptance gate.
   If the reference point projects farther than one raw pixel from its
   labeled grid position, mark the direct comparison NOT_MEASURED.
4. Missing samples remain missing; do not change the prior stereo decisions.
   Count reference valid pixels to characterize coverage. The coordinate
   convention is geometric XYZ; XML generic array unit is DN, so the
   metric interpretation must also be justified by the camera specification
   rather than claimed as label-only proof. World registration is still HOLD.

After the fixed witness comparison, survey the independent reference map
itself: use every nonzero finite point (no interpolation), compare its
raw pixel projection and count residual <= 1 raw pixel. Only those valid
points can supply a local footprint. Compute lengths between adjacent
valid/projected horizontal and vertical pixels, keep directions separated,
and report quantiles over all measured edges. No inferred scales for holes.
Produce a reference-only coverage/depth figure, no candidate scene scores.
