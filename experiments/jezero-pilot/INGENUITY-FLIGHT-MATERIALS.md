# Authentic source Ingenuity material routing in the virtual flight scene (HOLD)

The prior interactive `robotView=drone` path uses vertex colours and the
instanced terrain shader. Even when `PLANETARY_ROBOT_MATERIALS=scene-env`
is present, the material exhibit is selected only for `pair` or the
material-reference views. The telescope changes the camera/view, not the
material branch. Zoom makes missing source texture detail, particularly
the solar panel and metal/foil, obvious.

For the future Vulkan A/B set all four environment variables explicitly:
`PLANETARY_ROBOT_VIEW=drone`, `PLANETARY_ROBOT_MATERIALS=scene-env`,
`PLANETARY_FLIGHT_INSTANCED=1`, `PLANETARY_INGENUITY_FLIGHT_PBR=1`.
Absent the last opt-in, the original path is selected; the eye/FOV,
shadow and texture shader sources for existing modes are unchanged.

The parked material draw is the existing source-based PBR exhibit.
In flight, the three local material meshes use the same part transforms,
pose buffers, camera and frame sampling as the original instance
shadow/wireframe draws. The new vertex shader transports the UV and
flat material ID while applying the shared flight-pose transform. The
existing fragment shader and its 512px source textures, mip chains,
roughness/metal maps, normal maps and six-layer illustrative environment
are reused without modification. It never overlays the parked model on
the moving one. No new texture detail or geometry is generated.

The actual existing local asset has 27,372 vertices (14,736 body/legs,
6,366 and 6,270 rotors). All positions and normals match the original
instanced local meshes exactly; ten source layers, including chopper_sp
(solar material), foil_silver, blades, gold and aluminum, are present;
the diagnostic swatch is prohibited. Each part has the exact same source
order. The payload is derived from the original NASA GLB using the
existing bake pipeline; this is not a calibrated reflectance measurement.

CPU witness:
```text
dotnet run --project experiments/walk-camera -c Release -- --flight-pbr <original-robot-assets> <terrain-json>
dotnet run --project experiments/shader-check -c Release
dotnet run --project experiments/demo-dsl -c Release
dotnet build src/PlanetaryExpeditions -c Release
```

GPU still HOLD: first compare a parked close view; then use the same fixed
drone recipe, camera/ticks, exposure and pose to compare in flight. Compare
with the source material exhibit, check no double-draw on the old parked
location, shadow and off-target pixel invariance, motion, glints, and GPU
cost. Near and oblique source detail may still be limited by mip filtering,
scene resolution, and the original mesh. No proof of visual quality or
pixel equality is claimed by the CPU test.

For the rover, the existing wheels and the single named Body mesh are
already on separate source-based paths. Other metallic hardware remains
legacy vertex colours. In particular the original GLB specifies opaque
constant aluminum, gunmetal and grey_brushed separately from the
`foil_orange` normal-textured group and gold trim. Source defaults are not
lab measurements; do not infer metal from pale vertex RGB, and do not
change the explicitly dielectric Body panel named aluminum_r. Those
other rover meshes need their own pinned source material coverage.
