"""Opt-in physical-scale Lego normal-slope coupon in the real Jezero renderer.

The original executable, live caches, height mesh, and shader sources are
read-only. A private copied runtime and texture expose the candidate.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import runpy
import shutil
import subprocess

import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = Path(__file__).parent
TILE = runpy.run_path(str(HERE / "proto-sol3-spectrum-tile.py"))
RECEIPT = "eb2d4d158e59657a379d0c976d74954a2e27b0be4118cd39ef6c79229c106364"
SIZE = 512
CENTER = (-8.284713745117188, 12.061604499816895)
GROUND_UP = 0.21423908498818178
DATA = "jezero-soil-data.rgba"


def sha(data):
    return hashlib.sha256(data).hexdigest()


def bake(original, height, dx, dy):
    """Pack periodic metric derivatives in unused G/B channels of dust only.

    Two 256-sample repeats cover the 512 texture. Mip slopes are block averages
    of the unquantized derivatives, not derivatives of quantized heights.
    R/A on dust, and every channel of basalt, must be unchanged.
    """
    sx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) / (2 * dx)
    sz = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) / (2 * dy)
    slopes = np.tile(np.stack([sx, sz], axis=-1), (2, 2, 1))
    if not np.isfinite(slopes).all() or abs(slopes).max() > 1:
        raise ValueError("Slope outside signed encoding")
    expected = sum(2 * (SIZE >> m)**2 * 4 for m in range(10))
    if len(original) != expected:
        raise ValueError("Unexpected local soil payload format")
    packed = bytearray(original)
    offset = 0
    for mip in range(10):
        edge = SIZE >> mip
        size = 2 * edge * edge * 4
        pixels = np.frombuffer(packed, dtype=np.uint8, offset=offset, count=size).reshape(2, edge, edge, 4)
        old = np.frombuffer(original, dtype=np.uint8, offset=offset, count=size).reshape(pixels.shape)
        encoded = np.rint(128 + 127 * slopes).astype(np.uint8)
        pixels[0, :, :, 1:3] = encoded
        decoded = (encoded.astype(float)-128)/127
        assert np.max(abs(decoded-slopes)) <= 0.5/127 + 1e-12
        assert np.array_equal(pixels[0, :, :, (0, 3)], old[0, :, :, (0, 3)])
        assert np.array_equal(pixels[1], old[1])
        if edge > 1:
            slopes = slopes.reshape(edge//2, 2, edge//2, 2, 2).mean(axis=(1, 3))
        else:
            assert np.array_equal(encoded, [[[128, 128]]])
        offset += size
    return bytes(packed), float(np.sqrt((sx*sx+sz*sz).mean())), float(abs(np.stack([sx,sz])).max())


def shader_variant(source, dx, dy, phase_mix=False):
    """Replace only the overlapping finest relief band on dusty ground.

    The existing shader receives metric world coordinates, and already
    preserves the mesh/geometry, depth, shadow map and albedo. The local
    patch fades smoothly to zero, with no modification on gravel-heavy soil.
    """
    marker = "    Stones stones = Stones(0.0, 0.5, vec2(0.0), 1.0);"
    if source.count(marker) != 1:
        raise ValueError("Local soil shader insertion point changed")
    extra = f"""
    // Experimental Lego slopes: one source sample is one physical dx/dz;
    // two repeats baked into the 512px payload, mipfiltered in slope space.
    vec2 legoUv = p / vec2({512*dx:.12f}, {512*dy:.12f});
    vec2 legoSlope = (255.0 * textureGrad(groundSurface, vec3(legoUv, 0),
        dFdx(legoUv), dFdy(legoUv)).gb - 128.0) / 127.0;
    float legoWeight = (1.0 - gravel) * (1.0 - smoothstep(0.8, 1.5,
        length(p - vec2({CENTER[0]:.9f}, {CENTER[1]:.9f}))));
    vec2 replacedFine = 0.0013 * rough * turnedBand(p, vec2(0.17, 0.98),
        vec2(2.3, -6.1), footprint, 0.017).yz;
    slope += legoWeight * (legoSlope - replacedFine);

"""
    if phase_mix:
        # One unwarped metric tile per nearby phase; continuous bilinear
        # crossfade breaks the obvious repeated grid without frequency scaling.
        sampling = f"""
    vec2 legoScale = vec2({512*dx:.12f}, {512*dy:.12f});
    vec2 legoUv = p / legoScale;
    vec2 legoDx = dFdx(legoUv), legoDy = dFdy(legoUv);
    vec2 phaseGrid = p / 0.075;
    ivec2 phaseCell = ivec2(floor(phaseGrid));
    vec2 phaseBlend = smoothstep(vec2(0.0), vec2(1.0), fract(phaseGrid));
    vec2 legoSlope = vec2(0.0);
    for (int iy = 0; iy <= 1; ++iy)
        for (int ix = 0; ix <= 1; ++ix)
        {{
            ivec2 id = phaseCell + ivec2(ix, iy);
            vec2 phase = vec2(mineralTone(id + ivec2(217, 17)),
                              mineralTone(id + ivec2(93, 151)));
            vec2 w = mix(1.0 - phaseBlend, phaseBlend, vec2(ix, iy));
            vec2 g = (255.0 * textureGrad(groundSurface, vec3(legoUv + phase, 0),
                legoDx, legoDy).gb - 128.0) / 127.0;
            legoSlope += (w.x * w.y) * g;
        }}
"""
        start = extra.index("    vec2 legoUv")
        end = extra.index("    float legoWeight")
        extra = extra[:start] + sampling + extra[end:]
        extra = extra.replace("    slope += legoWeight * (legoSlope - replacedFine);", "")
        stone_marker = "    slope = mix(slope, stones.slope + 0.8 * slope, stones.cover);"
        if source.count(stone_marker) != 1:
            raise ValueError("Painted-stone seam changed")
        source = source.replace(stone_marker, stone_marker +
            "\n    // Keep painted stone normals unchanged at full coverage.\n" +
            "    slope += (1.0 - stones.cover) * legoWeight * (legoSlope - replacedFine);")
    return source.replace(marker, extra + marker)


def capture(exe, assets, terrain, out, name, scene, view):
    folder = out / name
    folder.mkdir()
    scene_path, view_path = folder / "scene.json", folder / "view.json"
    scene_path.write_text(json.dumps(scene))
    view_path.write_text(json.dumps(view))
    env = {k: v for k,v in os.environ.items() if not k.upper().startswith("PLANETARY_")}
    env.update(PLANETARY_ROBOT_ASSETS=str(assets), PLANETARY_ROBOT_VIEW="pair",
               PLANETARY_LOCAL_SOIL="1", PLANETARY_SKY_STUDY="1", PLANETARY_ATMOSPHERE="1")
    argv = [str(exe), str(scene_path), "--terrain", str(terrain/"jezero-landing.json"),
            "--neighbor", str(terrain/"jezero-landing-south.json"),
            "--distant", str(terrain/"jezero-ctx-distant.json"),
            "--view", str(view_path), "--hidden", "--seconds", "2",
            "--capture-dir", str(folder/"captures")]
    run = subprocess.run(argv, cwd=exe.parent, env=env, capture_output=True, text=True,
                         timeout=90)
    (folder/"run.log").write_text(run.stdout+"\n"+run.stderr, encoding="utf-8")
    picture = folder/"captures"/"01-applied.png"
    if run.returncode or not picture.is_file() or "LOCAL SOIL:" not in run.stdout or "GPU type DiscreteGpu" not in run.stdout:
        raise RuntimeError(f"{name} failed: {run.returncode}, see {folder/'run.log'}")
    return picture


def verify_controls(exe, candidate_exe, assets, candidate_assets, terrain, out):
    """Negative GPU controls: unused data channels and a camera outside patch."""
    near = out/"near-off"
    scene = json.loads((near/"scene.json").read_text())
    view = json.loads((near/"view.json").read_text())
    # Replacing the unused channels without the shader must be invisible.
    data_only = capture(exe, candidate_assets, terrain, out, "data-only", scene, view)
    original = near/"captures"/"01-applied.png"
    assert sha(data_only.read_bytes()) == sha(original.read_bytes())
    # Point down in a disjoint area eight metres away, outside 1.5m patch.
    view["candidate_camera_enu_m"][0] += 8
    view["candidate_camera_enu_m"][2] = GROUND_UP + 1.70
    view["candidate_unit_axis_enu"] = [0.08, 0.18, -1]
    v0 = capture(exe, assets, terrain, out, "outside-off", scene, view)
    v1 = capture(candidate_exe, candidate_assets, terrain, out, "outside-on", scene, view)
    assert sha(v0.read_bytes()) == sha(v1.read_bytes())
    return {"data_only_exact": True, "outside_patch_exact": True,
            "outside_sha": sha(v0.read_bytes())}

def make_board(pairs, out):
    font=ImageFont.truetype("segoeui.ttf", 24)
    small=ImageFont.truetype("segoeui.ttf", 18)
    card=Image.new("RGB", (1400, 95+485*len(pairs)), (20,27,34))
    d=ImageDraw.Draw(card)
    d.text((20,12), "Jezero | Physical-scale synthetic Lego microrelief", font=font, fill="white")
    d.text((20,47), "Actual Vulkan captures. Same camera, mesh, Sun and colour. Only local shading slopes change.", font=small, fill="white")
    for i,(label, before, after) in enumerate(pairs):
        y=95+i*485
        d.text((20,y), f"{label} — original", font=small, fill="white")
        d.text((710,y), f"{label} — Lego metric slope", font=small, fill="white")
        for j,path in enumerate((before,after)):
            with Image.open(path) as im:
                im=im.convert("RGB")
                # Same unobscured central crop; no interpolated amplification.
                w,h=im.size
                crop=im.crop((int(.12*w),int(.17*h),int(.88*w),int(.93*h)))
                crop.thumbnail((670,450), Image.Resampling.LANCZOS)
                card.paste(crop,(20+690*j,y+29))
    card.save(out/"compare.png")


def main():
    p=argparse.ArgumentParser()
    for name in ("receipt","exe","assets","terrain","out"):
        p.add_argument("--"+name,type=Path,required=True)
    p.add_argument("--phase-mix", action="store_true")
    a=p.parse_args()
    a.receipt,a.exe,a.assets,a.terrain,a.out=(x.resolve() for x in (a.receipt,a.exe,a.assets,a.terrain,a.out))
    if sha(a.receipt.read_bytes()) != RECEIPT:
        raise ValueError("Frozen Sol3 spectrum receipt mismatch")
    row=json.loads(a.receipt.read_text())["rows"][1]
    assert row["calibration"]=="S1-soil-dominant"
    recipe=row["recipe"]
    dx,dy=recipe["dx"],recipe["dy"]
    height=TILE["replay"](recipe,43)
    assert sha(height.astype("<f8").tobytes())==row["tile_sha256"]
    original=(a.assets/DATA).read_bytes()
    packed,slope_rms,slope_max=bake(original,height,dx,dy)
    a.out.mkdir(parents=True,exist_ok=False)
    runtime=a.out/"candidate-runtime"
    assets=a.out/"candidate-assets"
    shutil.copytree(a.exe.parent,runtime)
    shutil.copytree(a.assets,assets)
    candidate_exe=runtime/a.exe.name
    shader=runtime/"shaders"/"pilot"/"local-soil.glsl"
    old_shader=shader.read_text(encoding="utf-8")
    shader.write_text(shader_variant(old_shader,dx,dy,a.phase_mix),encoding="utf-8")
    (assets/DATA).write_bytes(packed)
    assert sha(candidate_exe.read_bytes())==sha(a.exe.read_bytes())
    assert sha((a.assets/DATA).read_bytes())==sha(original)
    # Low and standing camera; same known local ground elevation reference.
    poses=[("near",0.32,[.08,.18,-1]),("walk",1.70,[.08,.35,-1])]
    results=[];pairs=[]
    for name,height_m,axis in poses:
        view={"activation":"provisional local relief coupon, not NASA camera",
              "candidate_camera_enu_m":[CENTER[0],-CENTER[1],GROUND_UP+height_m],
              "candidate_unit_axis_enu":axis,"approximate_linear_fov_deg":[56,42],
              "pixel_dimensions":[1920,1440]}
        scene={"Schema":1,"Sun":{"Azimuth":280,"Elevation":20},"Marker":{"East":9999,"North":9999}}
        before=capture(a.exe,a.assets,a.terrain,a.out,name+"-off",scene,view)
        after=capture(candidate_exe,assets,a.terrain,a.out,name+"-on",scene,view)
        repeat=capture(candidate_exe,assets,a.terrain,a.out,name+"-on-repeat",scene,view)
        x,y=np.asarray(Image.open(before).convert("RGB")),np.asarray(Image.open(after).convert("RGB"))
        diff=np.abs(x.astype(np.int16)-y.astype(np.int16))
        assert x.shape==y.shape and sha(after.read_bytes())==sha(repeat.read_bytes())
        results.append({"pose":name,"changed_pixels":int(np.any(diff,axis=-1).sum()),"pixels":int(x.shape[0]*x.shape[1]),
                        "mean_abs_rgb":float(diff.mean()),"max_abs_rgb":int(diff.max()),
                        "off_sha":sha(before.read_bytes()),"on_sha":sha(after.read_bytes()),"repeat_exact":True})
        pairs.append((name,before,after))
        print(results[-1],flush=True)
    make_board(pairs,a.out)
    controls=verify_controls(a.exe,candidate_exe,a.assets,assets,a.terrain,a.out)
    assert sha((a.assets/DATA).read_bytes())==sha(original)
    receipt={"status":"HOLD","phase_mix":a.phase_mix,"source_receipt_sha":RECEIPT,"seed":43,"dx_m":dx,"dz_m":dy,
             "tile_m":[256*dx,256*dy],"height_rms_m":float(height.std()),"slope_rms":slope_rms,
             "slope_max_abs":slope_max,"original_data_sha":sha(original),"variant_data_sha":sha(packed),
             "source_exe_sha":sha(a.exe.read_bytes()),"variant_shader_sha":sha(shader.read_bytes()),
             "runs":results,"negative_controls":controls,"limits":"Opt-in scratch runtime, no promotion, geometric spectrum synthetic. Shading normal only, local scope sampled outside patch, no complete independent mask, no temporal or performance proof, no claim of actual NASA material."}
    (a.out/"receipt.json").write_text(json.dumps(receipt,indent=2))
    print(json.dumps(receipt,indent=2))


if __name__=="__main__":
    main()
