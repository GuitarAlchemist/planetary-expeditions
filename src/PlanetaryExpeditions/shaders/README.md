# The terrain shaders

A shader is a small program that runs on the graphics processor (GPU). GLSL is the language these programs are written in.
You do not need to know Vulkan to follow the first example.

In Rider, open **Application > PlanetaryExpeditions > shaders**. Start with [terrain.vert](terrain.vert).

## Start here: follow one corner of a triangle

The terrain is made of triangles. Each corner (a *vertex*) comes with a position, a normal and a colour. A normal is an
arrow that tells us which way the surface faces. Follow just that arrow:

1. **C# sends it.** `terrain.vert` receives the arrow in `inNormal`. The `in` keyword means that this shader reads
   a value supplied by someone else. `vec3` means three numbers: the arrow's X, Y and Z components.
2. **`terrain.vert` passes it on.** `outNormal = inNormal;` copies the arrow to an `out` variable, which makes it
   available to the next stage. The shader also writes `gl_Position`, a built-in output that tells the GPU where
   to place this corner. These are different jobs: one places the corner; the other describes its surface.
3. **`terrain.frag` uses it.** When the GPU fills the triangle, it estimates an arrow between the three corners
   by blending their values. [terrain.frag](terrain.frag) receives that arrow as `inNormal` and uses it for lighting.

### How does the next shader know which value it is?

`location` is a numbered connection, like a socket label. `terrain.vert` sends `outNormal` on `VARYING_NORMAL`,
and `terrain.frag` receives `inNormal` on that same location. The names may differ; the number and type must match.

[terrain-interface.glsl](terrain-interface.glsl) names two separate connections:

| Who sends it | Who receives it | Which names to look for |
|---|---|---|
| The C# vertex buffer | The vertex shader's `in` declarations | `ATTR_*` |
| `terrain.vert`'s `out` declarations | `terrain.frag`'s `in` declarations | `VARYING_*` |

Both number position, normal and colour as 0, 1 and 2 here. They are still separate connections: a change on one
does not automatically change the other. When we say **contract**, we mean the agreement about what crosses each connection.

**Try it without changing any code:** find `VARYING_NORMAL` in both files. Which shader writes the value, and which
reads it? Look for `out` and `in`, not just the name of the variable.

If you want to keep going, [From elevation to pixel](../../../docs/shaders/from-elevation-to-pixel.md) follows an
actual Jezero terrain sample. The rest of this page is reference material you can return to later.

## The files

| File | Kind | Runs | What it does here |
|---|---|---|---|
| `terrain.vert` | vertex shader | once per corner of every triangle | Places the corner on screen with the camera's matrix and passes its normal, colour and position on. |
| `shadow.vert` | vertex shader | once per corner, in the shadow pass | Places the corner as the sun sees it, to record depths in the shadow map. It has no fragment shader. |
| `terrain.frag` | fragment shader | for fragments generated when the triangles are drawn | Works out the pixel's colour from the sun, the sky term and the shadow map. |
| `push.glsl` | shared declarations | never on its own | The block of per-frame values the C# code sends, included by the three shaders above with `#include "push.glsl"`. |
| `terrain-interface.glsl` | shared locations | never on its own | `ATTR_*` connects the vertex buffer to the vertex shaders; `VARYING_*` connects the terrain vertex outputs to the fragment inputs. These are independent sets of locations. It also names the shadow-map set and binding. |

## Words used here

- **GLSL 4.50.** The language the files are written in. Each standalone shader starts with `#version 450`. ShaderC compiles GLSL for Vulkan using the
  `GL_KHR_vulkan_glsl` rules, which add things like `layout(push_constant)` and `layout(set = 0, binding = 0)`.
- **`.vert` and `.frag`.** Only a naming habit: the file name ending says which stage the file is for. The C# code
  still tells the compiler the stage (`ShaderKind.VertexShader` or `ShaderKind.FragmentShader`).
- **`push.glsl`.** The single place where the push constants are declared, so the three shaders cannot disagree with
  each other. They can still disagree with the C# side: see [the push block](../../../docs/shaders/from-elevation-to-pixel.md#5-the-push-block-c-and-glsl-side-by-side).
- **ShaderC.** The compiler this app uses to translate GLSL into SPIR-V. ShaderC runs on the CPU; Vulkan loads the result.
- **SPIR-V.** The binary form Vulkan loads. The app passes SPIR-V, not GLSL source, to Vulkan.

## How the app finds and compiles them

1. The build copies only the `.vert`, `.frag` and `.glsl` files next to the executable (see
   `PlanetaryExpeditions.csproj`).
2. At start, before any window opens, `ShaderSources.LoadTerrain` compiles `terrain.vert`, `terrain.frag` and
   `shadow.vert` to SPIR-V with the pinned ShaderC package. `#include` is resolved next to the file that includes it.
3. A missing file or a compile error stops the app with exit code 2 and a message such as
   `terrain.frag:33: error: ...`. Nothing reaches Vulkan.
4. `VulkanRenderer` turns the SPIR-V into shader modules and pipelines.

There is no hot reload: edit, then build and start the app again.

## Add or rename a shader

Keep these three places in sync when changing a shader:

1. **The file**, in `src/PlanetaryExpeditions/shaders`. Start it with `#version 450` and `#include "push.glsl"` if it
   reads the push block. Keep the file map above current.
2. **Source discovery.** `ShaderSources.LoadTerrain` names each file, and `TerrainShaders` holds the results.
   `VulkanRenderer` makes a module and a pipeline from each one.
3. **The test list.** `experiments/shader-check/Program.cs` lists the files it compiles and the lines it breaks on
   purpose. Add the new file to the list, and one broken copy of it if it has a line worth breaking.

Then update the shader row in [the QA plan](../../../docs/qa.md) if the check changed.

## What the checks prove, and what they do not

| Check | Proves | Does not prove |
|---|---|---|
| `dotnet run --project experiments/shader-check`, compile part | The three files are valid GLSL 4.50 for Vulkan, the include is found, and SPIR-V comes out. Needs no GPU. | That the stages agree with one another (checked in the compiled interface row below), that a GPU accepts the pipeline, or that the picture is right. |
| shader-check, `Vertex` layout | The C# `Vertex` has its position, normal and colour at bytes 0, 12 and 24, 36 bytes in all. | That `VulkanRenderer`'s vertex attributes use those numbers. They do (they read `VertexLayout`), but only a review shows it. |
| shader-check, broken copies | Four broken copies are refused, each naming the right file and line, including a mistake inside `push.glsl`. | That every wrong shader is refused. A shader that compiles but draws the wrong thing passes: see [the two mutants](../../../docs/shaders/from-elevation-to-pixel.md#a-mutant-the-compiler-catches-and-one-it-cannot). |
| Compiled shader interface | Reads SPIR-V from all three shaders. Checks the vertex inputs and terrain stage locations/types, the shadow sampler binding, and the matrix, light array and viewport layout against the C# contract. Also rejects valid shaders with a changed location, sampler binding or viewport offset. | Image correctness, transform semantics and live Vulkan resource binding. |
| The app's start-up | The same compile as shader-check, on the files the build shipped. | Anything after compiling. |
| GPU scripts (`Test-Join.ps1`, `Test-TerrainShadow.ps1`, ...) | Pipelines are made and frames are drawn on this machine's GPU and driver. Captures are compared with the raw tiles by Go checks. | Correct Vulkan use in general. No Khronos validation layer is installed, so a mistake this driver tolerates goes unseen. Other GPUs and drivers. |
| Fixed-camera captures before and after a change | Moving the GLSL into files kept the picture: 13 captures matched the earlier build byte for byte, on the author's machine. | That the picture is true to Mars. Ground colour, sky and sun are assumed, as the app's label says. |

## Official references

- [The OpenGL Shading Language, version 4.50](https://registry.khronos.org/OpenGL/specs/gl/GLSLangSpec.4.50.pdf) (Khronos)
- [`GL_KHR_vulkan_glsl`](https://github.com/KhronosGroup/GLSL/blob/main/extensions/khr/GL_KHR_vulkan_glsl.txt): what changes when GLSL targets Vulkan (Khronos)
- [The Vulkan specification](https://registry.khronos.org/vulkan/specs/latest/html/vkspec.html), in particular
  [push constants](https://registry.khronos.org/vulkan/specs/latest/html/vkspec.html#descriptors-push-constants),
  [push constant interface](https://registry.khronos.org/vulkan/specs/latest/html/vkspec.html#interfaces-resources-pushconst),
  [offset and alignment rules](https://registry.khronos.org/vulkan/specs/latest/html/vkspec.html#interfaces-resources-layout),
  [vertex attribute locations](https://registry.khronos.org/vulkan/specs/latest/html/vkspec.html#fxvertex-attrib-location) and
  [matching shader outputs to inputs](https://registry.khronos.org/vulkan/specs/latest/html/vkspec.html#interfaces-iointerfaces-matching)
- [The SPIR-V registry](https://registry.khronos.org/SPIR-V/) (Khronos)
