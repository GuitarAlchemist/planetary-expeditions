"""Reference-only Mastcam-Z annotated palettes; no intrinsic PBR material."""
import argparse
import csv
import hashlib
import json
from collections import defaultdict, Counter
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

DOI="https://doi.org/10.5281/zenodo.23633403"
CSV_SHA="5e26e10e1640a38ce518ab41e9ddcd9c8c6746f33631a212b6d3f1519a0afb2a"
DOC_SHA="4379a1266d400b40ef3087d7f36d678d03a40c272bc7069cef6f9ca1ce90949b"
CLASSES=(("rock","dark natural surface"),("rock","bright natural surface"),("rock","thick dust"),
         ("soil","undisturbed regolith"),("soil","bedform crest/slope"))
LABELS=[": ".join(key) for key in CLASSES]
LEFT=("L0R","L0G","L0B");RIGHT=("R0R","R0G","R0B")
NARROW=("L6","L5","L4","L3","L2","L1","R1","R2","R3","R4","R5","R6")
NM=(442,528,605,677,754,800,800,866,910,939,978,1022)
COLORS=["#bd807b","#d9b66b","#eb8c52","#53b7cd","#a18cdb"]


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def split(sol):
    return sol%5==0


def observe(row):
    try:
        label=CLASSES.index((row["FEATURE"],row["FEATURE_SUBTYPE"]))
    except ValueError:
        return "other_label",None
    try:
        sol=int(row["SOL"])
        ltst=[int(i) for i in row["LTST"].split(":")]
        time=3600*ltst[0]+60*ltst[1]+ltst[2]
        if not 37800<time<48600 or row["DISTANCE"] not in ("nearfield","midfield") or not float(row["REL_STD_AVG"])<.1 or int(row["MIN_COUNT"])<15:
            return "quality",None
        if row["UNITS"]!="IOF" or not 0<=sol<=1700 or not row["SEQ_ID"] or not row["RSM"]:
            return "metadata",None
        inc=float(row["INCIDENCE_ANGLE"])
        cosine=np.cos(np.radians(inc))
        if not 0<=inc<90 or cosine<.3:
            return "incidence",None
        rgb_l=np.array([float(row[k]) for k in LEFT])
        rgb_r=np.array([float(row[k]) for k in RIGHT])
        narrow=np.array([float(row[k]) for k in NARROW])
        spectra=np.concatenate((rgb_l,rgb_r,narrow))
        if not np.isfinite(spectra).all() or (spectra<=0).any():
            return "missing_or_nonpositive",None
        if not np.isfinite(float(row["REL_STD_AVG"])) or float(row["REL_STD_AVG"])<0:
            return "quality",None
        rgb=(rgb_l+rgb_r)/2/cosine
        vec=np.concatenate((rgb,narrow/cosine))
        eye=float(np.median(abs(np.log(rgb_l)-np.log(rgb_r))))
        return "eligible",(sol,row["SEQ_ID"],row["RSM"],label,vec,eye,row["FORMATION"])
    except (ValueError,KeyError,IndexError,OverflowError):
        return "missing_or_invalid",None


def aggregate(observations):
    groups=defaultdict(list)
    formations=defaultdict(Counter)
    for sol,sequence,rsm,label,vec,eye,formation in observations:
        key=(sol,sequence,rsm,label)
        groups[key].append((vec,eye))
        formations[label][formation or "unclassified"]+=1
    return [(key,np.median([v for v,_ in rows],axis=0),float(np.median([e for _,e in rows])))
            for key,rows in sorted(groups.items())],formations


def classify(train_x,train_y,test_x,test_y,classes):
    if not len(test_x):
        return None
    train=np.log(train_x);test=np.log(test_x)
    origin=np.median(train,axis=0)
    scale=np.median(abs(train-origin),axis=0)
    if (scale<=1e-9).any():
        raise ValueError("Degenerate calibration MAD")
    train=(train-origin)/scale;test=(test-origin)/scale
    centers=np.stack([np.median(train[train_y==k],axis=0) for k in classes])
    pred=np.array(classes)[np.argmin(((test[:,None]-centers[None,:])**2).sum(axis=2),axis=1)]
    matrix=[[int(((test_y==a)&(pred==b)).sum()) for b in classes] for a in classes]
    scores=[float((pred[test_y==k]==k).mean()) for k in classes]
    return {"balanced_accuracy":float(np.mean(scores)),"accuracy_by_class":dict(zip([LABELS[k] for k in classes],scores)),
            "confusion":matrix,"class_order":[LABELS[k] for k in classes]}


def self_test():
    assert split(15) and not split(16)
    a=np.ones(15);b=np.full(15,3.)
    groups,_=aggregate([(15,"A","1",0,a,.1,"Maaz"),(15,"A","1",0,b,.2,"Maaz"),(16,"B","1",0,a,.1,"Maaz")])
    assert len(groups)==2 and np.array_equal(groups[0][1],np.full(15,2.))
    assert not set(k[0] for k,_,_ in groups if split(k[0]))&set(k[0] for k,_,_ in groups if not split(k[0]))
    test=np.array([[.9,1.1,1.],[4,4.1,3.9]])
    train=np.array([[1.,1.,1.],[1.2,.8,1.2],[4.,4.,4.],[4.1,3.9,4.2]])
    assert classify(train,np.array([0,0,1,1]),test,np.array([0,1]),[0,1])["balanced_accuracy"]==1
    print("PASS observation aggregation, grouped split, known classification")


def board(palette,out):
    page=Image.new("RGB",(1500,800),(19,23,31));draw=ImageDraw.Draw(page)
    font=ImageFont.truetype("segoeui.ttf",24);small=ImageFont.truetype("segoeui.ttf",19)
    draw.text((24,16),"Jezero | Scientist-annotated spectral reference families",font=font,fill="white")
    x0,y0,x1,y1=110,105,960,675
    ymax=max(float(np.max(r["p90"][3:])) for r in palette.values())
    ymax=max(.1,float(np.ceil(ymax*10))/10)
    fx=lambda nm:x0+(nm-440)/(1022-440)*(x1-x0)
    fy=lambda v:y1-v/ymax*(y1-y0)
    for t in np.linspace(0,ymax,6):
        draw.line((x0,fy(t),x1,fy(t)),fill="#364250")
        draw.text((24,fy(t)-12),f"{t:.2f}",font=small,fill="white")
    for n in (442,528,605,677,754,800,866,939,1022):
        draw.line((fx(n),y1,fx(n),y1+7),fill="#9da7ad")
        draw.text((fx(n)-16,y1+8),str(n),font=small,fill="white")
    draw.text((x0,68),"R* (image-center cosine-corrected IOF) | Wavelength nm",font=small,fill="white")
    for i,(label,row) in enumerate(palette.items()):
        color=COLORS[LABELS.index(label)]
        curve=[(fx(n),fy(v)) for n,v in zip(NM,row["median"][3:])]
        draw.line(curve,fill=color,width=4)
        for n,v in zip(NM,row["median"][3:]):
            x,y=fx(n),fy(v);draw.ellipse((x-4,y-4,x+4,y+4),fill=color)
        yy=90+i*116
        draw.rectangle((1010,yy+5,1045,yy+40),fill=color)
        draw.text((1060,yy),label,font=small,fill="white")
        draw.text((1060,yy+28),f'{row["train_groups"]} calibration / {row["test_groups"]} reserved',font=small,fill="#bbc4cc")
        rgb=np.clip(np.array(row["median"][:3]),0,1)
        srgb=np.where(rgb<=.0031308,12.92*rgb,1.055*rgb**(1/2.4)-.055)
        draw.rectangle((1010,yy+43,1045,yy+78),fill=tuple((srgb*255).astype(np.uint8)))
        draw.text((1060,yy+55),"Illustrative RGB only",font=small,fill="#bbc4cc")
    draw.text((24,760),"Curves: calibration medians, no material/albedo certification. Swatches: illustrative conversion of broad bands. Rice et al. (2026), CC BY 4.0.",font=small,fill="white")
    page.save(out/"spectral-palette-board.png")


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument("--self-test",action="store_true")
    for name in ("csv","doc","out"):p.add_argument("--"+name,type=Path)
    a=p.parse_args();self_test()
    if a.self_test:return
    if not all((a.csv,a.doc,a.out)):p.error("Sources required")
    if sha(a.csv)!=CSV_SHA or sha(a.doc)!=DOC_SHA:raise ValueError("Unbound data release")
    reasons=Counter();observations=[]
    with a.csv.open(encoding="utf-8-sig",newline="") as f:
        for row in csv.DictReader(f):
            reason,result=observe(row);reasons[reason]+=1
            if result is not None:observations.append(result)
    groups,formations=aggregate(observations)
    train=[(key,v,e) for key,v,e in groups if not split(key[0])]
    test=[(key,v,e) for key,v,e in groups if split(key[0])]
    assert not {key[0] for key,_,_ in train}&{key[0] for key,_,_ in test}
    palette={};support={};eligible=[]
    for k,label in enumerate(LABELS):
        tr=[v for key,v,_ in train if key[-1]==k]
        te=[v for key,v,_ in test if key[-1]==k]
        support[label]={"train_groups":len(tr),"test_groups":len(te),"formation_roi_counts":dict(sorted(formations[k].items()))}
        if len(tr)<10 or len(te)<5:continue
        eligible.append(k)
        tr,te=np.array(tr),np.array(te)
        lo,med,hi=np.percentile(tr,[10,50,90],axis=0)
        palette[label]={**support[label],"p10":lo.tolist(),"median":med.tolist(),"p90":hi.tolist(),
                        "held_out_median":np.median(te,axis=0).tolist(),
                        "held_out_rgb_coverage":((te[:,:3]>=lo[:3])&(te[:,:3]<=hi[:3])).mean(axis=0).tolist(),
                        "held_out_median_log_eye_residual":float(np.median([e for key,_,e in test if key[-1]==k]))}
    if len(eligible)<2:raise ValueError("Insufficient supported material-reference groups")
    tr=[(key,v) for key,v,_ in train if key[-1] in eligible];te=[(key,v) for key,v,_ in test if key[-1] in eligible]
    tx,ty=np.stack([v for _,v in tr]),np.array([k[-1] for k,_ in tr])
    vx,vy=np.stack([v for _,v in te]),np.array([k[-1] for k,_ in te])
    report={"status":"HOLD","dataset":DOI,"license":"CC BY 4.0","source_sha256":CSV_SHA,"documentation_sha256":DOC_SHA,
            "rows":dict(reasons),"groups":len(groups),"train_sols":len({k[0] for k,_,_ in train}),
            "reserved_sols":len({k[0] for k,_,_ in test}),"filter_order":["R0/L0_R","R0/L0_G","R0/L0_B",*NARROW],
            "support":support,"palettes":palette,"rgb_only":classify(tx[:,:3],ty,vx[:,:3],vy,eligible),
            "full_spectral":classify(tx,ty,vx,vy,eligible),
            "limits":"Annotated surface-feature groups, not mineral identity. R* corrects image-center incidence, not local facets. No render promotion."}
    a.out.mkdir(exist_ok=False,parents=True);board(palette,a.out)
    report["board_sha256"]=sha(a.out/"spectral-palette-board.png")
    (a.out/"receipt.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps({k:report[k] for k in ("rows","groups","train_sols","reserved_sols","support","rgb_only","full_spectral")},indent=2))


if __name__=="__main__":main()
