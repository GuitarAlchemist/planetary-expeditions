# Fictional industrial inspection robots

Original Blender 5.2 procedural modelling source (no external assets), editable exploded part sheet `fictional-robots.blend` and baked engine resource `robot-parts.bin`. The asset is created by this project, not an actual NASA robot or a reconstruction of commercial products.

Regenerate from the repository root using the local Blender installation:

```powershell
& 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe' --background --factory-startup --python experiments/fictional-robots/build_models.py
```

Seven named parts are exported as evaluated Blender triangles with corner normals and linear base colors. Blender X/Y/Z = lateral/forward/up; engine uses lateral/up/forward, so the exporter reverses winding. The binary is embedded by the release and CPU test projects, loading only when the fictional mesh is requested. Full pair: 24,492 vertices / 8,164 triangles; fixed per-frame capacity 24,576. The prior industrial capacity was 16,384. The concept-board detail adds 8,436 vertices; per-frame mapped slot is now 864 KiB (was 576 KiB), no additional buffers or texture reads. The actual GPU frame-time cost is not measured yet. No textures, asset service, or runtime Blender dependency.

Ten original Blender materials include titanium satin, composite, amber coated alloy, brushed alloy/steel proxy, elastomer, opaque optical glass, status panel, cream ceramic-coated armor, small polished chromium-bearing proxy and selective woven carbon composite proxy. The exporter reads the actual Principled node base color, roughness and metallic into material-palette.json; the unchanged mesh carries exact, unique base RGB keys. Every triangle has one known key; the runtime shader maps it to a flat material index. The dedicated Vulkan GGX/Schlick shader uses the existing shadow depth sampler and approximate directional sky/ground fill from the Ingenuity scene-environment model, attenuating direct sun at dusk. No additional geometry or descriptors. The fictional beauty pass alone receives an extra 12-byte per-vertex local-coordinate stream. Original 36-byte position/normal/color buffer, shadow and wireframe pipelines, and terrain/NASA shader resources are unchanged.

This is physically based illustrative shading, not calibrated planetary materials, transparent optical refraction, measured dust, true anisotropic BRDF, or ray-traced reflections. Shader-only procedural microfinish uses Blender custom recipe properties (grain contrast, roughness variation, dust cap and finish type); the Blender viewport itself displays the base Principled inputs, not the full Vulkan procedural finish. No literal graphene weave is claimed. Ground contact still depends on the existing shadow map; no new contact shadow radius was invented. CPU tests verify exact optical parameters and SPIR-V contracts but not GPU aesthetics.

The industrial design uses a low elongated equipment enclosure with no animal head, a flush optical panel, short top lidar, ventilation plates, cream/charcoal relief panels, amber joint seams, cable runs and thin articulated limbs. Original generated concept board used as broad visual guidance; no third-party models or exact replication. Dog torso height increases from 0.79m to 0.95m in the athletic Malinois-inspired silhouette (earlier initial prototype 0.64m); the fore/aft hip/foot spacing is 0.43m and stance lateral spacing 0.32m. The links grow from 0.45/0.47m to 0.50/0.52m by longitudinal scaling of the original Blender rigid mesh; normal inverse scaling remains correct. The same fixed-tick gait, stance timing, speed and world-space contact rule remain. Native poses retain at least 0.107m residual reach (no near-hyperextension). Crawler meshes are byte-identical to the previous concept iteration. The crawler uses a consistent chain of faceted cream protected drive modules with dark corrugated bellows, recessed panels, low compact rubber traction pods and flush integrated optics. Its horizontal path and 0.25m link spacing are unchanged. Vertical centers are now set to 0.16m above support for the pods, with midpoint discrepancy rejection beyond 0.025m; terrain contact remains approximate, not a wheel dynamics model. Geometry is attached to those poses, not imported as a new physics engine. Mars gravity remains outside this kinematic visual proof. Capture opt-in remains PLANETARY_FICTIONAL_ROBOTS_CAPTURE=1 (with --hidden --capture-dir) and the notice must stay visible. No measured NASA scenario is changed.

CPU checks verify full baked silhouettes fit the planned views, actual sole lower vertices preserve the original support plane, exact IK lengths, outward winding, finite geometry, repeatability and 600/600 supported native terrain frames. The actual mesh-to-native-ground minimum for individual crawler modules across these sampled poses is +0.0023 to +0.0030m; no claim of exact full mesh collision or traction physics. A fifth, broadside crawler view joins the original four fixed-tick photos in the same bounded run. Actual GPU appearance requires the planned independent Vulkan capture.

## Mars-oriented microfinishes

The two small polished chrome proxy uses (bearing rings and lens bezels) are distinct from satin titanium and steel-like structural hardware. White/cream coating and restrained amber accents keep optics and access panels legible. Dark woven carbon-fiber appearance is used only on panels, not as a material-property claim about graphene. Rubber and graphite-like composites remain matte. This design is illustrative, not qualified for Mars.

Procedural variation is deterministic, in original part-local metric coordinates (24,492 positions retain exactly the same material phase across moving poses). The beauty shader uses fwidth to smoothly suppress subpixel finishing bands and fabric weave (100/210 cycles per metre). Albedo, roughness and metallic are separately varied within the validated palette gamut; a bounded tangent gradient of up to 80 micrometre illustrative height perturbs the normal by at most 4.6 degrees. Optical faces have zero grain, dust and roughness variation. A mild dust coating changes low local surfaces toward matte dielectric ochre, not a simulated transport/deposition model.

Compared with the prior athletic asset, all 7,860 source positions and normals across seven parts are byte-identical; 840 RGB keys select distinct chrome/carbon materials. GPU geometry remains 24,492 vertices. The extra local-coordinate stream is 288 KiB per frame slot (total 1,152 KiB reserved), no image textures or extra fragment texture descriptors. No measured frame-time claim. The 27 CPU tests include local phase invariance and 90 material-gamut endpoint samples; SPIR-V verifies the local coordinate port and derivative operations.

## Canine morphology, V7

Inspired by the new dog-only original design board, the Blender quadruped has a deep chest/tucked waist, distinct raised 45-degree mechanical neck, separate wedge skull and tapered dark optical muzzle, two upright triangular sensing fins, segmented low tail and distinct rear hock. Fore and rear knee bend directions are opposite to the previous pose; the two-link solver, dimensions, fixed stance contacts and speed remain unchanged. Neck, ears, and tail are articulated-looking rigid parts, not separately actuated dynamics. Rear hock is a kinked lower-link mesh without a third solved joint. Sealed radiative panels replace vent grilles; paws include three armored toe plates. No exposed animal tissue, weapons or logos. The serpent meshes and visual materials are byte-identical to V6.

The pair now uses 25,356 vertices, capped at 25,600. Tests sample 1,200 flat animation frames and 600 native terrain frames, and verify limb centerline separation (>0.204 m observed) and tail vertex distance to limb centerlines (>0.208 m). This is a sampled interference proxy rather than complete mesh collision certification. The raised skull/fin envelope projects 0.374 m above the torso. Actual silhouette recognition at 128 px has not been evaluated by observers.

Two neutral stance views (profile and front three-quarter) join the original five screenshots in one opt-in capture. The dog closeups tighten the existing directional shadow map from 60 m to ~10.03 m for the reference 7-degree Sun, using actual caster geometry and a conservatively bounded ground-plane footprint; CPU verifies its clip coverage. The overview and serpent shadow maps are unchanged. No artificial ambient occlusion or shadow overlay. GPU appearance must be verified separately.

## V8 high-tech armor refinement

The approved canine outline and original pose geometry are preserved. The dog now has a separate rear-thigh shell, thicker actuator armor, beveled fawn shoulder/chest/waist/haunch plates, graphite relief, corrugated neck, layered cheek and brow sensors, segmented tail, paw toe plates, and small amber status lenses including a chest indicator. These lenses add local visible emission only, no scene illumination or bloom. All crawler mesh bytes remain identical to V7 and the ten existing material parameters remain unchanged. Two new dog-only Blender materials provide warmer fawn armor and a small status lens.

The two-robot mesh is now 36,966 vertices / 12,322 triangles with fixed capacity 38,400; the two existing streams reserve 1,800 KiB per frame slot. No new rendering path or texture descriptors. A CPU Blender bake rejects malformed evaluated winding; the experiment confirms 32 checks, including the original stance/IK/reach/contact and frustum constraints. No measured GPU performance claim.

The first seven shots preserve the V7 light/camera plan (overview can recenter from bounds), and the eighth is a deliberately different 35-degree-Sun illustrative design showcase of the same standing pose and camera. Its filename and receipt both distinguish the lighting; no claim that the brighter view is a matched A/B.

## Selectable German Shepherd morphology

The original Malinois remains the default (`PLANETARY_FICTIONAL_DOG_BREED=malinois` or unset).
Select the separate original Blender model with
`PLANETARY_FICTIONAL_DOG_BREED=german-shepherd`, together with the existing explicit
live/still/video fictional enable flag. Unknown values fail before startup, and a breed
selection alone does not enable the fictional exhibit. The dog notice and capture
receipt identify the alternate breed.

The additional editable `german-shepherd.blend` and dog-only
`german-shepherd-parts.bin` are generated independently:

```powershell
& 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe' --background --factory-startup --python-exit-code 1 --python experiments/fictional-robots/build_models.py -- --german-shepherd
```

The generator reuses the authored canine engineering parts, giving the German
Shepherd a broader chest, longer body, black saddle/haunch panels, more substantial
muzzle, shorter erect sensor fins, more pronounced thigh armor and longer tail.
The slight croup drop (4.4 cm between the fore and rear hip mounting levels) is
not an exaggerated anatomical slope. No external assets or design replica.

The original Malinois Blender/binary/palette files are unchanged. Both breeds
share the fixed gait, foot contact logic, PBR pipeline, and single shared serpent
mesh; no differential physical dynamics are claimed. The German Shepherd torso is
0.547m wide and 1.280m long vs 0.468m/1.133m, with body center at 0.99m and
0.53/0.55m IK links. Native 600/600 frames passed, stance support error zero,
minimum reach reserve 0.105m. All 600 matched ticks prove default and explicit
Malinois vertices/coordinates equal and the alternate serpent vertices and local
coordinates equal. All eight still camera plans and 120 German Shepherd video
poses were checked; fixed video shadow map radius 5.20m. Actual visuals and
dynamics remain unmeasured until an independent GPU capture.

### Distinct shepherd silhouette, revision 2

The dog-only original breed board guided a more distinct German Shepherd:
a deeper structural chest and fuller abdomen, dark charcoal saddle shell
and flank panels, voluminous rear haunches, wider armored head and muzzle,
stronger low neck, compact erect sensor fins, thicker leg covers, broad
paw plates and a new six-segment wide mechanical blade tail. The Malinois
artifact and shared serpent remain unchanged.

Actual local torso dimensions are 1.416m long / 0.594m wide vs the Malinois
1.133m / 0.468m. Shoulder/croup mount drop is a moderate 0.06m across
the longer torso. Body center 0.97m; two links 0.54/0.56m. Both native
patrol, run and natural-walk tests remain supported 600/600, shared
serpent unchanged. Updated label names the German Shepherd rather than
generic quadruped. GPU appearance still requires a capture.

### Sleek long serpent concept (independent opt-in style)

Set `PLANETARY_FICTIONAL_SNAKE_STYLE=sleek` alongside `PLANETARY_FICTIONAL_SNAKE_GAIT=fast`
for an 18-link, 4.5m centreline inspection crawler. The classic look remains default;
style is independent of gait, breed, capture and live exhibit controls. No NASA
actor changes, no dynamics or speed changes. `snake_style` is included in still/video
receipts, and unknown style values are rejected before rendering.

Original Blender 5.2 source `build_sleek_snake.py` writes an independent editable
`sleek-snake.blend` and embedded `sleek-snake-parts.bin`. Material IDs exactly reuse
the existing authored 12-role PBR palette (titanium shell, woven carbon proxy, brushed
alloy shoe, dark protected bellows, recessed opaque optical lens, amber status
markers). No external assets or textures. The narrow swept faceted shield, taper,
protected shoe and elongated raked ceramic/metal optical head establish a distinct
civilian expedition silhouette. Dark central joint pins occupy the separation gaps;
no collision dynamics, material qualification, laser or functional lamp claim.

The renderer retains each original snake node/track and only scales/places the new
rigid link geometry; the local skid bottom plane stays at -0.157m even when rear
height decreases. The initial width 0.146m narrows to 0.061m at the tail; tapered
height and small axial gaps are visually articulated. 696 vertices per link,
84 per joint pin, 840 head. On 600/600 native Jezero ticks with 18 links, exact dog
vertex-prefix and snake node replay, 39,786/45,056 total vertices, actual terrain
skid clearance 1.7–3.6mm. Separating-plane witnesses from actual transformed mesh
vertices at every pose: adjacent link/pin gaps >=4.2mm, head gap >=18.0mm;
non-neighbor conservative vertex-enclosing sphere gaps >=158.0mm. This is a
sampled geometry witness, not a general collision solver. The 120-frame tracked
video preflight and still views pass using existing cameras/shadow envelope (7.81m).

CPU check: `WalkCameraCheck --sleek-snake <jezero-landing.json>`.
No GPU capture executed in this prototype lane.

Publication note: editable `.blend` files are reproducible local outputs,
not versioned here; Blender embeds author-machine paths in its container.
Run the corresponding headless Blender script locally to regenerate them.
The checked-in original runtime triangle bundles contain geometry/material
roles only and do not need Blender to run. No downloaded reference data is included.
