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

The optional virtual demo recipe reads YAML using [YamlDotNet 16.3.0](https://github.com/aaubry/YamlDotNet) (MIT, copyright (c) Antoine Aubry and contributors, [licence](LICENSES/YamlDotNet-MIT.txt)).
