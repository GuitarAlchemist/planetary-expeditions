"""Same-binary non-radial caps vs matched fan, with legacy default witness."""
import argparse
from importlib import import_module
import json
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

proto=import_module("proto-sol4-fractured-faces")
p=argparse.ArgumentParser(description=__doc__)
for name in ("exe","terrain","assets","target","prior","out"):
    p.add_argument("--"+name,type=Path,required=True)
a=p.parse_args()
exe,terrain,assets,target,prior,out=(getattr(a,k).resolve() for k in ("exe","terrain","assets","target","prior","out"))
old=json.loads((prior/"receipt.json").read_text())
for path,key in ((terrain,"terrain_descriptor_sha"),(terrain.with_suffix(".f32"),"terrain_payload_sha"),
                 (assets/"jezero-soil-albedo.rgba","asset_albedo_sha"),(assets/"jezero-soil-data.rgba","asset_data_sha"),
                 (exe.parent/"shaders/pilot/local-soil.glsl","original_shader_sha")):
    if proto.sha(path)!=old[key]: raise ValueError("Changed source: "+key)
out.mkdir(parents=True,exist_ok=False)
board=Image.new("RGB",(1620,1400),(20,24,32))
d=ImageDraw.Draw(board); title=ImageFont.truetype("segoeui.ttf",24); label=ImageFont.truetype("segoeui.ttf",18)
d.text((12,8),"Jezero | Non-radial caps vs matched fan geometry",font=title,fill="white")
d.text((12,39),"Same cap colour, side faces, placements, light and camera. Only cap triangulation and local recesses differ.",font=label,fill="white")
results={}
for i,(slug,source) in enumerate((("targeted-rock-group",target),("sol4-foreground",prior))):
    images,runs={},{}
    for name,style,mask,no_shadows in (
        ("legacy","legacy",False,False),("fan","fan",False,False),("nonradial","nonradial",False,False),
        ("fan-repeat","fan",False,False),("nonradial-repeat","nonradial",False,False),
        ("fan-mask","fan",True,False),("nonradial-mask","nonradial",True,False)
    ):
        images[name],runs[name]=proto.run(exe,terrain,assets,source,slug,out,name,False,mask,no_shadows,cap_style=style)
    def mask(m):return (m[:,:,0]>250)&(m[:,:,1]<5)&(m[:,:,2]>250)
    m0,m1=mask(images["fan-mask"]),mask(images["nonradial-mask"])
    previous=np.asarray(Image.open(source/slug/"before"/"01-applied.png").convert("RGB"))
    delta=np.abs(images["fan"].astype(np.int16)-images["nonradial"].astype(np.int16))
    changed=delta.any(axis=2)
    result={"legacy_exact":bool(np.array_equal(previous,images["legacy"])),
            "replay_exact":bool(np.array_equal(images["fan"],images["fan-repeat"]) and np.array_equal(images["nonradial"],images["nonradial-repeat"])),
            "changed":int(changed.sum()),"outside_union":int((changed&~(m0|m1)).sum()),
            "mask_difference":int((m0^m1).sum()),"mean_abs_changed":float(delta[changed].mean()) if changed.any() else 0.,
            "max_delta":int(delta.max()),"runs":runs}
    if i==0:
        for name,sty in (("fan-no-shadow","fan"),("nonradial-no-shadow","nonradial")):
            images[name],runs[name]=proto.run(exe,terrain,assets,source,slug,out,name,False,False,True,cap_style=sty)
        no_shadow=(images["fan-no-shadow"]!=images["nonradial-no-shadow"]).any(axis=2)
        result["no_shadow_outside_union"]=int((no_shadow&~(m0|m1)).sum())
    results[slug]=result
    y=76+660*i
    for j,(caption,key) in enumerate((("Matched fan","fan"),("Non-radial caps","nonradial"))):
        x=10+810*j;d.text((x,y),slug+" | "+caption,font=label,fill="white")
        frame=Image.fromarray(images[key]);frame.thumbnail((800,600));board.paste(frame,(x,y+27))
    d.text((10,y+632),f'{result["changed"]:,} changed | mask difference {result["mask_difference"]} | outside {result["outside_union"]}',font=label,fill="white")
board.save(out/"nonradial-caps-board.png")
report={"status":"HOLD","poses":results,"exe_sha":proto.sha(exe),"dll_sha":proto.sha(exe.with_suffix(".dll")),
        "board_sha":proto.sha(out/"nonradial-caps-board.png"),"limits":"Illustrative, no NASA classification, no independent GPU identity mask, timing or temporal proof"}
(out/"receipt.json").write_text(json.dumps(report,indent=2))
print(json.dumps({k:{n:v for n,v in row.items() if n!="runs"} for k,row in results.items()},indent=2))
