"""Independent double-precision site-telemetry oracle; no global registration or GPU.
Checks native camera-relative rays against translated site points and C# CLI camera positions.
Inputs remain private; only code belongs in git.
"""
import argparse
import hashlib
import json
import re
import xml.etree.ElementTree as ET
from pathlib import Path
import numpy as np

PINS = {
    15: ("8158a659217717a9bca1fd3188e6199b7640620b305eae329e384b4f492d483d",
         "a3ccf71a68d4a905d25331dfa0c4af977f3ca8d91c5927149d4162f6e1dc843d", 110, 4),
    16: ("b4acdbf77abcb6abea3144db58f944b4c02e587a1eadf91fdf001710cc32dfde",
         "69654fa2891ee559d29f09400e366b17f93577bd8f8e69086b09863f3653a37a", 386, 8),
}
def read(folder, sol):
    label_sha, point_sha,drive,pose=PINS[sol]
    for name,digest in [("xyr.xml",label_sha),("xyr.IMG",point_sha)]:
        if hashlib.sha256((folder/name).read_bytes()).hexdigest()!=digest:
            raise ValueError(f"wrong source: Sol{sol}/{name}")
    doc=ET.parse(folder/"xyr.xml")
    text=lambda node,name:node.find(".//{*}"+name).text
    definitions=[x for x in doc.findall(".//{*}Coordinate_Space_Definition")
                 if text(x.find("{*}Coordinate_Space_Present"),"coordinate_space_frame_type")=="ROVER_NAV_FRAME"]
    frame,=definitions
    def indices(node):
        return {text(i,"index_id"):int(text(i,"index_value_number")) for i in node.findall(".//{*}Coordinate_Space_Index")}
    curr=indices(frame.find("{*}Coordinate_Space_Present"))
    ref=frame.find("{*}Coordinate_Space_Reference")
    site=indices(ref)["SITE"]
    assert text(ref,"coordinate_space_frame_type")=="SITE_FRAME"
    assert curr["SITE"]==site and curr["DRIVE"]==drive and curr["POSE"]==pose
    q=frame.find("{*}Quaternion_Plus_Direction")
    assert text(q,"rotation_direction")=="Forward"
    qw,qx,qy,qz=(float(text(q,n)) for n in ["qcos","qsin1","qsin2","qsin3"])
    norm=np.sqrt(qw**2+qx**2+qy**2+qz**2)
    w,x,y,z=np.array([qw,qx,qy,qz])/norm
    # Independent explicit quaternion rotation matrix (column-vector convention).
    rot=np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],
                  [2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],
                  [2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])
    assert np.max(abs(rot.T@rot-np.eye(3)))<1e-12 and np.linalg.det(rot)>0.999999
    t=np.array([float(x.text) for x in frame.find("{*}Vector_Origin_Offset")])
    model=doc.find(".//{*}CAHVOR_Model")
    C,A,H,V=[np.array([float(x.text) for x in model.find("{*}"+name)])
        for name in ["Vector_Center","Vector_Axis","Vector_Horizontal","Vector_Vertical"]]
    A=A/np.linalg.norm(A); R=H-(H@A)*A;R/=np.linalg.norm(R); U=np.cross(R,A); focal=np.linalg.norm(V-(V@A)*A)
    eye=rot@C+t
    points=np.memmap(folder/"xyr.IMG",mode="r",dtype=">f4",offset=59328,shape=(3,1200,1648))
    # Fixed native-grid holdout stride, no estimate from generated surfaces.
    p=np.moveaxis(points[:,::7,::7],0,-1).reshape(-1,3).astype(float)
    p=p[(p!=0).any(axis=1)&np.isfinite(p).all(axis=1)]
    return dict(site=site,drive=drive,pose=pose,t=t,rot=rot,C=C,eye=eye,p=p,A=A,R=R,U=U,focal=focal)

def world(ned): return np.asarray(ned)[...,[1,2,0]]*np.array([1,-1,-1])

def project(p,A,R,U,f):
    d=p@A
    assert d.min()>0
    return f*np.stack([p@R/d,-(p@U)/d],axis=1)

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument("--sol15",required=True,type=Path)
parser.add_argument("--sol16",required=True,type=Path)
parser.add_argument("--check-log",required=True,type=Path)
parser.add_argument("--out",required=True,type=Path)
args=parser.parse_args()
a,b=[read(folder,sol) for folder,sol in [(args.sol15,15),(args.sol16,16)]]
assert a["site"]==b["site"]==3
log=args.check_log.read_text(encoding="utf-8")
anchor=a["eye"]; delta=world(b["eye"]-anchor)
receipt={"status":"PASS_TELEMETRY_ONLY","site":3,"anchor_drive":110,"delta_world_m":delta.tolist(),"separation_m":float(np.linalg.norm(delta)),"tests":[]}
for zone in [a,b]:
    drive=zone["drive"]
    rot,t,eye,C,p,A,R,U,f=[zone[k] for k in ["rot","t","eye","C","p","A","R","U","focal"]]
    line,=[line for line in log.splitlines() if line.startswith(f"SITE_CAMERA site=3; drive={drive};")]
    def parse_vec(field):
        match=re.search(field+r"=<([^>]+)>",line)
        return np.array([float(x) for x in match.group(1).split(",")])
    camera_error=np.linalg.norm(parse_vec("camera_site_ned")-eye)
    offset_error=np.linalg.norm(parse_vec("offset_world_eus")-world(eye-anchor))
    assert camera_error<1e-5 and offset_error<1e-5
    site=p@rot.T+t
    inverse=(site-t)@rot
    inv=np.linalg.norm(inverse-p,axis=1).max()
    local=project(p-C,A,R,U,f)
    translated=world(site-anchor)
    eye_world=world(eye-anchor)
    axis,right,up=[world(rot@v) for v in [A,R,U]]
    proj=project(translated-eye_world,axis,right,up,f)
    reproj=np.linalg.norm(proj-local,axis=1).max()
    assert inv<1e-10 and reproj<1e-8
    # Wrong omission of offset or wrong direction must disagree with production by a substantial amount.
    omit=np.linalg.norm(parse_vec("camera_site_ned")-(rot@C))
    conjugate=np.linalg.norm(parse_vec("camera_site_ned")-(rot.T@C+t))
    assert omit>0.1 and conjugate>0.01
    receipt["tests"].append(dict(drive=drive,pose=zone["pose"],camera_site_ned_m=eye.tolist(),
        points_tested=len(p),camera_error_m=float(camera_error),offset_error_m=float(offset_error),
        inverse_max_m=float(inv),translation_reprojection_max_px=float(reproj),
        reject_omit_offset_m=float(omit),reject_conjugate_m=float(conjugate)))
args.out.write_text(json.dumps(receipt,indent=2)+"\n",encoding="utf-8")
print(json.dumps(receipt,indent=2))
