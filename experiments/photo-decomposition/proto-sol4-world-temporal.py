"""Track matched physical points through the stable Sol4 camera walk."""
import argparse
import csv
import json
from importlib import import_module
from pathlib import Path
import numpy as np

render=import_module("proto-sol4-weathered-validation")
ids=import_module("proto-sol4-piece-id-walk")

class Mesh:
    def __init__(self,path):
        r=np.fromfile(path,dtype=np.dtype([("id","<i4"),("p","<f4",(3,3))]))
        self.id=r["id"]
        self.tri=r["p"].astype(np.float64)
        self.e1=self.tri[:,1]-self.tri[:,0];self.e2=self.tri[:,2]-self.tri[:,0]
    def hit(self,eye,ray):
        p=np.cross(ray,self.e2);det=np.einsum("ij,ij->i",self.e1,p)
        valid=np.abs(det)>1e-10
        inv=np.divide(1.,det,out=np.zeros_like(det),where=valid)
        offset=eye-self.tri[:,0];q=np.cross(offset,self.e1)
        u=np.einsum("ij,ij->i",offset,p)*inv
        v=np.einsum("ij,j->i",q,ray)*inv
        t=np.einsum("ij,ij->i",self.e2,q)*inv
        hit=valid&(u>=-1e-7)&(v>=-1e-7)&(u+v<=1+1e-7)&(t>.1)
        if not hit.any():return None
        index=int(np.argmin(np.where(hit,t,np.inf)))
        return int(self.id[index]),float(t[index])

def camera(pose,h,w,fov):
    eye=np.array([float(pose[k]) for k in ("eyeX","eyeY","eyeZ")])
    forward=ids.normalized(np.array([float(pose[k]) for k in ("lookX","lookY","lookZ")]))
    right=ids.normalized(np.cross(forward,[0.,1.,0.]))
    up=np.cross(right,forward);ty=np.tan(np.deg2rad(fov/2))
    return eye,forward,right,up,ty*w/h,ty

def ray_at(cam,x,y,w,h):
    eye,f,r,u,tx,ty=cam
    return ids.normalized(f+r*((x+.5)*2/w-1)*tx+u*(1-(y+.5)*2/h)*ty)

def project(cam,p,w,h):
    eye,f,r,u,tx,ty=cam
    v=p-eye;z=np.dot(v,f)
    if z<=.1:return None
    return (float((1+np.dot(v,r)/z/tx)*w/2-.5),float((1-np.dot(v,u)/z/ty)*h/2-.5))

def valid_id(m,x,y,id):
    ix,iy=int(np.floor(x)),int(np.floor(y))
    if not (1<=ix<m.shape[1]-2 and 1<=iy<m.shape[0]-2):return False
    return bool(np.all(m[iy-1:iy+3,ix-1:ix+3]==id))

def sample(im,x,y):
    ix,iy=int(np.floor(x)),int(np.floor(y));dx=x-ix;dy=y-iy
    return (1-dy)*((1-dx)*im[iy,ix]+dx*im[iy,ix+1])+dy*((1-dx)*im[iy+1,ix]+dx*im[iy+1,ix+1])

def score(a,folders):
    mask_root=a.ids
    receipt=json.loads((mask_root/"receipt.json").read_text())
    if not receipt["beauty_exact"] or not receipt["repeat_exact"]:raise ValueError("Unvalidated ID source")
    row_sha=next(iter(receipt["pose_hashes"].values()))
    for folder in list(folders.values())+[mask_root/"A",mask_root/"B"]:
        if render.sha(folder/"shadow-walk.csv")!=row_sha:raise ValueError("Unmatched pose path")
    frames={k:render.frames(v) for k,v in folders.items()}
    replay={k:all(render.sha(x)==render.sha(y) for x,y in zip(frames[k],frames[k+"-repeat"])) for k in ("A","B")}
    if not all(replay.values()):raise ValueError("Nonrepeatable beauty capture")
    poses=list(csv.DictReader((mask_root/"A/shadow-walk.csv").open()))
    maps={k:[ids.decode(mask_root/k/f"walk-{i:03}.png") for i in range(30)] for k in ("A","B")}
    h,w=maps["A"][0].shape;fov=json.loads(a.view.read_text())["approximate_linear_fov_deg"][1]
    cams=[camera(p,h,w,fov) for p in poses]
    stationary={i for i in range(1,len(poses)) if all(poses[i][k]==poses[i-1][k] for k in ("eyeX","eyeY","eyeZ","lookX","lookY","lookZ"))}
    mesh={k:Mesh(mask_root/k/"piece-triangles.bin") for k in ("A","B")}
    tracks=[];roundtrip=[];mirror_errors=[];anchor_rejections=0
    # Two predeclared track cohorts: each uses the identical pixel and ID in both variants
    # at its anchor, but a separate true physical surface point per geometry.
    for start,end in ((0,17),(18,29)):
        common=ids.interior(maps["A"][start])&ids.interior(maps["B"][start])&(maps["A"][start]==maps["B"][start])
        for id in np.unique(maps["A"][start][common]):
            y,x=np.where(common&(maps["A"][start]==id))
            for j in np.linspace(0,len(y)-1,min(8,len(y)),dtype=int):
                px,py=int(x[j]),int(y[j]);cam=cams[start];ray=ray_at(cam,px,py,w,h)
                points={}
                for k in ("A","B"):
                    hit=mesh[k].hit(cam[0],ray)
                    if hit is None or hit[0]!=id:break
                    point=cam[0]+ray*hit[1]
                    q=project(cam,point,w,h)
                    roundtrip.append(float(np.hypot(q[0]-px,q[1]-py)))
                    mirror_errors.append(abs((w-1-q[0])-px))
                    points[k]=point
                if len(points)!=2:anchor_rejections+=1;continue
                tracks.append({"start":start,"end":end,"id":int(id),"points":points})
    if anchor_rejections or max(roundtrip)>1e-5:raise ValueError("Anchor reprojection mismatch")
    if sum(x>.5 for x in mirror_errors)<.9*len(mirror_errors):raise ValueError("Mirror mutation not rejected")
    previous={};spatial=[];rows=[];all_sq={"A":[],"B":[]};visibility_checks=0;occluded={"A":0,"B":0}
    for i in range(30):
        low={k:render.pix(frames[k][i]).astype(np.float32) for k in ("A","B")}
        high={k:render.pix(frames[k+"-high"][i]).astype(np.float32) for k in ("A","B")}
        if any(v.shape!=(2*h,2*w,3) for v in high.values()):raise ValueError("Bad high-res footprint")
        residual={k:low[k]-high[k].reshape(h,2,w,2,3).mean(axis=(1,3)) for k in ("A","B")}
        current={}
        for index,tr in enumerate(tracks):
            if not tr["start"]<=i<=tr["end"]:continue
            samples={}
            for k in ("A","B"):
                point=tr["points"][k];cam=cams[i];q=project(cam,point,w,h)
                if q is None or not valid_id(maps[k][i],*q,tr["id"]):occluded[k]+=1;break
                # Confirm that this is still the nearest labeled surface, not the back of the
                # same rock or a nearer rock. GPU ID also excludes unassigned occluders at footprint.
                d=point-cam[0];distance=float(np.linalg.norm(d));hit=mesh[k].hit(cam[0],d/distance)
                visibility_checks+=1
                if hit is None or hit[0]!=tr["id"] or abs(hit[1]-distance)>.002:
                    occluded[k]+=1;break
                samples[k]=sample(residual[k],*q)
            if len(samples)==2:current[index]=samples
        spatial.append({"frame":i,"paired_points":len(current)})
        if i not in (0,18):
            common=sorted(set(previous)&set(current))
            cohort_ids=len({tracks[j]["id"] for j in common})
            if len(common)<16 or cohort_ids<3:
                rows.append({"frame":i,"paired_points":len(common),"ids":cohort_ids,"status":"NOT_MEASURED"})
            else:
                sq={k:np.array([(current[j][k]-previous[j][k])**2 for j in common]) for k in ("A","B")}
                r={"frame":i,"paired_points":len(common),"ids":cohort_ids,"status":"MEASURED",
                   **{k:float(np.sqrt(sq[k].mean())) for k in ("A","B")}}
                rows.append(r)
                if i not in stationary:
                    for k in ("A","B"):all_sq[k].append(sq[k])
        previous=current
    moving=[r for r in rows if r["frame"] not in stationary]
    still=[r for r in rows if r["frame"] in stationary]
    if any(r["status"]!="MEASURED" or max(r["A"],r["B"])>1e-5 for r in still):raise ValueError("Still residual control failed")
    pooled={k:float(np.sqrt(np.concatenate(all_sq[k]).mean())) if all_sq[k] else None for k in ("A","B")}
    growth=pooled["B"]/pooled["A"]-1 if pooled["A"] else None
    all_measured=all(r["status"]=="MEASURED" for r in moving)
    report={"status":"HOLD","pose_sha":row_sha,"exact_replay":replay,"anchor_pairs":len(tracks),
            "anchor_rejections":anchor_rejections,"roundtrip_max_px":max(roundtrip),
            "mirror_mutant_rejected":sum(x>.5 for x in mirror_errors),"mirror_mutant_total":len(mirror_errors),
            "visibility_checks":visibility_checks,"first_failure_exclusions":occluded,"stationary_frames":sorted(stationary),"spatial_support":spatial,
            "transition_results":rows,"moving_measured":sum(r["status"]=="MEASURED" for r in moving),"moving_expected":len(moving),
            "pooled_moving_residual_rms":pooled,"relative_delta":growth,
            "sampled_temporal_gate":"PASS" if all_measured and growth is not None and growth<=.05 else "HOLD",
            "limits":"Paired anchor pixel/ID, independently projected physical point within each geometry; not exactly same world point between changed shapes. Sampled interior surfaces only, not full-frame or silhouette temporal QA."}
    receipt_path=a.out/("world-temporal-receipt-rescore.json" if a.score_only else "world-temporal-receipt.json")
    if receipt_path.exists():raise ValueError("Refusing to overwrite receipt")
    receipt_path.write_text(json.dumps(report,indent=2))
    print(json.dumps({k:v for k,v in report.items() if k not in ("spatial_support","transition_results")},indent=2))

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("exe","terrain","neighbor","assets","scene","view","ids","out"):p.add_argument("--"+k,type=Path,required=True)
    p.add_argument("--score-only",action="store_true")
    a=p.parse_args()
    for k in ("exe","terrain","neighbor","assets","scene","view","ids","out"):setattr(a,k,getattr(a,k).resolve())
    names=(("A",False,1),("B",True,1),("B-repeat",True,1),("A-repeat",False,1),("A-high",False,2),("B-high",True,2))
    if not a.score_only:
        a.out.mkdir(parents=True,exist_ok=False)
        folders={}
        for name,weathered,factor in names:
            folders[name]=render.launch(a,name,weathered,factor=factor)
            print("BEAUTY",name,flush=True)
    else:folders={n:a.out/n for n,_,_ in names}
    score(a,folders)

if __name__=="__main__":main()
