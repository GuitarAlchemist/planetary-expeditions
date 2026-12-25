"""Validate same-pose beauty scope using actual GPU wheel material ID pixels,
plus material-channel probes from the independently verified local bake.
No image alteration. No claim of material calibration or temporal quality.
"""
import argparse
import json
import re
from pathlib import Path

import numpy as np
from PIL import Image


def rgb(path):
    with Image.open(path) as im:
        return np.asarray(im.convert("RGB")).copy()


def pose(path):
    log=path.read_text(encoding="utf-8-sig")
    s=next(s for s in log.splitlines() if s.startswith("RELOAD Applied"))
    match=re.search(r"showing sun azimuth ([^,]+), elevation ([^;]+); looking <([^>]+)>; camera <([^>]+)>",s)
    if not match:raise ValueError(f"no pose: {path}")
    return match.groups()


def srgb_code(linear):
    return round(255*(12.92*linear if linear<=.0031308 else 1.055*linear**(1/2.4)-.055))


def main():
    cli=argparse.ArgumentParser()
    cli.add_argument("captures",type=Path);cli.add_argument("payload",type=Path)
    cli.add_argument("--target",choices=("wheel","body"),default="wheel")
    cli.add_argument("--reflection-only",action="store_true",help="Require the six matched wheel cases and verify feature receipts on both sides.")
    args=cli.parse_args()
    if args.reflection_only:
        if args.target!="wheel":raise ValueError("reflection-only needs wheel target")
        expected={f"{view}-{sun}-on" for view in ("near","wide","absent") for sun in ("low","high")}
        if {d.name for d in args.captures.glob("*-on")}!=expected:raise ValueError("incomplete wheel reflection view/sun matrix")
    is_body=args.target=="body"
    layers,base_size,data_size,actual_layers=(6,1024,2,6) if is_body else (4,256,256,3)
    base=np.fromfile(args.payload/f"perseverance-{args.target}-base.rgba",dtype=np.uint8,count=layers*4*base_size**2).reshape(layers,base_size,base_size,4)
    mr=np.fromfile(args.payload/f"perseverance-{args.target}-mr.rgba",dtype=np.uint8,count=layers*4*data_size**2).reshape(layers,data_size,data_size,4)
    codes=[srgb_code((i+1)/(8 if is_body else 4)) for i in range(actual_layers)]
    aggregate=[0]*actual_layers
    results=[]
    for on_dir in sorted(args.captures.glob("*-on")):
        view,light,_=on_dir.name.split("-")
        prefix=f"{view}-{light}"
        off_dir=args.captures/f"{prefix}-off"
        if args.reflection_only:
            for d,enabled in ((off_dir,False),(on_dir,True)):
                log=(d/"log.txt").read_text(encoding="utf-8-sig")
                marker=f"prefilteredReflection={enabled}"
                if view=="absent" and "ROVER WHEEL MATERIALS:" in log:raise ValueError("unexpected wheel draw in absent control")
                if view!="absent" and marker not in log:raise ValueError(f"wheel reflection receipt missing: {d}")
        if pose(on_dir/"log.txt")!=pose(off_dir/"log.txt"):raise ValueError("camera or Sun changed")
        off=rgb(off_dir/"01-applied.png");on=rgb(on_dir/"01-applied.png")
        changed=np.any(off!=on,axis=2)
        if view=="absent":
            results.append({"view":view,"sun":light,"changed":int(changed.sum()),"passed":not changed.any()})
            continue
        ids_dir=args.captures/f"{prefix}-ids";val_dir=args.captures/f"{prefix}-values"
        if any(pose(d/"log.txt")!=pose(off_dir/"log.txt") for d in (ids_dir,val_dir)):
            raise ValueError("probe camera or Sun changed")
        ids=rgb(ids_dir/"01-applied.png");val=rgb(val_dir/"01-applied.png")
        if ids.shape!=off.shape or val.shape!=off.shape or on.shape!=off.shape:raise ValueError("image size changed")
        def code_mask(img,code):
            return (img[:,:,0]==255)&(img[:,:,2]==255)&(img[:,:,1]==code)
        if any(code_mask(off,code).any() for code in codes):raise ValueError("ID color collides with original rendering")
        masks=[code_mask(ids,code) for code in codes]
        scope=np.logical_or.reduce(masks)
        counts=[int(m.sum()) for m in masks]
        aggregate=[a+b for a,b in zip(aggregate,counts)]
        outside=int((changed&~scope).sum())
        outside_probe=int((np.any(off!=val,axis=2)&~scope).sum())
        outside_id=int((np.any(off!=ids,axis=2)&~scope).sum())
        bad=[]
        for layer,mask in enumerate(masks):
            samples=val[mask].astype(np.int16)
            green=srgb_code(int(mr[layer,0,0,1])/255)
            blue=srgb_code(int(mr[layer,0,0,2])/255)
            error=(np.abs(samples[:,1]-green)>1)|(np.abs(samples[:,2]-blue)>1)
            constant=layer==1 if is_body else layer<2
            if constant:error|=np.abs(samples[:,0]-int(base[layer,0,0,0]))>1
            else:error|=(samples[:,0]<int(base[layer,:,:,0].min())-1)|(samples[:,0]>int(base[layer,:,:,0].max())+1)
            bad.append(int(error.sum()))
        results.append({"view":view,"sun":light,"changed":int(changed.sum()),f"{args.target}_id_pixels":counts,
                        "changed_outside":outside,"probe_outside":outside_probe,"id_outside":outside_id,
                        "probe_bad_by_material":bad,
                        "passed":changed.any() and outside==outside_probe==outside_id==0 and sum(bad)==0})
        results[-1]["passed"]=bool(results[-1]["passed"])
    if not results:raise ValueError("no A/B pairs")
    passed=all(r["passed"] for r in results) and all(aggregate)
    print(json.dumps({"pairs":results,"visible_material_totals":aggregate,"passed":passed},indent=2))
    raise SystemExit(0 if passed else 1)


if __name__=="__main__":
    main()
