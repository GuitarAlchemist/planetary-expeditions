"""Same-binary Vulkan comparison of recessed cap fractures on fixed Sol4 rocks."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess

import numpy as np
from PIL import Image, ImageDraw, ImageFont


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def run(exe, terrain, assets, prior, slug, out, name, enabled, mask, no_shadows=False, cap_style="legacy", weathered_sides=False):
    output = out / slug / name
    output.mkdir(parents=True)
    env = {k:v for k,v in os.environ.items() if not k.upper().startswith("PLANETARY_")}
    env.update(PLANETARY_ROBOT_ASSETS=str(assets),PLANETARY_ROBOT_VIEW="pair",
        PLANETARY_ROBOT_HUD="0",PLANETARY_LOCAL_SOIL="1",PLANETARY_FOREGROUND_ROCKS="1",
        PLANETARY_ROCK_PATCH="sol4",PLANETARY_RELIEF_PEBBLES="1",
        PLANETARY_PEBBLE_SHAPES="families",PLANETARY_ROCK_LOOK="mask" if mask else "1",
        PLANETARY_FRACTURED_FACES="1" if enabled else "0", PLANETARY_ROCK_CAP_STYLE=cap_style, PLANETARY_WEATHERED_SIDES="1" if weathered_sides else "0")
    argv = [str(exe),str(prior/"scene.json"),"--terrain",str(terrain),
            "--view",str(prior/(slug+"-view.json")),"--hidden","--seconds","2","--capture-dir",str(output)]
    if no_shadows: argv.append("--no-shadows")
    p = subprocess.run(argv,cwd=exe.parent,env=env,text=True,capture_output=True,timeout=60)
    log = p.stdout+"\n"+p.stderr
    (output/"run.log").write_text(log,encoding="utf-8")
    png=output/"01-applied.png"
    if p.returncode or not png.exists() or "GPU type DiscreteGpu" not in log or "ROCK PATCH SOL4" not in log:
        raise ValueError(f"{slug}/{name}: {p.returncode} {log[-1000:]}")
    expected = "12157 triangles" if weathered_sides else ("12191 triangles" if cap_style == "nonradial" else ("13613 triangles" if enabled else "11935 triangles"))
    mesh = next(line for line in log.splitlines() if "ROCK PATCH SOL4" in line)
    if expected not in mesh: raise ValueError("Wrong geometry path: "+mesh)
    return np.asarray(Image.open(png).convert("RGB")),{"png_sha":sha(png),"mesh":mesh,"log_sha":sha(output/"run.log")}


def main():
    p=argparse.ArgumentParser(description=__doc__)
    for x in ("exe","terrain","assets","prior","target","out"):
        p.add_argument("--"+x,type=Path,required=True)
    a=p.parse_args()
    exe,terrain,assets,prior,target,out=(getattr(a,x).resolve() for x in ("exe","terrain","assets","prior","target","out"))
    old=json.loads((prior/"receipt.json").read_text())
    for path,key in ((terrain,"terrain_descriptor_sha"),(terrain.with_suffix(".f32"),"terrain_payload_sha"),
        (assets/"jezero-soil-albedo.rgba","asset_albedo_sha"),(assets/"jezero-soil-data.rgba","asset_data_sha"),
        (exe.parent/"shaders/pilot/local-soil.glsl","original_shader_sha")):
        if sha(path)!=old[key]: raise ValueError("Changed input "+key)
    out.mkdir(parents=True,exist_ok=False)
    title=ImageFont.truetype("segoeui.ttf",24); font=ImageFont.truetype("segoeui.ttf",18)
    board=Image.new("RGB",(1620,1400),(20,24,32)); d=ImageDraw.Draw(board)
    d.text((12,8),"Jezero | Recessed fracture bands in actual rock geometry",font=title,fill="white")
    d.text((12,40),"Fixed placements, side faces, materials and sun; only the top surfaces have changed.",font=font,fill="white")
    results={}
    for i,(slug,source) in enumerate((("targeted-rock-group",target),("sol4-foreground",prior))):
        images,runs={},{}
        for name,enabled,mask in (("before",False,False),("after",True,False),
                                    ("before-repeat",False,False),("after-repeat",True,False),
                                    ("before-mask",False,True),("after-mask",True,True)):
            images[name],runs[name]=run(exe,terrain,assets,source,slug,out,name,enabled,mask)
        before,after=images["before"],images["after"]
        old_pixels=np.asarray(Image.open(source/slug/"before"/"01-applied.png").convert("RGB"))
        def magenta(m):return (m[:,:,0]>250)&(m[:,:,1]<5)&(m[:,:,2]>250)
        m0,m1=magenta(images["before-mask"]),magenta(images["after-mask"])
        delta=np.abs(before.astype(np.int16)-after.astype(np.int16))
        changed=delta.any(axis=2)
        outside=changed & ~(m0|m1)
        row={"old_baseline_exact":bool(np.array_equal(before,old_pixels)),
             "replay_exact":bool(np.array_equal(before,images["before-repeat"]) and np.array_equal(after,images["after-repeat"])),
             "changed_pixels":int(changed.sum()),"mask_union":int((m0|m1).sum()),
             "mask_silhouette_difference":int((m0^m1).sum()),"outside_union":int(outside.sum()),
             "mean_abs_rgb_on_changed":float(delta[changed].mean()) if changed.any() else 0.0,
             "max_rgb_delta":int(delta.max()),"runs":runs}
        # Strict diagnostic, not a shadow oracle. Any outside change stays HOLD.
        row["diagnostic_gate"]="PASS" if row["old_baseline_exact"] and row["replay_exact"] and row["changed_pixels"]>0 and row["outside_union"]==0 else "FAIL"
        results[slug]=row
        y=76+660*i
        for j,(label,key) in enumerate((("Existing faces","before"),("Recessed bands","after"))):
            x=10+810*j;d.text((x,y),slug+" | "+label,font=font,fill="white")
            picture=Image.fromarray(images[key]);picture.thumbnail((800,600))
            board.paste(picture,(x,y+27))
        d.text((10,y+632), f'{row["changed_pixels"]:,} changed | mask difference {row["mask_silhouette_difference"]} | outside {row["outside_union"]}',font=font,fill="white")
    board.save(out/"fractured-faces-board.png")
    report={"status":"HOLD","poses":results,"exe_sha":sha(exe),"dll_sha":sha(exe.with_suffix(".dll")),
            "board_sha":sha(out/"fractured-faces-board.png"),"limits":"Illustrative fractures, no measured geometry, no independent ID mask or motion/cost result."}
    (out/"receipt.json").write_text(json.dumps(report,indent=2))
    print(json.dumps({k:{n:v for n,v in row.items() if n!="runs"} for k,row in results.items()},indent=2))


if __name__=="__main__":main()
