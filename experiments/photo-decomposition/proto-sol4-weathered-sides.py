"""Same-binary Jezero comparison of weathered slab side profile vs non-radial control."""
import argparse
from importlib import import_module
import json
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

proto=import_module("proto-sol4-fractured-faces")
p=argparse.ArgumentParser(description=__doc__)
for name in ("exe","terrain","assets","target","prior","nonradial","out"):
    p.add_argument("--"+name,type=Path,required=True)
a=p.parse_args()
exe,terrain,assets,target,prior,nonradial,out=(getattr(a,k).resolve() for k in ("exe","terrain","assets","target","prior","nonradial","out"))
old=json.loads((prior/"receipt.json").read_text())
for path,key in ((terrain,"terrain_descriptor_sha"),(terrain.with_suffix(".f32"),"terrain_payload_sha"),
                 (assets/"jezero-soil-albedo.rgba","asset_albedo_sha"),(assets/"jezero-soil-data.rgba","asset_data_sha"),
                 (exe.parent/"shaders/pilot/local-soil.glsl","original_shader_sha")):
    if proto.sha(path)!=old[key]: raise ValueError("Changed source: "+key)
out.mkdir(parents=True,exist_ok=False)
board=Image.new("RGB",(1620,1400),(20,24,32))
d=ImageDraw.Draw(board); title=ImageFont.truetype("segoeui.ttf",24); label=ImageFont.truetype("segoeui.ttf",18)
d.text((12,8),"Jezero | Eroded side profiles on fixed slabs",font=title,fill="white")
d.text((12,39),"Same non-radial cap rule, lighting, colour and buried outline. Only twelve slab halves change.",font=label,fill="white")
results={}
for i,(slug,source) in enumerate((("targeted-rock-group",target),("sol4-foreground",prior))):
    images,runs={},{}
    for name,weathered,mask,no_shadows in (
        ("before",False,False,False),("after",True,False,False),
        ("before-repeat",False,False,False),("after-repeat",True,False,False),
        ("before-mask",False,True,False),("after-mask",True,True,False)
    ):
        images[name],runs[name]=proto.run(exe,terrain,assets,source,slug,out,name,False,mask,no_shadows,cap_style="nonradial",weathered_sides=weathered)
    def mask(m):return (m[:,:,0]>250)&(m[:,:,1]<5)&(m[:,:,2]>250)
    m0,m1=mask(images["before-mask"]),mask(images["after-mask"])
    previous=np.asarray(Image.open(nonradial/slug/"nonradial"/"01-applied.png").convert("RGB"))
    delta=np.abs(images["before"].astype(np.int16)-images["after"].astype(np.int16))
    changed=delta.any(axis=2)
    result={"prior_nonradial_exact":bool(np.array_equal(previous,images["before"])),
            "replay_exact":bool(np.array_equal(images["before"],images["before-repeat"]) and np.array_equal(images["after"],images["after-repeat"])),
            "changed":int(changed.sum()),"outside_union":int((changed&~(m0|m1)).sum()),
            "mask_difference":int((m0^m1).sum()),"mean_abs_changed":float(delta[changed].mean()) if changed.any() else 0.,
            "max_delta":int(delta.max()),"runs":runs}
    if i==0:
        for name,w in (("before-no-shadow",False),("after-no-shadow",True)):
            images[name],runs[name]=proto.run(exe,terrain,assets,source,slug,out,name,False,False,True,cap_style="nonradial",weathered_sides=w)
        no_shadow=(images["before-no-shadow"]!=images["after-no-shadow"]).any(axis=2)
        result["no_shadow_outside_union"]=int((no_shadow&~(m0|m1)).sum())
    results[slug]=result
    y=76+660*i
    for j,(caption,key) in enumerate((("Original side profile","before"),("Weathered shoulders","after"))):
        x=10+810*j;d.text((x,y),slug+" | "+caption,font=label,fill="white")
        frame=Image.fromarray(images[key]);frame.thumbnail((800,600));board.paste(frame,(x,y+27))
    d.text((10,y+632),f'{result["changed"]:,} changed | mask difference {result["mask_difference"]} | outside {result["outside_union"]}',font=label,fill="white")
board.save(out/"weathered-sides-board.png")
report={"status":"HOLD","poses":results,"exe_sha":proto.sha(exe),"dll_sha":proto.sha(exe.with_suffix(".dll")),
        "board_sha":proto.sha(out/"weathered-sides-board.png"),"limits":"Illustrative slab profiles, no measured shape match or independent GPU ID mask, motion/cost unmeasured."}
(out/"receipt.json").write_text(json.dumps(report,indent=2))
print(json.dumps({k:{n:v for n,v in row.items() if n!="runs"} for k,row in results.items()},indent=2))
