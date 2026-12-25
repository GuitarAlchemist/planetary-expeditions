"""Real GPU piece-ID masks plus CPU triangle ray replay at a stable walk height."""
import argparse
import csv
import hashlib
import json
import os
from pathlib import Path
import subprocess
import numpy as np
from PIL import Image, ImageDraw, ImageFont

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def normalized(v):return v/np.linalg.norm(v)
def pix(p):return np.asarray(Image.open(p).convert("RGB"))
def stable_view(source):
    v=json.loads(source.read_text())
    eye=np.array(v["candidate_camera_enu_m"])
    axis=np.array(v["candidate_unit_axis_enu"])
    forward=normalized(np.array([-.7453494,-.6664091]))
    across=np.array([forward[1],-forward[0]])
    aim_en=np.array([4.990911,-5.155246])+7.65*forward-.72*across
    t=np.linalg.norm(aim_en-eye[:2])/np.linalg.norm(axis[:2])
    aim=eye+t*axis
    eye[2]+=.8
    v["candidate_camera_enu_m"]=eye.tolist()
    v["candidate_unit_axis_enu"]=normalized(aim-eye).tolist()
    v["activation"]="provisional same fixed slab target, nominal 2m walking height"
    return v

def capture(a,name,weathered,mode="ids",walk=True,stable=True):
    out=a.out/name;out.mkdir(parents=True)
    view=out/"view.json"
    view.write_text(json.dumps(stable_view(a.view) if stable else json.loads(a.view.read_text())))
    env={k:v for k,v in os.environ.items() if not k.upper().startswith("PLANETARY_")}
    env.update(PLANETARY_ROBOT_ASSETS=str(a.assets),PLANETARY_ROBOT_VIEW="terrain-walk" if walk else "pair",
        PLANETARY_ROBOT_HUD="0",PLANETARY_LOCAL_SOIL="1",PLANETARY_FOREGROUND_ROCKS="1",
        PLANETARY_ROCK_PATCH="sol4",PLANETARY_RELIEF_PEBBLES="1",PLANETARY_PEBBLE_SHAPES="families",
        PLANETARY_ROCK_LOOK=mode,PLANETARY_ROCK_CAP_STYLE="nonradial",PLANETARY_WEATHERED_SIDES="1" if weathered else "0")
    if mode=="ids":env["PLANETARY_ROCK_ID_EXPORT"]=str(out/"piece-triangles.bin")
    argv=[str(a.exe),str(a.scene),"--terrain",str(a.terrain),"--view",str(view),"--hidden","--capture-dir",str(out),"--seconds","90" if walk else "2"]
    if walk:
        env["PLANETARY_SHADOW_WALK"]="1"
        argv+=["--neighbor",str(a.neighbor)]
    p=subprocess.run(argv,cwd=a.exe.parent,env=env,text=True,capture_output=True,timeout=120)
    log=p.stdout+"\n"+p.stderr;(out/"run.log").write_text(log,encoding="utf-8")
    if p.returncode or "GPU type DiscreteGpu" not in log or (mode=="ids" and "ROCK PIECE IDS: 36 stable fixed pieces" not in log):
        raise ValueError(f"{name}: {p.returncode} {log[-1500:]}")
    expected="12157 triangles" if weathered else "12191 triangles"
    if not any("ROCK PATCH SOL4" in l and expected in l for l in log.splitlines()):raise ValueError("Incorrect geometry")
    return out

def decode(p):
    m=pix(p)
    g=m[:,:,1].astype(np.int16)
    code=(m[:,:,0]==255)&(m[:,:,2]==255)&(g>=6)&(g<=216)&(g%6==0)
    ids=np.where(code,g//6,0).astype(np.uint8)
    # Unexpected magenta sentinel is not an ID. Black or other pipeline colours are background.
    malformed=int(((m[:,:,0]==255)&(m[:,:,2]==255)&~code).sum())
    if malformed:raise ValueError(f"Malformed piece ID pixels {malformed}")
    return ids

def interior(ids):
    pad=np.pad(ids,1)
    h,w=ids.shape
    return (ids>0)&np.logical_and.reduce([pad[y:y+h,x:x+w]==ids for y in range(3) for x in range(3)])

def oracle(export, ids, pose, fov):
    records=np.fromfile(export,dtype=np.dtype([("id","<i4"),("p","<f4",(3,3))]))
    tri=records["p"].astype(np.float64)
    if set(records["id"].tolist())!=set(range(1,37)):raise ValueError("Incomplete mesh identities")
    eye=np.array([float(pose[k]) for k in ("eyeX","eyeY","eyeZ")])
    forward=normalized(np.array([float(pose[k]) for k in ("lookX","lookY","lookZ")]))
    right=normalized(np.cross(forward,[0.,1.,0.]))
    up=np.cross(right,forward)
    h,w=ids.shape
    e1=tri[:,1]-tri[:,0];e2=tri[:,2]-tri[:,0]
    q0=eye-tri[:,0];q=np.cross(q0,e1)
    good=interior(ids);checked=0;wrong=[]
    for id in sorted(np.unique(ids[good])):
        y,x=np.where(good&(ids==id))
        indices=np.linspace(0,len(y)-1,min(12,len(y)),dtype=int)
        for j in indices:
            px,py=int(x[j]),int(y[j])
            ray=normalized(forward+right*((px+.5)*2/w-1)*np.tan(np.deg2rad(fov/2))*w/h+
                up*(1-(py+.5)*2/h)*np.tan(np.deg2rad(fov/2)))
            cross=np.cross(ray,e2);det=np.einsum("ij,ij->i",e1,cross)
            valid=np.abs(det)>1e-10
            inv=np.divide(1.,det,out=np.zeros_like(det),where=valid)
            u=np.einsum("ij,ij->i",q0,cross)*inv
            v=(q@ray)*inv;t=np.einsum("ij,ij->i",e2,q)*inv
            hit=valid&(u>=-1e-7)&(v>=-1e-7)&(u+v<=1+1e-7)&(t>.1)
            predicted=int(records["id"][np.argmin(np.where(hit,t,np.inf))]) if hit.any() else 0
            checked+=1
            if predicted!=id:wrong.append({"x":px,"y":py,"gpu":int(id),"cpu":predicted})
    return {"checked":checked,"mismatches":wrong,"visible_ids":[int(v) for v in np.unique(ids) if v],
            "identified_pixels":int((ids>0).sum())}

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for k in ("exe","terrain","neighbor","assets","scene","view","old-beauty","out"):p.add_argument("--"+k,type=Path,required=True)
    a=p.parse_args()
    for k in ("exe","terrain","neighbor","assets","scene","view","old_beauty","out"):setattr(a,k,getattr(a,k).resolve())
    a.out.mkdir(parents=True,exist_ok=False)
    # Historical beauty regression is separate from the new stabilized walk.
    beauty=capture(a,"beauty",True,"1",False,False)
    stock_exact=sha(beauty/"01-applied.png")==sha(a.old_beauty)
    folders={n:capture(a,n,b) for n,b in (("A",False),("B",True),("B-repeat",True))}
    poses={n:sha(d/"shadow-walk.csv") for n,d in folders.items()}
    if len(set(poses.values()))!=1:raise ValueError("Pose traces differ")
    rows=list(csv.DictReader((folders["B"]/"shadow-walk.csv").open()))
    first_delta=abs(float(rows[3]["eyeY"])-float(rows[2]["eyeY"]))
    result={"status":"HOLD","beauty_exact":stock_exact,"pose_hashes":poses,"first_step_vertical_m":first_delta,
            "repeat_exact":all(sha(folders["B"]/f"walk-{i:03}.png")==sha(folders["B-repeat"]/f"walk-{i:03}.png") for i in range(30)),
            "frames":{}}
    fov=json.loads(a.view.read_text())["approximate_linear_fov_deg"][1]
    for n in ("A","B"):
        folder=folders[n]
        results={}
        for i in (0,3,10,18,26,29):
            im=decode(folder/f"walk-{i:03}.png")
            results[str(i)]=oracle(folder/"piece-triangles.bin",im,rows[i],fov)
        result["frames"][n]=results
    # Deliberately relabel the first slab in the input map; the independent rays must detect it.
    raw=decode(folders["B"]/"walk-010.png")
    mutated=raw.copy(); mutated[raw==1]=2
    negative=oracle(folders["B"]/"piece-triangles.bin",mutated,rows[10],fov)
    mutation={"control":"replace visible ID 1 with ID 2","checked":negative["checked"],
              "mismatch_count":len(negative["mismatches"]),"examples":negative["mismatches"][:4]}
    (a.out/"id-swap-negative.json").write_text(json.dumps(mutation,indent=2))
    if not negative["mismatches"]: raise ValueError("ID swap mutation survived")
    (a.out/"receipt.json").write_text(json.dumps(result,indent=2))
    print(json.dumps(result,indent=2))
    # False-colour visualization only; raw exact IDs remain in the original PNGs.
    board=Image.new("RGB",(1600,650),(20,24,32));draw=ImageDraw.Draw(board)
    font=ImageFont.truetype("segoeui.ttf",20)
    palette=np.zeros((37,3),dtype=np.uint8)
    for i in range(1,37):palette[i]=[(i*73)%220+30,(i*113)%220+30,(i*149)%220+30]
    for i,n in enumerate(("A","B")):
        im=decode(folders[n]/"walk-010.png")
        board.paste(Image.fromarray(palette[im]),(i*800,42))
        draw.text((i*800+10,8),("Original" if n=="A" else "Eroded")+" | piece-ID debug, frame 10",font=font,fill="white")
    board.save(a.out/"piece-id-board.png")

if __name__=="__main__":main()
