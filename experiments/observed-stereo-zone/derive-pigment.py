"""Estimate two-family apparent pigment recipes on separate pinned Sol15/Sol16 spatial splits.
Uses geometry-only class masks and native RGGB radiance, not per-vertex photo colors.
"""
import argparse, hashlib, json, sys, xml.etree.ElementTree as ET
from pathlib import Path
import numpy as np
def require(condition, message):
    if not condition: raise ValueError(message)

def summarize(a, part, name):
    require(len(a)>0 and np.isfinite(a).all() and (a>0).all(), f"empty/nonfinite/nonpositive {part}/{name} radiance bin")
    return {"n":len(a),"channel_median":np.median(a,axis=0).tolist(),"chromaticity_median_RG_BG":np.median(a[:,[0,2]]/a[:,1,None],axis=0).tolist()}

def write_receipt(path, receipt):
    payload=json.dumps(receipt,indent=2,allow_nan=False)
    with path.open("x",encoding="utf-8") as out: out.write(payload+"\n")
    return payload

def fit(a,y):
    require(len(y)>=3 and np.isfinite(a).all() and np.isfinite(y).all(), "insufficient finite plane samples")
    plane,_,rank,_=np.linalg.lstsq(a,y,rcond=None)
    require(rank==3 and np.isfinite(plane).all(), "degenerate plane fit")
    return plane

def selftest():
    import tempfile
    def refuse(action):
        try: action()
        except (ValueError, FileExistsError): return
        raise RuntimeError("invalid derivation input accepted")
    require(summarize(np.ones((2,3)),"calibration","soil")["n"]==2,"finite bin failed")
    refuse(lambda: summarize(np.empty((0,3)),"holdout","raised"))
    refuse(lambda: summarize(np.array([[1,np.nan,1]]),"holdout","soil"))
    refuse(lambda: summarize(np.array([[1,0,1]]),"holdout","soil"))
    require(np.allclose(fit(np.eye(3),np.array([1.,2.,3.])),[1,2,3]),"full rank fit failed")
    refuse(lambda:fit(np.ones((3,3)),np.ones(3)))
    with tempfile.TemporaryDirectory() as directory:
        out=Path(directory)/"receipt.json";write_receipt(out,{"test":True});before=out.read_bytes()
        refuse(lambda:write_receipt(out,{"test":False}));require(out.read_bytes()==before,"receipt overwritten")
        refuse(lambda:write_receipt(Path(directory)/"nan.json",{"invalid":float("nan")}))
    print("PASS: finite/nonempty radiance, rank, exclusive receipt and nonfinite output guards")

if sys.argv[1:]==["--selftest"]:
    selftest()
    raise SystemExit(0)

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument("--sol",choices=["15","16"],default="16")
parser.add_argument("--source",type=Path,required=True)
parser.add_argument("--rad",type=Path,required=True)
parser.add_argument("--out",type=Path,required=True)
args=parser.parse_args(); p=args.source
require(not args.out.exists(), "output receipt already exists; choose a new file")
contracts={
    "16": {"xyr.IMG":"69654fa2891ee559d29f09400e366b17f93577bd8f8e69086b09863f3653a37a",
           "xyr.xml":"b4acdbf77abcb6abea3144db58f944b4c02e587a1eadf91fdf001710cc32dfde",
           "rad.xml":"335a0a9383d32c2656f16d9b6617fbe85e4da66fb447ed50ac2943d04643efe1",
           "rad":"6341a46997bd11c525fb05a53cda4e82dd06b97f0f09fbafa49d3675cedc0381"},
    "15": {"xyr.IMG":"a3ccf71a68d4a905d25331dfa0c4af977f3ca8d91c5927149d4162f6e1dc843d",
           "xyr.xml":"8158a659217717a9bca1fd3188e6199b7640620b305eae329e384b4f492d483d",
           "rad.xml":"704b3d8ff8fe9b62bc5b3a37e02afd854f6d6a9298e5193a9ed4e424a413191e",
           "rad":"5f62b0e19b479b981b6d0d2d3bca5b6a3254c7bb7fc4f94f49e9cda8c431a6de"},
}
contract=contracts[args.sol]
pins={p/name: expected for name,expected in contract.items() if name!="rad"}
pins[args.rad]=contract["rad"]
for file,expected in pins.items():
    if hashlib.sha256(file.read_bytes()).hexdigest()!=expected:raise ValueError(f"unexpected SHA256: {file.name}")
r=ET.parse(p/"xyr.xml").getroot()
label=ET.parse(p/"rad.xml").getroot()
arr=label.find(".//{*}Array_2D_Image")
require(arr.find(".//{*}data_type").text=="SignedMSB2" and int(arr.find("{*}offset").text)==49440, "unexpected RAD layout")
require(label.find(".//{*}color_filter_array_type").text=="Bayer RGGB", "unexpected RAD Bayer pattern")
scale=float(arr.find(".//{*}scaling_factor").text);offset=float(arr.find(".//{*}value_offset").text)
require(np.isfinite(scale) and scale>0 and np.isfinite(offset), "invalid radiance scale/offset")
frame=[d for d in r.findall(".//{*}Coordinate_Space_Definition")
       if d.find(".//{*}Coordinate_Space_Present/{*}Coordinate_Space_Indexed/{*}coordinate_space_frame_type").text=="ROVER_NAV_FRAME"]
require(len(frame)==1, "expected exactly one rover navigation frame")
q=frame[0].find("{*}Quaternion_Plus_Direction")
require(q.find("{*}rotation_direction").text=="Forward", "unexpected quaternion direction")
qv=np.array([float(q.find("{*}"+k).text) for k in ["qsin1","qsin2","qsin3"]]);qw=float(q.find("{*}qcos").text)
n=np.sqrt(qw*qw+qv@qv);require(np.isfinite(n) and abs(n-1)<1e-4, "invalid unit quaternion");qw/=n;qv/=n
C=np.array([float(v.text) for v in r.find(".//{*}CAHVOR_Model/{*}Vector_Center")])
raw=np.moveaxis(np.memmap(p/"xyr.IMG",dtype=">f4",mode="r",offset=59328,shape=(3,1200,1648)),0,-1)
def world(P):
    v=P-C;v=v+2*qw*np.cross(qv,v)+2*np.cross(qv,np.cross(qv,v));return v[...,[1,2,0]]*[1,-1,-1]
# Ground plane estimated solely from measured geometry, not from pixels or masks.
sample=np.asarray(raw[::4,::4],float);valid=np.any(sample!=0,axis=2)&np.all(np.isfinite(sample),axis=2)
W=world(sample[valid]);A=np.column_stack([W[:,0],W[:,2],np.ones(len(W))]);Y=W[:,1]
plane=fit(A,Y)
for _ in range(6):
    residual=Y-A@plane;keep=(residual>=np.percentile(residual,10))&(residual<=np.percentile(residual,65));plane=fit(A[keep],Y[keep])
P=np.asarray(raw[::2,::2],float); V=np.any(P!=0,axis=-1)&np.all(np.isfinite(P),axis=-1);W=world(P)
height=W[...,1]-(plane[0]*W[...,0]+plane[1]*W[...,2]+plane[2])
R=np.memmap(args.rad,dtype=">i2",mode="r",offset=49440,shape=(1200,1648)).astype(float)
rgb=np.stack([R[::2,::2],.5*(R[::2,1::2]+R[1::2,::2]),R[1::2,1::2]],axis=-1)*scale+offset
valid=V&np.all(np.isfinite(rgb)&(rgb>.002),axis=-1)
dx=np.gradient(W,axis=1);dy=np.gradient(W,axis=0);normal=np.cross(dx,dy);N=np.linalg.norm(normal,axis=-1)
cos=np.divide(abs(normal[...,1]),N,out=np.zeros_like(N),where=N>0);valid&=cos>.8
masks={"soil":valid&(height>-.002)&(height<.004),"raised":valid&(height>.025)}
yy,xx=np.indices(V.shape);partition=(xx//80+yy//80)%2==0
rows={}
for part,split in (("calibration",partition),("holdout",~partition)):
    med={}
    for name,mask in masks.items():
        a=rgb[mask&split]
        med[name]=summarize(a,part,name)
    med["relative_raised_to_soil"]= (np.array(med["raised"]["channel_median"])/np.array(med["soil"]["channel_median"])).tolist()
    require(np.isfinite(med["relative_raised_to_soil"]).all(), f"nonfinite {part} ratios")
    rows[part]=med
receipt={"sol":int(args.sol),"source_sha256":contract,"radiance_scale":scale,"radiance_offset":offset,"ground_plane_xyz":plane.tolist(),"spatial_split":"checkerboard 160x160 native pixels, no holdout coefficients","classes":"near plane -2..4 mm vs >25 mm; upward-facing samples only, |normal.y|>.8","recipe":{"calibration_relative_rgb":rows["calibration"]["relative_raised_to_soil"],"base_illustrative_rgb":[.42,.30,.21]},"rows":rows,"limitations":"relative apparent spectral radiance, not albedo; no correction for local illumination or atmospheric scattering; no registered per-pixel texture; same acquisition split, not independent scene"}
print(write_receipt(args.out,receipt))
