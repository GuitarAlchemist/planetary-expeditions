# The terrain shaders in Slang (opt-in)

`terrain.slang` is `terrain.vert`, `terrain.frag` and the moon variant of `terrain.frag`, written in
[Slang](https://docs.shader-slang.org/). **The GLSL is the reference and stays the default.** `shadow.vert` and everything
in `pilot/` are still GLSL only.

```
dotnet build src/PlanetaryExpeditions -c Release -p:SlangCompiler=C:\path\to\slangc.exe
$env:PLANETARY_SLANG_TERRAIN = '1'
```

Without `SlangCompiler` the build does nothing new. With it, `SlangShaders.targets` writes one SPIR-V file per entry point
beside the app. The app loads no Slang library. If the variable is 1 and a file is missing, the app stops; it does not go
back to GLSL in silence.

| File | What it holds |
|---|---|
| `terrain_contract.slang` | The generated `terrain-contract.hlsli`, the shadow map and the label rule. No slot number is written by hand. |
| `ground_detail.slang` | `IGroundDetail`, the one place where terrain variants may differ, and `PlainGround`. |
| `moon_ground.slang` | `MoonGround`: `moon-ground-detail.glsl`, operation for operation. |
| `terrain.slang` | The entry points `terrainVertex`, `terrainFragment` and `moonFragment`. |

**A variant is a type.** In GLSL the moon variant is made by replacing three pieces of `terrain.frag`'s text. Here
`shadeAirless<Detail : IGroundDetail>` takes `PlainGround` or `MoonGround`, much like a C# generic with a constraint. The
compiler refuses a variant with a wrong signature, and no run-time branch is left.

**While both exist, change both.** Then run, from a build given `SlangCompiler`:

```
dotnet run --project experiments/shader-check -p:SlangCompiler=<slangc> -- --slang-terrain <slangc> src/PlanetaryExpeditions/shaders/slang <obj>/terrain-contract.hlsli
```

It compares what Vulkan sees (locations, set and binding, push offsets, matrix layout, capabilities, kind of texture read)
and compiles six broken copies that must be refused. It says nothing about the picture: compare captures for that.
