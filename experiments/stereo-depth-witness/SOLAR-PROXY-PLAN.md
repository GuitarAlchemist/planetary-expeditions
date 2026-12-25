# Solar-direction / material-proxy brick plan

Use exact JPL UVS normals in SITE_FRAME/1; the science RAD label and UVS
label carry the same SPICE-derived solar direction in that frame. Bind
source hashes, raw-grid camera and source identities. No uncertain rover
quaternion transform. Per M2020 Camera SIS label convention, azimuth is
clockwise from north, elevation positive towards -Z. Unit sun vector is
(cos(el) cos(az), cos(el) sin(az), -sin(el)). Synthetic cardinal and
zenith directions plus flat/away normals must pass.

Compute direct Lambert cosine max(0,n dot sun) on valid unit normals only.
Use exact original calibrated left RAD array, no browse conversion. On
positive per-band radiance and cosine >=0.3 (predeclared stability cutoff),
report radiance divided by cosine as an apparent direct-light-normalized
proxy. Never call this albedo, no global fit or correlation-derived solar
angle. Report coverage and per-band median/quantile dispersion plus raw
and cosine-normalized coefficient of variation. Shadows, sky/dust fill,
BRDF, atmospheric path radiance and instrument uncertainties remain in
proxy. No scene registration, no material or photometric promotion. A
board shows raw radiance, solar cosine, and proxy with identical mask and
common display stretching per RGB panel pair; mask missing values black.
