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

[TerrainShaderContract.props](TerrainShaderContract.props) names the slots used by two separate connections:

| Who sends it | Who receives it | Which names to look for |
|---|---|---|
| The C# vertex buffer | The vertex shader's `in` declarations | `ATTR_*` |
| `terrain.vert`'s `out` declarations | `terrain.frag`'s `in` declarations | `VARYING_*` |

Both number position, normal and colour as 0, 1 and 2 here. They are separate connections, but this project chooses the same ordering for both and generates it from one list. When we say **contract**, we mean the agreement about what crosses each connection.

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
| `TerrainShaderContract.props` | source of truth | at build time | Lists slot numbers and the fields C# sends. The build writes C# and GLSL from this list. |
| `terrain-contract.glsl` | generated include | never on its own | Gives the shaders their named slots and declares the small block of data sent by C#. |
| `terrain-label.glsl` | hand-written shared include | never on its own | Identifies label vertices. All three stages agree that labels use a zero normal; they place them in pixels, skip lighting, and skip shadow casting. |
| [`slang/`](slang/README.md) | opt-in Slang modules | same stages as `terrain.vert` and `terrain.frag` | The same terrain shaders in Slang. Off by default; the GLSL is the reference. |

Start with the stage files for the rendering flow. Open the generated contract only to inspect the C# ↔ GLSL layout; edit `TerrainShaderContract.props` to change it. Open `terrain-label.glsl` for the rendering convention shared across the three stage files.

## Words used here

- **GLSL 4.50.** The language the files are written in. Each standalone shader starts with `#version 450`. ShaderC compiles GLSL for Vulkan using the
  `GL_KHR_vulkan_glsl` rules, which add things like `layout(push_constant)` and `layout(set = 0, binding = 0)`.
- **`.vert` and `.frag`.** Only a naming habit: the file name ending says which stage the file is for. The C# code
  still tells the compiler the stage (`ShaderKind.VertexShader` or `ShaderKind.FragmentShader`).
- **Push constants.** A small block of values C# sends for drawing. Here it contains the camera matrix,
  three light vectors and the viewport (the drawing area's width and height). See [the byte layout](../../../docs/shaders/from-elevation-to-pixel.md#5-the-push-block-c-and-glsl-side-by-side).
- **ShaderC.** The compiler this app uses to translate GLSL into SPIR-V. ShaderC runs on the CPU; Vulkan loads the result.
- **SPIR-V.** The binary form Vulkan loads. The app passes SPIR-V, not GLSL source, to Vulkan.

## How the app finds and compiles them

1. The build generates C#, GLSL and an experimental HLSL header in `obj`. It compiles the C# and copies the
   GLSL include and shader sources beside the executable. It does not ship the HLSL header.
2. At start, before any window opens, `ShaderSources.LoadTerrain` compiles `terrain.vert`, `terrain.frag` and
   `shadow.vert` to SPIR-V with the pinned ShaderC package. `#include` is resolved next to the file that includes it.
3. A missing file or a compile error stops the app with exit code 2 and a message such as
   `terrain.frag:33: error: ...`. Nothing reaches Vulkan.
4. `VulkanRenderer` turns the SPIR-V into shader modules and pipelines.

There is no hot reload: edit, then build and start the app again.

## Change the contract

Open **TerrainShaderContract.props**, not the files in `obj`. For example, the `Normal` row supplies location 1 to C#
and to the GLSL names `ATTR_NORMAL` and `VARYING_NORMAL`. There is no second number to edit. The same file defines
the byte positions and types of the fields sent in `TerrainPush`. Only its constructor, which provides the values,
is handwritten in C#.

From the repo root run `dotnet run --project experiments/shader-check`. It builds its own copy of both generated
files, compiles the shaders and checks the resulting SPIR-V against C#. It also checks that a deliberately broken
copy is rejected. This does not examine the picture. For a change in how data is used (not just where it goes),
compare the rendered view too.


The build stops before compiling C# if a slot is duplicated or a push field uses an unsupported type, overlaps
another field, has a misaligned byte offset, or exceeds the 128-byte budget. Edit the contract, then regenerate.

**HLSL is an output, not a new renderer.** The same contract also produces `terrain-contract.hlsli` in `obj`: the
vertex inputs, values passed to the next stage, named resource slots and push block. It targets the Vulkan syntax
described in the [DXC SPIR-V reference](https://github.com/microsoft/DirectXShaderCompiler/blob/main/docs/SPIR-V.rst).
The application still runs GLSL. Before using an HLSL shader, compile it with DXC to SPIR-V and verify its interface
and rendered image; generation by itself does not prove that the HLSL compiler accepts it. The [QA gap register](../../../docs/qa.md#record-what-the-checks-do-not-prove) records the remaining check.


## Add or rename a shader

Keep these three places in sync when changing a shader:

1. **The file**, in `src/PlanetaryExpeditions/shaders`. Start it with `#version 450` and `#include "terrain-contract.glsl"` if it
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
| shader-check, broken copies | Four broken copies are refused, each naming the right file and line, including a mistake inside the generated include. | That every wrong shader is refused. A shader that compiles but draws the wrong thing passes: see [the two mutants](../../../docs/shaders/from-elevation-to-pixel.md#a-mutant-the-compiler-catches-and-one-it-cannot). |
| Compiled shader interface | Reads SPIR-V from all three shaders. Checks the vertex inputs and terrain stage locations/types, the shadow sampler binding, and the matrix, light vectors and viewport layout against the C# contract. Also rejects valid shaders with a changed location, sampler binding or viewport offset. | Image correctness, transform semantics and live Vulkan resource binding. |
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
