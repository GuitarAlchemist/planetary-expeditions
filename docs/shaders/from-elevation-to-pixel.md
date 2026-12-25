# From elevation to pixel

One path through the code, from a HiRISE elevation sample to a coloured pixel in the Jezero view. Each step names the
file that does it. The [shaders README](../../src/PlanetaryExpeditions/shaders/README.md) has the words and the checks; this page assumes only that you can
read C#.

## 1. Elevations from HiRISE

`tools/TerrainImport` reads a 512 x 512 tile of the USGS mosaic into `data/cache/jezero-landing.f32` (one 32-bit
float per sample, in metres) and a JSON description next to it. [terrain-source.md](../terrain-source.md) says where
the numbers come from and how the axes were checked.

`TerrainTile.Load` refuses the tile unless its size and SHA-256 match the description and every sample is a number.

## 2. A mesh: positions, normals, colours

`TerrainTile.AddGround` walks the grid. Each cell whose four corners have data becomes two triangles
(`Geometry.AddQuad`: corners a, b, c, then a, c, d). A corner without data leaves a hole.

`TerrainTile.Corner` makes one `Vertex` per corner:

- **Position.** East and north in metres from the landing reference, and up = elevation minus the reference's
  elevation. `Geometry.World(east, north, up)` turns this into the renderer's axes: x = east, y = up, z = south.
- **Normal.** The direction the ground faces, from the slope to the neighbouring samples on each side. For ground
  that rises 0.1 m per metre to the east, the normal leans west: about (-0.0995, 0.995, 0).
- **Colour.** One brownish colour, (0.42, 0.22, 0.13), for every corner. It is assumed, not measured.

The marker post and the three label lines are added to the same list. A label's corners have a zero normal; the
shaders use that to tell text from ground.

## 3. Bytes the GPU can read

`Vertex` is three `Vector3`s: position at byte 0, normal at 12, colour at 24, 36 bytes per vertex. `VulkanRenderer`
copies the list to a GPU buffer and tells Vulkan where each field is, using the numbers in `VertexLayout`:

| `Vertex` field | Byte offset | `terrain.vert` input |
|---|---|---|
| `Position` | 0 | `layout(location = 0) in vec3 inPos` |
| `Normal` | 12 | `layout(location = 1) in vec3 inNormal` |
| `Color` | 24 | `layout(location = 2) in vec3 inColor` |

The location numbers are the link: C# says "location 1 is at byte 12", GLSL says "location 1 is `inNormal`".

## 4. Matrices for this frame

Before each frame, C# builds two matrices:

- **Camera.** `Program.ViewProjection`: look from the camera's eye to its target, with a 45 degree vertical field of
  view, from 0.1 m to the view distance. Its y is flipped because Vulkan's screen y points down.
- **Sun.** `Geometry.SunView`: a box 120 m wide around the landing reference, seen from the sun's direction. It maps
  that box to x and y from -1 to 1 and depth from 0 to 1.

## 5. The push block, C# and GLSL side by side

`DrawFrame` packs the view-projection matrix, the three light vectors, the viewport and the rock tone gain into a `TerrainPush` value and sends it with `PushConstants`. Every
shader reads it through the generated `terrain-contract.glsl`. The two sides must agree byte for byte. The shader-check test compares the compiled SPIR-V offsets and strides with the live C# type:

| Bytes | C# `TerrainPush` (`TerrainShaderContract.g.cs`) | GLSL (the generated `terrain-contract.glsl`) |
|---|---|---|
| 0 to 63 | `Matrix4x4 ViewProjection` | `mat4 ViewProjection` |
| 64 to 79 | `Vector4 LightX` | `vec4 LightX` |
| 80 to 95 | `Vector4 LightY` | `vec4 LightY` |
| 96 to 111 | `Vector4 LightDepth` | `vec4 LightDepth` |
| 112 to 119 | `Vector2 Viewport` | `vec2 Viewport` |
| 120 to 123 | `float RockToneGain` | `float RockToneGain` |

Two things are easy to miss:

- **No transpose.** `System.Numerics` multiplies a row vector by a matrix and stores the matrix row by row. GLSL
  stores a `mat4` column by column and multiplies the matrix by a column vector. Reading one as the other is a
  transpose, so `pc.ViewProjection * p` in GLSL gives the same result as `p * ViewProjection` in C#.
- **The light vectors are columns of the sun matrix.** `LightX` is the first column of `SunView`, so `dot(pc.LightX, p)` is the
  point's x as the sun sees it, `LightY` gives y and `LightDepth` gives depth.

Add a field in [TerrainShaderContract.props](../../src/PlanetaryExpeditions/shaders/TerrainShaderContract.props) and mind the [alignment rules](https://registry.khronos.org/vulkan/specs/latest/html/vkspec.html#interfaces-resources-layout):
GLSL starts a `vec3` on a 16-byte boundary, while C# packs `Vector3` fields 12 bytes apart.

## 6. The shadow pass: `shadow.vert`

The first render pass draws every triangle into a 2048 x 2048 depth image, the shadow map, as seen from the sun.
`shadow.vert` computes `(dot(LightX, p), dot(LightY, p), dot(LightDepth, p))` for each corner. There is no fragment
shader: the GPU keeps, for each texel, the depth of the surface nearest to the sun. A small depth bias keeps lit
ground from shadowing itself. Label corners are sent outside the map.

F4 skips this pass. The map then stays at its cleared depth, and everything counts as lit.

## 7. The camera pass: `terrain.vert`

The second pass draws the same triangles into the window. For each corner, `terrain.vert` sets
`gl_Position = pc.ViewProjection * vec4(inPos, 1.0)` and passes the normal, colour and position on, at outputs 0, 1 and 2.
Label corners are placed in pixels instead.

The GPU then fills each triangle with pixels and blends the three corners' outputs across it. Each pixel gets its own
normal, colour and position at `terrain.frag`'s inputs 0, 1 and 2.

## 8. A colour per pixel: `terrain.frag`

1. A label pixel (zero normal) takes its colour as it is.
2. `sunlight()` finds the pixel in the shadow map and compares depths at 3 x 3 nearby texels: 1 is fully lit, 0 is
   fully in shadow. Outside the map, the answer is lit.
3. `toSun` is the direction to the sun, taken from `LightDepth`: depth grows away from the sun, so the sun is the
   other way.
4. `sun = max(dot(n, toSun), 0) * sunlight()`: ground facing the sun gets more, ground facing away gets none.
5. `sky = 0.5 + 0.5 * n.y`: a little light from above, more for ground that faces up.
6. `outColor = colour * (0.05 + 0.10 * sky + 1.1 * sun)`.

## 9. Pixels

Where no triangle covers the window, the pixel keeps the clear colour the render pass starts with: that dark blue is
the sky. It is not drawn by a shader. With `--capture-dir`, the finished image is copied back and saved as a PNG.

## Exercise: predict, change, compare

You need the GPU, [the landing tile](../../README.md#import-the-landing-terrain) and a clean `git status` for
`src/PlanetaryExpeditions/shaders`. The camera is fixed: the app's opening view of Jezero, with no window.

**1. Take the "before" capture.**

```powershell
dotnet run --project src/PlanetaryExpeditions -- scenes/mars/jezero/view.json --terrain data/cache/jezero-landing.json --capture-dir artifacts/learn/before --hidden --seconds 1
```

**2. Predict before editing.** In `terrain.frag`, the last line will change from `0.05 + 0.10 * sky + 1.1 * sun` to
`0.30 + 0.10 * sky + 1.1 * sun`. Write down what you expect for each of these, before reading on:

- the sky;
- the three lines of label text;
- the sunlit ground;
- the post's shadow, and any shaded slope.

**3. Change and capture.** Make that one edit and save. Run the shader check; it should still pass, because the
shader is valid. Then capture again into another folder:

```powershell
dotnet run --project experiments/shader-check
dotnet run --project src/PlanetaryExpeditions -- scenes/mars/jezero/view.json --terrain data/cache/jezero-landing.json --capture-dir artifacts/learn/after --hidden --seconds 1
```

**4. Compare.** Open `artifacts/learn/before/01-applied.png` and `artifacts/learn/after/01-applied.png` side by side.
What the code says should happen:

- **Sky and labels: no change.** The sky is the clear colour (step 9), and labels return before the light
  (step 8.1).
- **Sunlit ground: about half again as bright.** With the sun 20 degrees high, flat ground gets about
  0.05 + 0.10 + 1.1 x 0.34, about 0.52, of its colour; after the edit about 0.77.
- **Shadow: much weaker.** In shadow `sun` is 0, so the factor goes from about 0.15 to 0.40, nearly three times.
  Shadows fade because they gain more than the lit ground does.

Where your prediction differed, find the step above that explains it.

**5. Undo and prove it.**

```powershell
git restore src/PlanetaryExpeditions/shaders/terrain.frag
dotnet run --project src/PlanetaryExpeditions -- scenes/mars/jezero/view.json --terrain data/cache/jezero-landing.json --capture-dir artifacts/learn/restored --hidden --seconds 1
(Get-FileHash artifacts/learn/restored/01-applied.png).Hash -eq (Get-FileHash artifacts/learn/before/01-applied.png).Hash
```

`True` means the picture is back exactly as it was. On the author's machine, the same view captured twice gives the
same bytes. If yours gives `False` with a clean `git status`, compare the two images by eye and note it. `artifacts/`
is ignored by Git, so nothing from the exercise gets committed.

## A mutant the compiler catches, and one it cannot

- **Caught: a syntax error.** `experiments/shader-check` replaces `float sky = 0.5 + 0.5 * n.y;` in a copy of
  `terrain.frag` with `float sky = 0.5 + ;`. The compiler refuses it with `terrain.frag:33: error: ... syntax error`,
  and the check passes only if it names that file and line. The app would stop at start with the same message.
- **Not caught: valid GLSL that draws the wrong thing.** Remove the minus sign in
  `vec3 toSun = -normalize(pc.LightDepth.xyz);`. The file still compiles and shader-check still passes. But `toSun` now
  points away from the sun: on nearly level ground, `dot(n, toSun)` is below 0, so `sun`
  becomes 0 almost everywhere. The ground should drop to about 0.15 of its colour, as if all of it were in shadow. This prediction was checked in the replay below.

Only a picture catches the second kind. A check for it would need a fixed camera, such as the opening view above, and
a bounded region of the capture chosen from a baseline image: for example a patch of sunlit ground clear of the post,
the labels and the horizon, where the mean brightness must stay within a few percent of the baseline. The sign mutant
would have to make that check fail. The measured replay below demonstrates this manually; it is not yet an automated image regression check.

### Observed replay: one fixed view, no production edits

On 2026-12-20, the same build was run at 1280 × 720 with the opening Jezero camera, first unchanged, then with each edit applied to a throwaway copy of the executable’s shader folder. Both modified shaders still passed all 12 CPU checks.

| Variant | Sunlit patch mean (encoded image luma, 0–255) | Sky and label patches |
|---|---:|---|
| Baseline | 102.71 | Baseline |
| Ambient exercise | 122.67 (+19%) | No changed pixels |
| Wrong sun sign | 54.31 (−47%) | No changed pixels |
| Original restored | 102.71 | Entire PNG byte-identical to baseline |

The sunlit patch uses x=800–899, y=490–589, away from the horizon, labels and landing post. The table measures
encoded PNG brightness; the lighting factors above are computed before encoding and are not equivalent percentages.
This is evidence for that camera, lighting and GPU, not a claim about every view or Mars's real colour.
