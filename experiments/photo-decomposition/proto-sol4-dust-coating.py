"""Bounded real Vulkan comparison: patchy dust coating on existing Sol4 rocks.
The source mesh, camera, light, fine relief and data remain fixed.
"""
import argparse
from importlib import import_module
import json
from pathlib import Path
import shutil
import numpy as np
from PIL import Image, ImageDraw, ImageFont

base = import_module("proto-sol4-spectral-tint")


def make_candidate(stock):
    anchor = "    color = mix(color, 1.10 * GROUND_COLOR, dusty);"
    if stock.count(anchor) != 1:
        raise ValueError("Unexpected RockLook coating")
    # Coherent deposits at two sizes, filtered by the existing pixel footprint.
    # Zero-centred perturbation, bounded coverage, no normal or geometry change.
    patch = """    float deposit = rockGrain(vPos + vec3(11.3, 4.7, -2.1), footprint, 0.092).x;
    dusty = clamp(dusty + 0.42 * deposit + 0.12 * patches, 0.05, 0.78);
"""
    return stock.replace(anchor, patch + anchor)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for arg in ("exe", "terrain", "assets", "prior", "target", "out"):
        p.add_argument("--" + arg, type=Path, required=True)
    a = p.parse_args()
    prior = json.loads((a.prior / "receipt.json").read_text())
    target = json.loads((a.target / "receipt.json").read_text())
    source = a.exe.resolve().parent / "shaders/pilot/local-soil.glsl"
    for path,key in ((a.exe,"exe_sha"), (source,"original_shader_sha"),
        (a.terrain,"terrain_descriptor_sha"), (a.terrain.with_suffix(".f32"),"terrain_payload_sha"),
        (a.assets/"jezero-soil-albedo.rgba","asset_albedo_sha"), (a.assets/"jezero-soil-data.rgba","asset_data_sha")):
        if base.sha(path) != prior[key] or prior[key] != target[key]:
            raise ValueError("Input differs: "+key)
    out = a.out.resolve()
    out.mkdir(parents=True,exist_ok=False)
    runtime = out/"runtime"
    shutil.copytree(a.exe.resolve().parent,runtime)
    shader = runtime/"shaders/pilot/local-soil.glsl"
    stock = source.read_text(encoding="utf-8")
    candidate = make_candidate(stock)
    ground_anchor = "vec3 material = mix(dustColor, sandColor, 0.85 * gravel);"
    if candidate.count(ground_anchor) != 1: raise ValueError("Unexpected ground")
    mutant = candidate.replace(ground_anchor,ground_anchor+"\n    material *= 0.90;")
    cases = (("targeted-rock-group",a.target,"Targeted slab closeup"),
             ("sol4-foreground",a.prior,"Held-out overview"))
    report = {"status":"HOLD","experiment":"illustrative patchy dust, not measured coating",
              "baseline_sha":base.sha(source),"reference_receipts":[base.sha(a.prior/"receipt.json"),base.sha(a.target/"receipt.json")],"poses":{}}
    board = Image.new("RGB",(1620,100+640*len(cases)),(20,24,32))
    draw = ImageDraw.Draw(board)
    title=ImageFont.truetype("segoeui.ttf",25)
    label=ImageFont.truetype("segoeui.ttf",19)
    draw.text((12,8),"Jezero | Coherent dust deposits on rock surfaces",font=title,fill="white")
    draw.text((12,42),"Same geometry, light and camera. Illustrative material experiment; no measured albedo or dust coverage.",font=label,fill="white")
    for i,(slug,root,caption) in enumerate(cases):
        view=(root/(slug+"-view.json")).resolve()
        scene=(root/"scene.json").resolve()
        images,runs={},{}
        for name,code,mode in (("before",stock,"1"),("after",candidate,"1"),
          ("before-repeat",stock,"1"),("after-repeat",candidate,"1"),
          ("mask",stock,"mask"),("mutant",mutant,"1")):
            images[name],runs[name]=base.run(out,runtime/a.exe.name,shader,code,mode,view,scene,a.terrain.resolve(),a.assets.resolve(),slug,name)
        result=base.compare(images)
        previous=np.asarray(Image.open(root/slug/"before"/"01-applied.png").convert("RGB"))
        result["historical_baseline_exact"]=bool(np.array_equal(images["before"],previous))
        result["mesh_unchanged"]=len({r["mesh_log"] for r in runs.values()})==1
        if not result["historical_baseline_exact"] or not result["mesh_unchanged"]:result["gate"]="FAIL"
        report["poses"][slug]={**result,"view_sha":base.sha(view),"runs":runs}
        y=85+640*i
        for j,(title_text,key) in enumerate((("Existing RockLook","before"),("Patchy dust candidate","after"))):
            x=10+810*j
            draw.text((x,y),caption+" | "+title_text,font=label,fill="white")
            frame=Image.fromarray(images[key]); frame.thumbnail((800,600))
            board.paste(frame,(x,y+30))
        draw.text((10,y+625),f'{result["changed_pixels"]:,} changed | {result["outside_mask"]} outside mask | {result["gate"]}',font=label,fill="white")
    name=out/"dust-coating-board.png";board.save(name)
    report["board_sha"]=base.sha(name)
    (out/"receipt.json").write_text(json.dumps(report,indent=2))
    print(json.dumps({k:{n:v for n,v in r.items() if n!="runs"} for k,r in report["poses"].items()},indent=2))


if __name__=="__main__":
    main()
