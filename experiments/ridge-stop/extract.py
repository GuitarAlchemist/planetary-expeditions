from PIL import Image
from pathlib import Path
import numpy as np, json, hashlib, math, argparse
p=argparse.ArgumentParser();p.add_argument("native");p.add_argument("visual_description");p.add_argument("out");args=p.parse_args()
native=Path(args.native); raw=native.read_bytes(); meta=json.loads(Path(args.visual_description).read_text())
assert hashlib.sha256(raw).hexdigest()==meta["source"]["sha256"]=="16a1aa66c3f48c1bca252795827db7b417876217aff0f5e1aff18027fab2327b"
im=Image.open(native); a=np.asarray(im)
assert a.dtype==np.float32 and a.shape==(meta["rows"],meta["columns"])
assert tuple(im.tag_v2[33550][:2])==(20.,20.)
# Compute the local grid independently from the native pixel corner and scale.
R=3396190
lat=math.radians(meta["anchor"]["LatitudeDeg"])
lon=math.radians(meta["anchor"]["LongitudeDegEast"])
_,_,_,x0,y0,_=im.tag_v2[33922]
f={"firstPixelEast":(x0+10-R*lon)*math.cos(lat),"firstPixelNorth":y0-10-R*lat,"eastPerColumn":20*math.cos(lat),"northPerRow":-20}
assert all(abs(f[key]-meta["localFrame"][key])<1e-7 for key in f)
dx=f["eastPerColumn"];dy=f["northPerRow"]
az=math.radians(228.2); e=11720*math.sin(az); n=11720*math.cos(az)
cc=round((e-f["firstPixelEast"])/dx);rr=round((n-f["firstPixelNorth"])/dy)
nodata=np.float32(float(im.tag_v2[42113].rstrip("\x00")))
valid=np.isfinite(a)&(a!=nodata)
cands=[]
for r in range(rr-12,rr+13):
 for c in range(cc-12,cc+13):
  patch=a[r-20:r+21,c-20:c+21]
  if patch.shape!=(41,41) or not valid[r-20:r+21,c-20:c+21].all():continue
  pad=a[r-2:r+3,c-2:c+3]
  slope=max(np.max(np.abs(np.diff(pad,axis=0)))/20,np.max(np.abs(np.diff(pad,axis=1)))/dx)
  if slope>.28:continue
  cands.append((math.hypot((r-rr)*20,(c-cc)*dx),float(slope),r,c))
assert cands,"No locally supported pad"
_,slope,r,c=min(cands)
out=Path(args.out);out.mkdir(parents=True,exist_ok=False)
patch=a[r-20:r+21,c-20:c+21].astype('<f4').tobytes()
east=f["firstPixelEast"]+c*dx;north=f["firstPixelNorth"]+r*dy
m={"anchor":meta["anchor"],"columns":41,"rows":41,"noData":meta["noData"],"sha256":hashlib.sha256(patch).hexdigest(),"source":dict(meta["source"],firstColumn=c-20,firstRow=r-20),"localFrame":{"firstPixelEast":east-20*dx,"firstPixelNorth":north-20*dy,"eastPerColumn":dx,"northPerRow":dy}}
(out/"ridge.f32").write_bytes(patch);(out/"ridge.json").write_text(json.dumps(m,indent=2))
R=3396190; lat=m["anchor"]["LatitudeDeg"]+math.degrees(north/R);lon=m["anchor"]["LongitudeDegEast"]+math.degrees(east/(R*math.cos(math.radians(m["anchor"]["LatitudeDeg"]))))
receipt={"pad_native_row":r,"pad_native_column":c,"pad_east_m":east,"pad_north_m":north,"distance_m":math.hypot(east,north),"approx_latitude_deg":lat,"approx_longitude_east_deg":lon,"elevation_m":float(a[r,c]),"pad_max_axis_grade":slope,"native_valid_samples":1681,"cells":1600,"patch_sha256":m["sha256"],"source_sha256":meta["source"]["sha256"],"target":"Provisional ridge vicinity along Sol4 candidate bearing; NOT registered to user's mountain"}
(out/"receipt.json").write_text(json.dumps(receipt,indent=2));print(json.dumps(receipt,indent=2))
