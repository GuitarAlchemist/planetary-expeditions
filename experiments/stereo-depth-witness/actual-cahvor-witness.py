"""Sparse, calibrated geometric stereo witness from two official RAD browse products.
Uses installed NumPy/Pillow, not OpenCV. No radiometry/material fitting.
"""
import argparse, hashlib, json
from datetime import datetime
from pathlib import Path
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image,ImageDraw

def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def norm(v): return v/np.linalg.norm(v,axis=-1,keepdims=True)
def tag(e): return e.tag.split("}")[-1]
def fields(root,name): return [e for e in root.iter() if tag(e)==name]
def value(root,name): return fields(root,name)[0].text

class Camera:
    def __init__(self,label,image):
        self.root=ET.parse(label).getroot()
        self.id=value(self.root,"logical_identifier")
        self.utc=value(self.root,"start_date_time")
        self.sequence=value(self.root,"sequence_id")
        self.command=value(self.root,"camera_product_id")
        model=fields(self.root,"Camera_Model_Parameters")[0]
        if value(model,"model_type")!="CAHVOR": raise ValueError("not CAHVOR")
        self.frame=[(value(e,"coordinate_space_frame_type"),[(value(i,"index_id"),value(i,"index_value_number")) for i in fields(e,"Coordinate_Space_Index")]) for e in fields(model,"Coordinate_Space_Reference")]
        if not self.frame:
            raise ValueError("no camera coordinate space")
        node=fields(model,"CAHVOR_Model")[0]
        self.c,self.a,self.h,self.v,self.o,self.r=[np.array([float(x.text) for x in e]) for e in node]
        if abs(np.linalg.norm(self.a)-1)>1e-5 or abs(np.linalg.norm(self.o)-1)>1e-5: raise ValueError("invalid unit axes")
        self.o=norm(self.o)
        dims={value(e,"axis_name"):int(value(e,"elements")) for e in fields(self.root,"Axis_Array")}
        pic=Image.open(image)
        if pic.size!=(dims["Sample"],dims["Line"]) or pic.mode!="RGB": raise ValueError("browse pixel grid mismatch")
        self.rgb=np.asarray(pic)
        self.gray=self.rgb.astype(np.float32)@np.array([.299,.587,.114],np.float32)
        self.label_sha,self.image_sha=sha(label),sha(image)
    def project(self,d):
        xi=d@self.o; perpendicular=d-xi[...,None]*self.o
        tau=np.sum(perpendicular**2,axis=-1)/xi**2
        mu=self.r[0]+self.r[1]*tau+self.r[2]*tau*tau
        distorted=d+mu[...,None]*perpendicular
        a=distorted@self.a
        return np.stack((distorted@self.h/a,distorted@self.v/a),axis=-1)
    def ray(self,xy):
        x,y=np.asarray(xy)
        ray=norm(np.cross(self.h-x*self.a,self.v-y*self.a))
        if ray@self.a<0: ray=-ray
        forward=ray@self.o
        perp=ray-forward*self.o
        qd=np.linalg.norm(perp)/forward
        if qd<1e-14: return self.o.copy()
        # Monotone inverse radial map in the narrow measured field (q<.2).
        def radial(q): return q*(1+self.r[0]+self.r[1]*q*q+self.r[2]*q**4)
        lo,hi=0.,.2
        if not radial(lo)<=qd<=radial(hi): raise ValueError("ray outside inverse domain")
        for _ in range(60):
            mid=(lo+hi)/2
            if radial(mid)<qd:lo=mid
            else:hi=mid
        q=(lo+hi)/2
        return norm(self.o+q*norm(perp))

def metadata(l,r):
    # This tracer bullet is bound to the four independently retrieved official files.
    expected=("53981aec0e2f472cf39b0b71a774c78cd946aa4f92ab14bf7245b03566b7d919",
              "31604c84374141a97dc1f91cb7a43397748dd290f4375b405faee71718ffbdbb",
              "3d866e15026588834f3646f8de65292ffa6dc5dc1f04064401dd8ea3b955f7cc",
              "4122a32feac104b043a2273d1c57c756de43c4ff45b9c7c2d8c2a6fd67a377cc")
    if (l.label_sha,r.label_sha,l.image_sha,r.image_sha)!=expected:
        raise ValueError("official pair hashes disagree")
    if not l.id.split(":")[-1].startswith("zl0_") or not r.id.split(":")[-1].startswith("zr0_") or l.id.split(":")[-1][3:]!=r.id.split(":")[-1][3:]:
        raise ValueError("not exact Sol4 pair token")
    if l.sequence!=r.sequence or l.command!=r.command or l.frame!=r.frame or not l.frame or "ROVER_NAV_FRAME" not in str(l.frame):
        raise ValueError(f"different acquisition or frame: {l.frame} {r.frame}")
    elapsed=abs((datetime.fromisoformat(l.utc)-datetime.fromisoformat(r.utc)).total_seconds())
    if elapsed>10: raise ValueError("exposures too far apart for this witness")
    return dict(left=l.id,right=r.id,left_utc=l.utc,right_utc=r.utc,elapsed_s=elapsed,sequence=l.sequence,
                camera_product_id=l.command,common_frame=l.frame,baseline_m=float(np.linalg.norm(r.c-l.c)),
                axis_separation_deg=float(np.degrees(np.arccos(np.clip(norm(l.a)@norm(r.a),-1,1)))),
                left_center_m=l.c.tolist(),right_center_m=r.c.tolist(),label_sha=[l.label_sha,r.label_sha],image_sha=[l.image_sha,r.image_sha])

def sample(im,uv):
    x,y=uv[...,0],uv[...,1]
    inside=(x>=0)&(y>=0)&(x<im.shape[1]-1)&(y<im.shape[0]-1)
    ix=np.floor(x).astype(int).clip(0,im.shape[1]-2); iy=np.floor(y).astype(int).clip(0,im.shape[0]-2)
    fx=x-ix; fy=y-iy
    out=(1-fy)*((1-fx)*im[iy,ix]+fx*im[iy,ix+1])+fy*((1-fx)*im[iy+1,ix]+fx*im[iy+1,ix+1])
    return np.where(inside,out,np.nan)

def match(a,b,x,y,direction,maximum=450):
    radius=5
    patch=a[y-radius:y+radius+1,x-radius:x+radius+1]
    if patch.shape!=(11,11) or not np.all(np.isfinite(patch)) or np.std(patch)<4: return None
    xs=x+direction*np.arange(3,maximum+1)
    xs=xs[(xs>=radius)&(xs<b.shape[1]-radius)]
    if len(xs)<10:return None
    stripe=b[y+np.arange(-radius,radius+1)[None,:,None],xs[:,None,None]+np.arange(-radius,radius+1)[None,None,:]]
    patches=stripe.reshape(len(xs),-1)
    valid=np.all(np.isfinite(patches),axis=1)
    centered=patches-patches.mean(axis=1,keepdims=True)
    length=np.linalg.norm(centered,axis=1)
    ref=(patch-patch.mean()).ravel()
    scores=(centered@ref)/np.maximum(1e-9,length*np.linalg.norm(ref))
    scores=np.where(valid&(length>4*np.sqrt(121)),scores,-1)
    best=int(np.argmax(scores)); s=float(scores[best])
    other=np.abs(xs-xs[best])>3
    if not np.any(other):return None
    margin=s-float(scores[other].max())
    if s<.92 or margin<.035:return None
    return int(xs[best]),s,margin

def local_peak(a,b,x,y,rx):
    """Separate 2D local texture check: do not force equal epipolar row."""
    ref=a[y-5:y+6,x-5:x+6].ravel()
    ref=ref-ref.mean(); refnorm=np.linalg.norm(ref)
    candidates=[]
    for dy in range(-4,5):
        for dx in range(-2,3):
            patch=b[y+dy-5:y+dy+6,rx+dx-5:rx+dx+6].ravel()
            if patch.shape!=ref.shape or not np.all(np.isfinite(patch)):continue
            patch=patch-patch.mean(); length=np.linalg.norm(patch)
            if length>0:candidates.append((float(patch@ref/(length*refnorm)),dx,dy))
    return max(candidates) if candidates else (-1,999,999)

def triangulate(l,r,pl,pr):
    a,b=l.ray(pl),r.ray(pr)
    t,u=np.linalg.lstsq(np.stack((a,-b),axis=1),r.c-l.c,rcond=None)[0]
    p1=l.c+t*a;p2=r.c+u*b
    return (p1+p2)/2,t,u,float(np.linalg.norm(p1-p2))

def main():
    p=argparse.ArgumentParser()
    for name in ["left-label","left-image","right-label","right-image","out"]:
        p.add_argument("--"+name,required=True,type=Path)
    a=p.parse_args()
    if a.out.exists():raise ValueError("output exists")
    l=Camera(a.left_label,a.left_image);r=Camera(a.right_label,a.right_image)
    m=metadata(l,r);print(m)
    # Independent inverse/forward roundtrip at corners and center.
    error=[]
    for c in (l,r):
        for x,y in [(0,0),(1647,0),(0,1199),(1647,1199),(824,600),(400,900)]:
            error.append(float(np.linalg.norm(c.project(c.ray([x,y]))-[x,y])))
    if max(error)>0.02:raise ValueError(f"CAHVOR roundtrip {max(error)} px")
    ex=norm(r.c-l.c); ez=norm(l.a+r.a-((l.a+r.a)@ex)*ex);ey=np.cross(ez,ex)
    # Rectified plane at half the CAHV pixel scale. F is chosen output sampling,
    # not nominal lens focal length; ray mapping uses actual calibrated H,V,O,R.
    w,h,f=820,600,7500.
    cx,cy=(w-1)/2,(h-1)/2
    x,y=np.meshgrid(np.arange(w),np.arange(h))
    directions=ez+(x-cx)[...,None]/f*ex+(y-cy)[...,None]/f*ey
    ul,ur=l.project(directions),r.project(directions)
    left,right=sample(l.gray,ul),sample(r.gray,ur)
    overlap=np.isfinite(left)&np.isfinite(right)
    rows=[];attempted=0
    for y in range(30,h-30,25):
        for x in range(60,w-30,25):
            if not np.isfinite(left[y,x]):continue
            attempted+=1
            fwd=match(left,right,x,y,-1)
            if not fwd:continue
            rx,score,margin=fwd
            back=match(right,left,rx,y,+1)
            if not back or abs(back[0]-x)>1:continue
            peak=local_peak(left,right,x,y,rx)
            if abs(peak[2])>1:continue
            d=x-rx
            if d<5:continue
            pl,pr=ul[y,x],ur[y,rx]
            point,t,u,gap=triangulate(l,r,pl,pr)
            if min(t,u)<=0 or gap>.005:continue
            reproj=max(np.linalg.norm(l.project(point-l.c)-pl),np.linalg.norm(r.project(point-r.c)-pr))
            z=float((point-l.c)@ez)
            expected=f*m["baseline_m"]/d
            if reproj>.1 or abs(z-expected)>0.005:continue
            # Quantization-only estimate; no calibration/systematic uncertainty claim.
            low=f*m["baseline_m"]/(d+1); high=f*m["baseline_m"]/(d-1)
            rows.append(dict(rectified_left=[x,y],rectified_right=[rx,y],left_raw=pl.tolist(),right_raw=pr.tolist(),
                disparity_px=d,score=score,margin=margin,reverse_score=back[1],reverse_margin=back[2],local_peak_score=peak[0],local_peak_dx=peak[1],local_peak_dy=peak[2],
                point_rover_nav_m=point.tolist(),depth_forward_m=z,quantization_range_m=[low,high],
                ray_gap_m=gap,reprojection_raw_px=float(reproj)))
    a.out.mkdir(parents=True)
    for name,im in [("left",left),("right",right)]:
        png=Image.fromarray(np.nan_to_num(im).clip(0,255).astype(np.uint8)).convert("RGB")
        draw=ImageDraw.Draw(png)
        for row in rows:
            x,y=row["rectified_"+name];draw.ellipse((x-3,y-3,x+3,y+3),outline="lime")
        png.save(a.out/(name+"-rectified-witness.png"))
    result=dict(status="SPARSE_BROWSE_GEOMETRY" if rows else "NOT_MEASURED",metadata=m,rectified_size=[w,h],
                rectified_f_px=f,overlap_pixels=int(overlap.sum()),roundtrip_max_px=max(error),attempted=attempted,
                accepted=len(rows),matches=rows,limit="No independent NASA XYZ oracle, metric scale from labels; quantization only. No material or world registration proof.")
    (a.out/"receipt.json").write_text(json.dumps(result,indent=2))
    print({k:v for k,v in result.items() if k!="matches"})

if __name__=="__main__": main()
