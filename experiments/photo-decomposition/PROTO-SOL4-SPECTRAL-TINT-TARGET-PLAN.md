# Targeted close view follow-up (frozen)

Original overview passed but prior shadow-receiver pose gave one 1-LSB
pixel outside rock mask and no within-mask changes. That failure remains
HOLD. Aim a new camera using source geometry only, no photometric tuning:
origin plus 4.5 m along group Forward, -0.5 m Across; eye 1.2 m above
bilinear actual terrain. Target first Slabs center (7.65 m ahead, -0.72 m
Across), 0.1 m above ground. FOV 55x40 degrees, 1600x1200 requested pixels.
Same scene, recipe, shader factor, mask rule and rejection threshold.
Keep all original failure receipts. Test candidate with A/B repeat, mask
and ground leak mutant. A pass supports the targeted view only.
