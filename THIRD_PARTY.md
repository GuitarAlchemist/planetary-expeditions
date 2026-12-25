# Third-party code and packages

## Adapted source

From [GuitarAlchemist/ga-brutal](https://github.com/GuitarAlchemist/ga-brutal) at `d1c0917`, `Experiments/Brutal/HallSlice` (MIT, copyright 2021 GuitarAlchemist, [licence](LICENSES/GuitarAlchemist-MIT.txt)):

| File here | Taken from | Changes |
|---|---|---|
| `src/PlanetaryExpeditions/VulkanRenderer.cs` | `Program.cs`, `SliceMesh.cs` | Made a class; window resizing, the shadow map and capture on demand added; Lego, orbit camera and benchmarks removed |
| `src/PlanetaryExpeditions/Png.cs` | `LegoAdapter.cs`, `SavePng` | Split into two methods |
| `src/PlanetaryExpeditions/Geometry.cs` | `Program.cs`, `Box` | Only the box builder; the rest of the file is new |

Nothing was copied from Colossus or Delta. Colossus was read as an example of the BRUTAL descriptor calls the shadow map needs. The app neither references nor loads any of those checkouts.

## Packages

The window, the Vulkan bindings and the shader compiler are the `Ahwoo.BRUTAL.*` NuGet packages, copyright (c) 2024 Ahwoo Limited, under the [BRUTAL License v1.0](LICENSES/BRUTAL/LICENSE.txt). That is not MIT. Their native parts carry further notices in each package's `LICENSES` folder.

Before distributing a build to end users, that licence requires:

- the official BRUTAL logo, unaltered, shown before the app's primary function;
- the BRUTAL copyright in the credits;
- [NOTICE.txt](NOTICE.txt) alongside the app (the build already copies it).

The logo and the credits are **not implemented**, so builds are for local use only for now. The packages' native notices must also be collected for a release.

The opt-in real text prototype calls the native FreeType 2.14.3 in `Ahwoo.BRUTAL.FreeType` 2026.10.1 ([FreeType License](https://freetype.org/license.html), copyright The FreeType Project), which also brings libpng and zlib. The build copies those libraries even when the prototype is off. The notices are copied from the packages into [FreeType third-party notices](LICENSES/BRUTAL-FREETYPE-THIRD-PARTY-NOTICES.txt), [FTL](LICENSES/FTL.txt), and [zlib third-party notices](LICENSES/BRUTAL-ZLIB-THIRD-PARTY-NOTICES.txt); the complete application still has the release restrictions above. No font is included: the prototype reads Segoe UI from the user's own Windows, and that file must not be copied or redistributed.

The optional virtual demo recipe reads YAML using [YamlDotNet 16.3.0](https://github.com/aaubry/YamlDotNet) (MIT, copyright (c) Antoine Aubry and contributors, [licence](LICENSES/YamlDotNet-MIT.txt)).

## Optional local space-view imagery (not distributed)

- [Mars Image Texture](https://science.nasa.gov/3d-resources/mars/): Viking data processed by USGS, credit NASA/JPL-Caltech. The existing converter pins the source and derived cache. It is a display mosaic, not calibrated intrinsic reflectance.
- [Deep Star Maps 2020](https://svs.gsfc.nasa.gov/4851): credit NASA/Goddard Space Flight Center Scientific Visualization Studio. Visualization by Ernie Wright (USRA), with Gaia DR2 data from ESA/Gaia/DPAC. The optional moon sky reads the existing pinned local 4096×2048 display RGB cache. Neither source nor derivative is included in the code or the app's distributable build. Review asset redistribution terms and credits before shipping; never imply NASA endorsement.
