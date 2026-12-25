"""Independent geometry-family transfer, frozen Sol3 model, not material."""
import argparse
import hashlib
import json
import runpy
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

here = Path(__file__).parent
prior = runpy.run_path(str(here/"proto-sol15-independent.py"))
base = runpy.run_path(str(here.parent/"stereo-depth-witness"/"sol3-geometry-map.py"))
near = prior["near"]
EXPECTED_MODEL = "93f57857e73db5bcee24d2de597032478e556abec51d3399f0b0957325a2ea72"
EXPECTED_SCALE = "73e89ee57768b9f336aeae5ef0214b47f36e9ed39617bf5162d5b26aa37ecc10"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def classify_roi(points,support,bounds,reference,midpoint):
    x0,y0,x1,y1=bounds
    roi,mask=points[y0:y1,x0:x1],support[y0:y1,x0:x1]
    horizontal=np.linalg.norm(roi[:,1:]-roi[:,:-1],axis=-1)[mask[:,1:]&mask[:,:-1]]
    vertical=np.linalg.norm(roi[1:]-roi[:-1],axis=-1)[mask[1:]&mask[:-1]]
    if not len(horizontal) or not len(vertical):
        return {"status":"NOT_MEASURED_NO_NATIVE_SPACING","attempted":0,"full":0,"comparable":0,"assigned":0,"counts":{"smooth":0,"rough":0,"unknown":0}}
    spacing=np.array([np.median(horizontal),np.median(vertical)])
    if not np.isfinite(spacing).all() or (spacing<=0).any():
        raise ValueError("Invalid spacing")
    sx,sy=np.clip(np.rint(reference/30/spacing),1,8).astype(int)
    w,h=30*sx+1,30*sy+1
    counts={"smooth":0,"rough":0,"unknown":0}
    attempted=full=comparable=0
    for y in range(y0,y1-h+1,12):
        for x in range(x0,x1-w+1,12):
            attempted+=1
            if not support[y:y+h,x:x+w].all():
                continue
            full+=1
            patch=points[y:y+h:sy,x:x+w:sx]
            stats=base["plane"](patch)
            ratios=stats[2:]/reference
            if not np.isfinite(stats).all() or (ratios<.75).any() or (ratios>1.25).any():
                continue
            comparable+=1
            score=stats[0]/np.sqrt(stats[2]*stats[3])
            counts[base["family"](score,midpoint)]+=1
    assigned=counts["smooth"]+counts["rough"]
    return {"status":"OBSERVED" if comparable else "NOT_MEASURED_NO_COMPARABLE_SUPPORT",
            "attempted":attempted,"full":full,"comparable":comparable,"assigned":assigned,
            "counts":counts,"stride_xy":[int(sx),int(sy)]}


def self_test():
    y,x=np.indices((41,41))
    points=np.stack([x*.001,y*.001,np.zeros_like(x)],axis=-1)
    support=np.ones((41,41),bool)
    ref=np.array([.03,.03])
    assert classify_roi(points,support,(0,0,41,41),ref,.04)["counts"]["smooth"]==1
    support[15,15]=False
    assert classify_roi(points,support,(0,0,41,41),ref,.04)["comparable"]==0
    print("PASS exact native footprint, flat reference, hole abstention")


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--sol",choices=["15","16"],required=True)
    for arg in ("reference","model","scale-receipt","out"):
        p.add_argument("--"+arg,required=True,type=Path)
    a=p.parse_args()
    self_test()
    if sha(a.model)!=EXPECTED_MODEL or sha(a.scale_receipt)!=EXPECTED_SCALE:
        raise ValueError("Unbound calibration")
    model=json.loads(a.model.read_text())
    scale=json.loads(a.scale_receipt.read_text())
    midpoint=model["midpoint"]
    reference=np.mean([scale["regions"][r]["scales"]["31"]["median"][2:] for r in
                       ("R1-rock-dominant","S1-soil-dominant")],axis=0)
    if a.sol=="15":
        expected,rois,token=prior["EXPECTED"],prior["ROIS"],"0668273255_213ecm_n0030110zcam08000_1000luj"
    else:
        expected,rois,token=prior["SOL16_EXPECTED"],prior["SOL16_ROIS"],"0668361165_087ecm_n0030386zcam03101_0630luj"
    if any(sha(a.reference/name)!=h for name,h in expected.items()):
        raise ValueError("Unbound source")
    a.out.mkdir(exist_ok=False,parents=True)
    raw=Image.open(a.reference/"browse.png")
    if raw.size!=(1648,1200) or raw.mode!="I;16":
        raise ValueError("Unexpected raw browse")
    rgb=Image.fromarray(np.repeat((np.asarray(raw)/257).astype(np.uint8)[...,None],3,axis=2))
    grid=a.out/"browse-rgb-grid.png"
    rgb.save(grid)
    api,xyr=near["api"],near["xyr"]
    camera=api["Camera"](a.reference/"rad.xml",grid)
    ops=api["Camera"](a.reference/"xyr.xml",grid)
    if camera.frame!=ops.frame or camera.utc!=ops.utc or any(not np.array_equal(getattr(camera,n),getattr(ops,n)) for n in "cahvor"):
        raise ValueError("Camera mismatch")
    dp=near["fields"](ops.root,"Derived_Product_Parameters")[0]
    if near["value"](dp,"derived_image_type_name")!="XYZ_FILTER_MAP" or near["value"](ops.root,"geometry_projection_type")!="Raw":
        raise ValueError("Unexpected XYZ type")
    sources=[near["value"](e,"lidvid_reference") for e in near["fields"](ops.root,"Source_Product_Internal")]
    if len(sources)!=2 or any(token not in s for s in sources):
        raise ValueError("Source mismatch")
    points,valid=xyr["decode"](ops.root,(a.reference/"xyr.IMG").read_bytes())
    _,support,_=xyr["audit_map"](points,valid,camera,camera.a)
    rows={}
    for name,bounds in rois.items():
        row=classify_roi(points,support,bounds,reference,midpoint)
        expected_class="rough" if name.startswith("R") else "smooth"
        row["expected"]=expected_class
        row["correct"]=row["counts"][expected_class]
        row["coverage"]=row["assigned"]/row["attempted"] if row["attempted"] else 0.
        rows[name]=row
    accuracy={}
    for kind in ("rough","smooth"):
        group=[r for r in rows.values() if r["expected"]==kind]
        n=sum(r["assigned"] for r in group)
        accuracy[kind]=sum(r["correct"] for r in group)/n if n else None
    balanced=float(np.mean(list(accuracy.values()))) if all(v is not None for v in accuracy.values()) else None
    gate=balanced is not None and balanced>=.7 and all(r["coverage"]>=.3 for r in rows.values())
    report={"status":"HOLD","diagnostic_gate":"PASS" if gate else ("NOT_MEASURED" if balanced is None else "FAIL"),
            "sol":a.sol,"model_sha":EXPECTED_MODEL,"scale_sha":EXPECTED_SCALE,"reference_span":reference.tolist(),"midpoint":midpoint,
            "source_hashes":expected,"frame":camera.frame,"utc":camera.utc,"source_lids":sources,"supported_pixels":int(support.sum()),
            "rows":rows,"accuracy":accuracy,"balanced_accuracy":balanced,
            "limits":"Independent acquisitions, photo-selected regions not pure material labels. No re-fit or material promotion."}
    (a.out/"receipt.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    im=rgb.resize((824,600))
    draw=ImageDraw.Draw(im)
    font=ImageFont.truetype("segoeui.ttf",18)
    for name,bounds in rois.items():
        x0,y0,x1,y1=[v/2 for v in bounds]
        color="orange" if name.startswith("R") else "cyan"
        draw.rectangle((x0,y0,x1,y1),outline=color,width=3)
        row=rows[name]
        draw.text((x0,y0-25),f'{name}: {row["correct"]}/{row["assigned"]} assigned',font=font,fill=color,stroke_width=2,stroke_fill="black")
    im.save(a.out/"transfer-board.png")
    print(json.dumps(report,indent=2))


if __name__=="__main__":
    main()
