"""Reproducible Sol4 walk and capture-free timing, same executable and camera."""
import argparse
import csv
import hashlib
import json
import math
import os
from pathlib import Path
import subprocess
import numpy as np
from PIL import Image

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()

def env_for(a,weathered,mask=False):
    env={k:v for k,v in os.environ.items() if not k.upper().startswith("PLANETARY_")}
    env.update(PLANETARY_ROBOT_ASSETS=str(a.assets),PLANETARY_ROBOT_VIEW="terrain-walk",
        PLANETARY_ROBOT_HUD="0",PLANETARY_LOCAL_SOIL="1",PLANETARY_FOREGROUND_ROCKS="1",
        PLANETARY_ROCK_PATCH="sol4",PLANETARY_RELIEF_PEBBLES="1",PLANETARY_PEBBLE_SHAPES="families",
        PLANETARY_ROCK_LOOK="mask" if mask else "1",PLANETARY_ROCK_CAP_STYLE="nonradial",
        PLANETARY_WEATHERED_SIDES="1" if weathered else "0")
    return env

def launch(a,name,weathered,mask=False,factor=1,timing=False,msaa=1):
    if (a.out/name).exists():raise ValueError("Output already exists")
    dst=a.out/name;dst.mkdir()
    spec=json.loads(a.view.read_text())
    spec["pixel_dimensions"]=[v*factor for v in spec["pixel_dimensions"]]
    view=dst/"view.json";view.write_text(json.dumps(spec))
    env=env_for(a,weathered,mask)
    if msaa==2:env["PLANETARY_MSAA"]="2"
    argv=[str(a.exe),str(a.scene),"--terrain",str(a.terrain),"--view",str(view),"--hidden"]
    if timing:
        env["PLANETARY_GPU_TIMES"]=str(dst/"gpu.csv")
        argv += ["--seconds","10"]
    else:
        env["PLANETARY_SHADOW_WALK"]="1"
        argv+=["--neighbor",str(a.neighbor),"--seconds","90","--capture-dir",str(dst)]
    p=subprocess.run(argv,cwd=a.exe.parent,env=env,text=True,capture_output=True,timeout=120 if not timing else 50)
    log=p.stdout+"\n"+p.stderr;(dst/"run.log").write_text(log,encoding="utf-8")
    expected="12157 triangles" if weathered else "12191 triangles"
    if p.returncode or "GPU type DiscreteGpu" not in log or not any("ROCK PATCH SOL4" in line and expected in line for line in log.splitlines()):
        raise ValueError(f"{name}: failed/incorrect mesh {p.returncode} {log[-1000:]}")
    if ("MSAA on: 2 samples" in log)!=(msaa==2):raise ValueError("Requested sample count not active")
    return dst

def frames(dst):
    paths=[dst/f"walk-{i:03}.png" for i in range(30)]
    if not all(x.is_file() for x in paths):raise ValueError("Missing walk frame "+str(dst))
    return paths

def pix(p):return np.asarray(Image.open(p).convert("RGB"))
def mask(p):
    m=pix(p)
    return (m[:,:,0]>250)&(m[:,:,1]<5)&(m[:,:,2]>250)

def erode(m):
    # Complete 5x5 support; avoid silhouette boundaries and image padding.
    p=np.pad(m,2)
    return np.logical_and.reduce([p[y:y+m.shape[0],x:x+m.shape[1]] for y in range(5) for x in range(5)])

def rms(x):return float(np.sqrt(np.mean(np.square(x,dtype=np.float64))))

def walk(a):
    folders={}
    for name,b,mask_on,factor in (("A",False,False,1),("B",True,False,1),
        ("B-repeat",True,False,1),("A-repeat",False,False,1),
        ("A-high",False,False,2),("B-high",True,False,2),
        ("A-mask",False,True,1),("B-mask",True,True,1)):
        folders[name]=launch(a,name,b,mask_on,factor)
        print("WALK",name,flush=True)
    score(a,folders)

def score(a,folders):
    poses={k:sha(v/"shadow-walk.csv") for k,v in folders.items()}
    if len(set(poses.values()))!=1:raise ValueError("Camera/light traces differ")
    f={k:frames(v) for k,v in folders.items()}
    repeat={k:all(sha(p)==sha(q) for p,q in zip(f[k],f[k+"-repeat"])) for k in ("A","B")}
    still={k:all(sha(f[k][i])==sha(f[k][0]) for i in (1,2)) and all(sha(f[k][i])==sha(f[k][27]) for i in (28,29)) for k in ("A","B")}
    if not all(repeat.values()) or not all(still.values()):raise ValueError("Replay/still frames differ")
    previous=None;spatial=[];temporal=[]
    for i in range(30):
        low={k:pix(f[k][i]).astype(np.float32) for k in ("A","B")}
        high={k:pix(f[k+"-high"][i]).astype(np.float32) for k in ("A","B")}
        h,w,_=low["A"].shape
        if any(v.shape!=(2*h,2*w,3) for v in high.values()):raise ValueError("Incorrect reference footprint")
        common=erode(mask(f["A-mask"][i])&mask(f["B-mask"][i]))
        # Frozen central region, away from screen edges. Reference is area-average, not display-sharpened.
        roi=np.zeros_like(common);roi[h//3:3*h//4,w//4:3*w//4]=True
        common &= roi
        error={k:low[k]-high[k].reshape(h,2,w,2,3).mean(axis=(1,3)) for k in ("A","B")}
        spatial.append({"frame":i,"common_pixels":int(common.sum()),"status":"MEASURED" if common.sum()>=100 else "NOT_MEASURED",
                        **({k:rms(error[k][common]) for k in ("A","B")} if common.sum()>=100 else {})})
        if previous is not None and 3<=i<=26:
            prev_mask,prev_error=previous;support=common&prev_mask
            # Never loosen the support gate or silently score a missing transition.
            temporal.append({"frame":i,"common_pixels":int(support.sum()),"status":"MEASURED" if support.sum()>=100 else "NOT_MEASURED",
                             **({k:rms((error[k]-prev_error[k])[support]) for k in ("A","B")} if support.sum()>=100 else {})})
        previous=(common,error)
    continuous=[v for v in temporal if v["frame"]>=4 and v["status"]=="MEASURED"]
    measured_spatial=[v for v in spatial if v["status"]=="MEASURED"]
    report={"status":"HOLD","pose_sha":next(iter(poses.values())),"pose_hashes":poses,
        "all_replay_exact":repeat,"still_exact":still,"spatial":spatial,"temporal_proxy":temporal,
        "mean_spatial":{k:float(np.mean([v[k] for v in measured_spatial])) if measured_spatial else None for k in ("A","B")},
        "mean_temporal_proxy":{k:float(np.mean([v[k] for v in continuous])) if continuous else None for k in ("A","B")},
        "continuous_measured":len(continuous),"continuous_expected":23,"frame3":temporal[0],"limits":"Screen-space residual change on common eroded rock predicates, not world reprojection or independent per-object mask. Frame 3 is separately reported."}
    (a.out/"walk-receipt.json").write_text(json.dumps(report,indent=2))
    print(json.dumps({k:v for k,v in report.items() if k not in ("spatial","temporal_proxy")},indent=2),flush=True)

def timing(a):
    rows=[]
    for i,letter in enumerate("AAABBABAAB"):
        # AA baseline repeat, ABBA then BAAB. Runs are fresh, with no capture readback.
        dst=launch(a,f"{i+1:02}-{letter}",letter=="B",timing=True)
        raw=list(csv.DictReader((dst/"gpu.csv").open()))
        fields=("shadow_ms","picture_ms","gpu_ms")
        values=[]
        for index,row in enumerate(raw):
            if int(row["frame_id"])!=index:raise ValueError("Noncontiguous GPU rows")
            v=[float(row[k]) for k in fields]
            if not all(math.isfinite(x) and x>=0 for x in v) or abs(v[0]+v[1]-v[2])>0.000002:raise ValueError("Invalid timestamp row")
            values.append(v)
        if len(values)<320:raise ValueError("Insufficient GPU frames")
        selected=np.array(values[120:320])
        rows.append({"run":i+1,"mode":letter,"available":len(values),"frame_range":[120,319],
                     "p50":dict(zip(fields,np.median(selected,axis=0).tolist())),
                     "p95":dict(zip(fields,np.percentile(selected,95,axis=0,method="higher").tolist())),
                     "csv_sha":sha(dst/"gpu.csv")})
        print("TIMING",rows[-1],flush=True)
    a_rows=[x for x in rows if x["mode"]=="A"];b_rows=[x for x in rows if x["mode"]=="B"]
    stats={k:{m:float(np.median([x[k]["gpu_ms"] for x in s])) for m,s in (("A",a_rows),("B",b_rows))} for k in ("p50","p95")}
    report={"status":"HOLD","runs":rows,"median_run_statistics":stats,
        "relative_delta":{k:stats[k]["B"]/stats[k]["A"]-1 for k in stats},
        "limits":"Capture-free static GPU timestamps, no FPS/display latency or moving-camera timing."}
    (a.out/"timing-receipt.json").write_text(json.dumps(report,indent=2))
    print(json.dumps({k:v for k,v in report.items() if k!="runs"},indent=2),flush=True)

if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--mode",choices=("walk","timing","score"),required=True)
    for k in ("exe","terrain","neighbor","assets","scene","view","out"):p.add_argument("--"+k,type=Path,required=True)
    a=p.parse_args()
    for k in ("exe","terrain","neighbor","assets","scene","view","out"):setattr(a,k,getattr(a,k).resolve())
    if a.mode!="score":a.out.mkdir(parents=True,exist_ok=False)
    inputs={k:sha(getattr(a,k)) for k in ("exe","terrain","neighbor","scene","view")}
    inputs["dll"]=sha(a.exe.with_suffix(".dll"));inputs["terrain_payload"]=sha(a.terrain.with_suffix(".f32"));inputs["neighbor_payload"]=sha(a.neighbor.with_suffix(".f32"))
    if a.mode=="score":
        if inputs!=json.loads((a.out/"inputs.json").read_text()):raise ValueError("Rescore inputs differ")
        score(a,{k:a.out/k for k in ("A","B","A-repeat","B-repeat","A-high","B-high","A-mask","B-mask")})
    else:
        (a.out/"inputs.json").write_text(json.dumps(inputs,indent=2))
        (walk if a.mode=="walk" else timing)(a)
