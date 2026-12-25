"""MSAA2x continuation of the fixed world-point experiment."""
import argparse
import csv
import json
import math
from importlib import import_module
from pathlib import Path
import numpy as np

render=import_module("proto-sol4-weathered-validation")
world=import_module("proto-sol4-world-temporal")

def motion(a):
    folders={}
    for name,erosion in (("A",False),("B",True),("B-repeat",True),("A-repeat",False)):
        folders[name]=render.launch(a,name,erosion,msaa=2)
        print("MSAA WALK",name,flush=True)
    for k in ("A","B"):folders[k+"-high"]=a.prior/(k+"-high")
    world.score(a,folders)
    old=json.loads((a.prior/"world-temporal-receipt-rescore.json").read_text())
    current=json.loads((a.out/"world-temporal-receipt.json").read_text())
    if any(old[k]!=current[k] for k in ("pose_sha","anchor_pairs","visibility_checks","moving_expected","moving_measured","spatial_support")):
        raise ValueError("Not the identical world-point cohort")
    for x,y in zip(old["transition_results"],current["transition_results"]):
        if any(x[k]!=y[k] for k in ("frame","paired_points","ids","status")):
            raise ValueError("Changed transition support")
    summary={"old_1x":old["pooled_moving_residual_rms"],"new_2x":current["pooled_moving_residual_rms"],
        "old_relative_delta":old["relative_delta"],"new_relative_delta":current["relative_delta"],
        "same_world_support":True,"gate":current["sampled_temporal_gate"],
        "relative_B2_vs_B1":current["pooled_moving_residual_rms"]["B"]/old["pooled_moving_residual_rms"]["B"]-1,
        "relative_B2_vs_A1":current["pooled_moving_residual_rms"]["B"]/old["pooled_moving_residual_rms"]["A"]-1,
        "prior_sha":render.sha(a.prior/"world-temporal-receipt-rescore.json"),
        "receipt_sha":render.sha(a.out/"world-temporal-receipt.json")}
    (a.out/"msaa-motion-summary.json").write_text(json.dumps(summary,indent=2))
    print(json.dumps(summary,indent=2),flush=True)

def timing(a):
    # AA control followed by a mirrored four-way experiment: identical camera, no captures.
    modes=("A1","A1","A1","A2","B2","B1","B1","B2","A2","A1")
    rows=[]
    for i,m in enumerate(modes):
        folder=render.launch(a,f"{i+1:02}-{m}",m[0]=="B",timing=True,msaa=int(m[1]))
        raw=list(csv.DictReader((folder/"gpu.csv").open()))
        values=[]
        for j,row in enumerate(raw):
            v=[float(row[k]) for k in ("shadow_ms","picture_ms","gpu_ms")]
            if int(row["frame_id"])!=j or not all(math.isfinite(n) and n>=0 for n in v) or abs(v[0]+v[1]-v[2])>.000002:
                raise ValueError("Invalid timestamp row")
            values.append(v)
        if len(values)<320:raise ValueError("Insufficient timestamps")
        x=np.array(values[120:320])
        rows.append({"mode":m,"run":i+1,"available":len(values),"frame_range":[120,319],
                     "p50":np.median(x,axis=0).tolist(),
                     "p95":np.percentile(x,95,axis=0,method="higher").tolist(),
                     "csv_sha":render.sha(folder/"gpu.csv")})
        print("TIMING",rows[-1],flush=True)
    summary={q:{m:np.median([r[q] for r in rows if r["mode"]==m],axis=0).tolist() for m in ("A1","A2","B1","B2")} for q in ("p50","p95")}
    delta={q:{"geometry_1x":summary[q]["B1"][2]/summary[q]["A1"][2]-1,
              "geometry_2x":summary[q]["B2"][2]/summary[q]["A2"][2]-1,
              "msaa_for_B":summary[q]["B2"][2]/summary[q]["B1"][2]-1}
              for q in summary}
    report={"status":"HOLD","columns":["shadow_ms","picture_ms","gpu_ms"],
        "runs":rows,"median_run_statistics":summary,"relative_delta":delta,
        "limits":"Static GPU timestamps, no FPS or motion timing. MSAA cost is separate from geometry cost."}
    (a.out/"msaa-timing-receipt.json").write_text(json.dumps(report,indent=2))
    print(json.dumps({k:v for k,v in report.items() if k!="runs"},indent=2),flush=True)

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--mode",choices=("motion","timing"),required=True)
    for k in ("exe","terrain","neighbor","assets","scene","view","ids","prior","out"):p.add_argument("--"+k,type=Path,required=True)
    a=p.parse_args()
    for k in ("exe","terrain","neighbor","assets","scene","view","ids","prior","out"):setattr(a,k,getattr(a,k).resolve())
    a.out.mkdir(parents=True,exist_ok=False)
    a.score_only=False
    (motion if a.mode=="motion" else timing)(a)
if __name__=="__main__":main()
