"""Explain the outside-rock pixel differences without changing any threshold."""
import argparse
from importlib import import_module
import json
from pathlib import Path
import numpy as np
from PIL import Image
proto = import_module("proto-sol4-fractured-faces")

p=argparse.ArgumentParser(description=__doc__)
for name in ("exe","terrain","assets","target","with-shadows","out"):
    p.add_argument("--"+name,type=Path,required=True)
a=p.parse_args()
exe,terrain,assets,target,with_shadows,out=(getattr(a,k).resolve() for k in ("exe","terrain","assets","target","with_shadows","out"))
prior=json.loads((with_shadows/"receipt.json").read_text())
if proto.sha(exe)!=prior["exe_sha"] or proto.sha(exe.with_suffix(".dll"))!=prior["dll_sha"]:
    raise ValueError("Not the original experiment binary")
slug="targeted-rock-group"
out.mkdir(parents=True,exist_ok=False)
images,runs={},{}
for name,enabled,mask in (("before",False,False),("after",True,False),("before-repeat",False,False),
                          ("after-repeat",True,False),("before-mask",False,True),("after-mask",True,True)):
    images[name],runs[name]=proto.run(exe,terrain,assets,target,slug,out,name,enabled,mask,no_shadows=True)
def mask(m):return (m[:,:,0]>250)&(m[:,:,1]<5)&(m[:,:,2]>250)
m=mask(images["before-mask"])|mask(images["after-mask"])
def old_img(name):return np.asarray(Image.open(with_shadows/slug/name/"01-applied.png").convert("RGB"))
old_mask=mask(old_img("before-mask"))|mask(old_img("after-mask"))
delta=(images["before"]!=images["after"]).any(axis=2)
old_delta=(old_img("before")!=old_img("after")).any(axis=2)
result={"prior_receipt_sha":proto.sha(with_shadows/"receipt.json"),
    "mask_unchanged":bool(np.array_equal(m,old_mask)),
    "replay_exact":bool(np.array_equal(images["before"],images["before-repeat"]) and np.array_equal(images["after"],images["after-repeat"])),
    "outside_with_shadows":int((old_delta&~old_mask).sum()),"outside_without_shadows":int((delta&~m).sum()),
    "changed_with_shadows":int(old_delta.sum()),"changed_without_shadows":int(delta.sum()),"runs":runs}
(out/"receipt.json").write_text(json.dumps(result,indent=2))
print(json.dumps({k:v for k,v in result.items() if k!="runs"},indent=2))
