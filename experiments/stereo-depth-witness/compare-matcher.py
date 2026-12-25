"""One predeclared descriptor comparison; no changes to prior stereo witness."""
import argparse, collections, json, runpy
from pathlib import Path
import numpy as np

api=runpy.run_path(str(Path(__file__).with_name("actual-cahvor-witness.py")))
RADIUS=5

def match(a,b,x,y,direction,kind,maximum=450):
    radius=RADIUS
    patch=a[y-radius:y+radius+1,x-radius:x+radius+1]
    if patch.shape!=(11,11) or not np.all(np.isfinite(patch)):return None,"reference-boundary"
    if np.std(patch)<4:return None,"reference-low-texture"
    xs=x+direction*np.arange(3,maximum+1)
    xs=xs[(xs>=radius)&(xs<b.shape[1]-radius)]
    if len(xs)<10:return None,"search-boundary"
    stripe=b[y+np.arange(-radius,radius+1)[None,:,None],xs[:,None,None]+np.arange(-radius,radius+1)[None,None,:]]
    patches=stripe.reshape(len(xs),-1)
    centered=patches-patches.mean(axis=1,keepdims=True)
    length=np.linalg.norm(centered,axis=1)
    valid=np.all(np.isfinite(patches),axis=1)&(length>4*np.sqrt(121))
    if not valid.any():return None,"target-no-valid-texture"
    if kind=="ncc":
        ref=(patch-patch.mean()).ravel()
        scores=(centered@ref)/np.maximum(1e-9,length*np.linalg.norm(ref))
        threshold,margin_threshold=.92,.035
    else:
        ref=patch.ravel()
        mask=np.arange(121)!=60
        src=ref[mask]>ref[60]
        cmp=patches[:,mask]>patches[:,60,None]
        scores=(src[None,:]==cmp).mean(axis=1)
        threshold,margin_threshold=.90,.06
    scores=np.where(valid,scores,-1)
    best=int(np.argmax(scores)); score=float(scores[best])
    other=np.abs(xs-xs[best])>3
    if not other.any():return None,"no-competitor"
    margin=score-float(scores[other].max())
    if score<threshold:return None,"score"
    if margin<margin_threshold:return None,"uniqueness"
    return (int(xs[best]),score,margin),"pass"

def reciprocal(a,b,x,y,kind,maximum=450):
    f,why=match(a,b,x,y,-1,kind,maximum)
    if not f:return None,"forward-"+why
    rx,score,margin=f
    r,why=match(b,a,rx,y,+1,kind,maximum)
    if not r:return None,"reverse-"+why
    if abs(r[0]-x)>1:return None,"reverse-offset"
    peak=api["local_peak"](a,b,x,y,rx)
    if abs(peak[2])>1:return None,"vertical-peak"
    if kind=="census" and (peak[0]<.90 or abs(peak[1])>1):
        return None,"independent-ncc"
    if x-rx<5:return None,"disparity-too-small"
    return dict(rx=rx,score=score,margin=margin,reverse_score=r[1],reverse_margin=r[2],
                local_peak=peak),"pass"

def synthetic():
    rng=np.random.default_rng(3491)
    l=rng.uniform(20,220,(31,128)).astype(np.float32)
    r=np.full_like(l,np.nan);r[:,:-8]=l[:,8:]
    x,y=64,15
    cases=[("exact",l,r,True),("monotonic-exposure",l,(r/255)**1.5*255,True)]
    occ=r.copy();occ[10:21,51:62]=rng.uniform(20,220,(11,11))
    cases.append(("occluded",l,occ,False))
    unrelated=rng.uniform(20,220,l.shape).astype(np.float32)
    cases.append(("unrelated",l,unrelated,False))
    amb=r.copy();amb[10:21,39:50]=l[10:21,59:70]
    cases.append(("ambiguous-right",l,amb,False))
    rev=l.copy();rev[10:21,74:85]=l[10:21,59:70]
    cases.append(("ambiguous-reverse",rev,r,False))
    rows=[]
    for name,aa,bb,expected in cases:
        for kind in ("ncc","census"):
            result,why=reciprocal(aa,bb,x,y,kind,40)
            correct=(result is not None and result["rx"]==x-8) if expected else result is None
            rows.append(dict(case=name,descriptor=kind,expected=expected,correct=correct,result=result,reason=why))
    return rows

def main():
    p=argparse.ArgumentParser()
    for name in ["left-label","left-image","right-label","right-image","prior","out"]:
        p.add_argument("--"+name,required=True,type=Path)
    a=p.parse_args()
    if a.out.exists():raise ValueError("output exists")
    a.out.mkdir(parents=True)
    controls=synthetic()
    (a.out/"synthetic.json").write_text(json.dumps(controls,indent=2))
    if not all(c["correct"] for c in controls if c["descriptor"] == "ncc"):
        print("NOT_MEASURED_BASELINE_SYNTHETIC");raise SystemExit(2)
    alternate_ok=all(c["correct"] for c in controls)
    if not alternate_ok:
        # Diagnose baseline only; no real-image run of rejected alternate.
        print("REJECT synthetic controls",[(c["case"],c["descriptor"],c["reason"]) for c in controls if not c["correct"]])
    l=api["Camera"](a.left_label,a.left_image);r=api["Camera"](a.right_label,a.right_image)
    m=api["metadata"](l,r);norm=api["norm"]
    ex=norm(r.c-l.c);ez=norm(l.a+r.a-((l.a+r.a)@ex)*ex);ey=np.cross(ez,ex)
    w,h,f=820,600,7500.
    cx,cy=(w-1)/2,(h-1)/2
    x,y=np.meshgrid(np.arange(w),np.arange(h))
    directions=ez+(x-cx)[...,None]/f*ex+(y-cy)[...,None]/f*ey
    ul,ur=l.project(directions),r.project(directions)
    left,right=api["sample"](l.gray,ul),api["sample"](r.gray,ur)
    points=[(x,y) for y in range(30,h-30,25) for x in range(60,w-30,25) if np.isfinite(left[y,x])]
    prior=json.loads(a.prior.read_text())
    if len(points)!=prior["attempted"] or len(points)!=525:raise ValueError("candidate grid changed")
    counters={};matches={}
    for kind in (("ncc","census") if alternate_ok else ("ncc",)):
        counts=collections.Counter();rows=[]
        for x,y in points:
            result,why=reciprocal(left,right,x,y,kind)
            if not result:counts[why]+=1;continue
            rx=result["rx"];d=x-rx;pl,pr=ul[y,x],ur[y,rx]
            point,t,u,gap=api["triangulate"](l,r,pl,pr)
            if min(t,u)<=0 or gap>.005:counts["ray-gap"]+=1;continue
            reproj=max(np.linalg.norm(l.project(point-l.c)-pl),np.linalg.norm(r.project(point-r.c)-pr))
            z=float((point-l.c)@ez)
            if reproj>.1 or abs(z-f*m["baseline_m"]/d)>0.005:counts["reprojection"]+=1;continue
            counts["accepted"]+=1
            rows.append(dict(left=[x,y],right=[rx,y],disparity=d,depth_m=z,raw_left=pl.tolist(),raw_right=pr.tolist(),
                            quantization_range_m=[f*m["baseline_m"]/(d+1),f*m["baseline_m"]/(d-1)],**result))
        counters[kind]=dict(counts)
        matches[kind]=rows
    base={(tuple(r["rectified_left"]),tuple(r["rectified_right"])) for r in prior["matches"]}
    observed={(tuple(r["left"]),tuple(r["right"])) for r in matches["ncc"]}
    if base!=observed:raise ValueError("baseline witness diverged")
    alternative={(tuple(r["left"]),tuple(r["right"])) for r in matches.get("census",[])}
    retained=[(x,y) for x,y in base if any(x==xx and abs(y[0]-yy[0])<=1 and y[1]==yy[1] for xx,yy in alternative)]
    added=alternative-observed
    extra_left={x for x,y in alternative}-{x for x,y in observed}
    status=("CANDIDATE_EXTRA_HYPOTHESES" if len(retained)==len(base) and extra_left else "REJECT_ALTERNATE") if alternate_ok else "REJECT_SYNTHETIC"
    report=dict(status=status,attempted=len(points),controls=controls,counts=counters,
                alternate_evaluated=alternate_ok,retained_prior=len(retained) if alternate_ok else None,
                extra_distinct_left_centers=len(extra_left) if alternate_ok else None,
                new_pairs=len(added) if alternate_ok else None,matches=matches,
                limit="Only sparse geometry hypotheses from browse data; not independent NASA metric or scene validation.")
    (a.out/"receipt.json").write_text(json.dumps(report,indent=2))
    print({k:v for k,v in report.items() if k not in ("controls","matches")})
if __name__=="__main__":main()
