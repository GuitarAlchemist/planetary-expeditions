"""Geometry-bound cross-view RGB radiance observation, not intrinsic albedo."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE=Path(__file__).parent
xyr=runpy.run_path(str(HERE/"compare-jpl-xyr.py"))
cam=xyr["api"]
rad=runpy.run_path(str(HERE/"science-rad-diagnostic.py"))
EXPECTED={
 "left_rad":"126d0d164f9e5ad7649bda8a6546af68a14cbb01757f974e99171424032d3009",
 "right_rad":"270c80e53507b7ed132fe781cb5b30ffdd411695e85f5f58521adc6016d95290",
 "xyr_label":xyr["EXPECTED"]["label"],"xyr_image":xyr["EXPECTED"]["image"]}

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()

def project(camera, points):
    delta=points-camera.c
    depth=delta@camera.a
    return camera.project(delta),depth

def rounded_inside(uv,depth,w,h):
    finite=np.isfinite(uv).all(axis=-1)&np.isfinite(depth)&(depth>0)
    safe=np.where(finite[...,None],uv,0)
    xy=np.floor(safe+.5).astype(int)
    keep=finite&(xy[...,0]>=0)&(xy[...,0]<w)&(xy[...,1]>=0)&(xy[...,1]<h)
    return xy,keep

def zbuffer(uv,depth,w,h):
    xy,keep=rounded_inside(uv,depth,w,h)
    z=np.full((h,w),np.inf)
    q=xy[keep]
    np.minimum.at(z,(q[:,1],q[:,0]),depth[keep])
    return z

def visible(uv,depth,z):
    xy,keep=rounded_inside(uv,depth,z.shape[1],z.shape[0])
    near=np.full(depth.shape,np.inf)
    near[keep]=z[xy[keep][:,1],xy[keep][:,0]]
    return keep&np.isfinite(near)&(depth<=near*1.01)

def bilinear(im,uv):
    # Valid only if ALL four actual samples are positive finite RGB.
    x,y=uv[...,0],uv[...,1]
    inside=np.isfinite(x)&np.isfinite(y)&(x>=0)&(y>=0)&(x<im.shape[1]-1)&(y<im.shape[0]-1)
    xs,ys=np.where(inside,x,0),np.where(inside,y,0)
    ix,iy=np.floor(xs).astype(int),np.floor(ys).astype(int)
    fx,fy=(xs-ix)[...,None],(ys-iy)[...,None]
    a,b,c,d=im[iy,ix],im[iy,ix+1],im[iy+1,ix],im[iy+1,ix+1]
    ok=inside.copy()
    for q in (a,b,c,d):ok &= np.isfinite(q).all(axis=-1)&(q>0).all(axis=-1)
    result=(1-fy)*((1-fx)*a+fx*b)+fy*((1-fx)*c+fx*d)
    return result,ok

def metrics(left,right,train):
    delta=np.log(left)-np.log(right) # multiplying right by exp(gain)
    scalar=float(np.median(delta[train]))
    channels=np.median(delta[train],axis=0)
    held=delta[~train]
    def summary(g):
        residual=held-g
        return {"median_abs_log_rgb":float(np.median(abs(residual))),
                "p95_abs_log_rgb":float(np.percentile(abs(residual),95)),
                "median_abs_log_red_green":float(np.median(abs(residual[:,0]-residual[:,1]))),
                "median_abs_log_blue_green":float(np.median(abs(residual[:,2]-residual[:,1])))}
    return {"scalar_right_multiplier":float(np.exp(scalar)),
            "channel_right_multipliers":np.exp(channels).tolist(),
            "identity":summary(0),"scalar":summary(scalar),"channels":summary(channels)},channels,delta

def controls():
    image=np.repeat(np.array([[[1.],[2.]],[[3.],[4.]]]),3,axis=2)
    v,ok=bilinear(image,np.array([[.5,.5],[1.0,0.0]]))
    assert ok.tolist()==[True,False] and np.allclose(v[0],2.5)
    image[1,1,2]=np.nan
    assert not bilinear(image,np.array([[.5,.5]]))[1][0]
    uv=np.array([[1.,1.],[1.1,1.1],[2.,1.]])
    depths=np.array([4.,8.,7.])
    z=zbuffer(uv,depths,4,4)
    assert visible(uv,depths,z).tolist()==[True,False,True]
    right=np.array([[1.,3.,5.],[2.,4.,6.],[4.,5.,6.],[7.,8.,9.]])
    left=right*np.array([1.1,.9,1.2])
    m,_,_=metrics(left,right,np.array([True,True,False,False]))
    assert np.allclose(m["channel_right_multipliers"],[1.1,.9,1.2]) and m["channels"]["p95_abs_log_rgb"]<1e-12
    assert m["identity"]["median_abs_log_rgb"]>.01
    print("PASS strict bilinear taps, z-buffer nearer occluder, held-out multiplicative gain")

def board(camera, xs,ys,left,right,train,delta,gain,out):
    # All panels use the same geometric grid; colors shared per-band purely for display.
    h,w=camera.rgb.shape[:2]
    lo,hi=np.percentile(np.concatenate([left,right],axis=0),[2,98],axis=0)
    hi=np.maximum(hi,lo+1e-12)
    scale=lambda data:(255*np.clip((data-lo)/(hi-lo),0,1)).astype(np.uint8)
    lmap=np.zeros((h,w,3),np.uint8);rmap=lmap.copy();emap=lmap.copy()
    err=np.max(abs(delta-gain),axis=1)
    color=np.stack([np.clip(err/.15,0,1)*255, (1-np.clip(err/.15,0,1))*230,np.full(len(err),40)],axis=-1).astype(np.uint8)
    for target,vals in ((lmap,scale(left)),(rmap,scale(right)),(emap,color)):
        for oy in range(-1,2):
            for ox in range(-1,2):target[ys+oy,xs+ox]=vals
    crop=(max(0,xs.min()-25),max(0,ys.min()-25),min(w,xs.max()+26),min(h,ys.max()+26))
    cw,ch=crop[2]-crop[0],crop[3]-crop[1]
    pw=475;ph=max(1,round(pw*ch/cw))
    panels=[("NASA left context",camera.rgb),("Left radiance samples",lmap),("Right via XYZ projection",rmap),("Residual after color gain",emap)]
    page=Image.new("RGB",(2*pw+36,2*ph+155),(18,24,32))
    draw=ImageDraw.Draw(page);font=ImageFont.truetype("segoeui.ttf",20);small=ImageFont.truetype("segoeui.ttf",16)
    draw.text((12,8),"Sol4 | Same surface hypothesis in two calibrated views",font=font,fill="white")
    for i,(title,arr) in enumerate(panels):
        x=12+(i%2)*(pw+12);y=38+(i//2)*(ph+30)
        draw.text((x,y),title,font=small,fill="white")
        page.paste(Image.fromarray(arr).crop(crop).resize((pw,ph),Image.Resampling.NEAREST),(x,y+23))
    draw.text((12,2*ph+105),"Black: no eligible sample. Shared radiance stretch; green=low residual, red=high.",font=small,fill="white")
    draw.text((12,2*ph+127),"Geometry-bound observation only. Neither panel represents intrinsic albedo.",font=small,fill="white")
    page.save(out/"cross-view-board.png")

def sample_observations(pair, right_reference, geometry=None, context=None):
    geometry=pair if geometry is None else geometry
    context=pair if context is None else context
    sources={"left_rad":pair/"left.IMG","right_rad":pair/"right.IMG","xyr_label":geometry/"left-ops-xyr-J02.xml","xyr_image":geometry/"left-ops-xyr-J02.IMG"}
    for key,path in sources.items():
        if sha(path)!=EXPECTED[key]:raise ValueError("Unbound source "+key)
    l=cam["Camera"](pair/"left.xml",context/"left.png")
    r=cam["Camera"](right_reference/"Sol4-RAD.xml",right_reference/"Sol4-RAD.png")
    metadata=cam["metadata"](l,r)
    ops=cam["Camera"](sources["xyr_label"],context/"left.png")
    if ops.utc!=l.utc or ops.frame!=l.frame or any(not np.array_equal(getattr(ops,n),getattr(l,n)) for n in "cahvor"):
        raise ValueError("XYZ camera mismatch")
    dp=xyr["fields"](ops.root,"Derived_Product_Parameters")[0]
    frame=[(xyr["value"](e,"coordinate_space_frame_type"),[(xyr["value"](i,"index_id"),xyr["value"](i,"index_value_number")) for i in xyr["fields"](e,"Coordinate_Space_Index")]) for e in xyr["fields"](dp,"Coordinate_Space_Reference")]
    lids=[xyr["value"](e,"lidvid_reference") for e in xyr["fields"](ops.root,"Source_Product_Internal")]
    if frame!=l.frame or xyr["value"](dp,"derived_image_type_name")!="XYZ_FILTER_MAP" or xyr["value"](ops.root,"geometry_projection_type")!="Raw" or len(lids)!=2 or any("0667301401_000ecm_n0010052aut_04096_110085j" not in e for e in lids):
        raise ValueError("XYZ source/frame mismatch")
    points,valid=xyr["decode"](ops.root,sources["xyr_image"].read_bytes())
    survey,support,ldepth=xyr["audit_map"](points,valid,l,l.a)
    lrad,_=rad["decode"](l.root,sources["left_rad"].read_bytes());lrad=lrad.transpose(1,2,0)
    rrad,_=rad["decode"](r.root,sources["right_rad"].read_bytes());rrad=rrad.transpose(1,2,0)
    if points.shape!=lrad.shape or rrad.shape!=lrad.shape:raise ValueError("RGB and XYZ raw grids differ")
    h,w=support.shape
    all_uv,all_depth=project(r,points[support])
    z=zbuffer(all_uv,all_depth,w,h)
    grid=np.zeros_like(support);grid[4:h-4:4,4:w-4:4]=True
    ys,xs=np.nonzero(support&grid);attempted=len(xs)
    oy,ox=np.mgrid[-1:2,-1:2];oy,ox=oy.ravel(),ox.ravel()
    iy=ys[:,None]+oy;ix=xs[:,None]+ox
    ld=ldepth[iy,ix]
    good=support[iy,ix].all(axis=1)&(abs(ld-ld[:,4:5])<=.01*ld[:,4:5]).all(axis=1)
    ys,xs,iy,ix=ys[good],xs[good],iy[good],ix[good];geom=len(xs)
    xyz=points[iy,ix];uv,depth=project(r,xyz)
    right_vis=visible(uv,depth,z).all(axis=1)
    ys,xs,iy,ix,uv=ys[right_vis],xs[right_vis],iy[right_vis],ix[right_vis],uv[right_vis];vis=len(xs)
    left_rgb=lrad[iy,ix];right_rgb,right_ok=bilinear(rrad,uv)
    good=(np.isfinite(left_rgb)&(left_rgb>0)).all(axis=(1,2))&right_ok.all(axis=1)
    ys,xs=ys[good],xs[good]
    left,right=left_rgb[good].mean(axis=1),right_rgb[good].mean(axis=1)
    train=(ys//64+xs//64)%2==0
    counts={"left_xyz_supported":int(support.sum()),"grid_attempted":attempted,"local_geometry":geom,"right_depth_gate":vis,
            "valid_radiance":len(xs),"calibration":int(train.sum()),"reserved":int((~train).sum()),
            "calibration_tiles":len(set(zip(ys[train]//64,xs[train]//64))),"reserved_tiles":len(set(zip(ys[~train]//64,xs[~train]//64)))}
    return l, xs, ys, points[ys,xs], left, right, train, counts, metadata, lids

def main():
    p=argparse.ArgumentParser()
    for name in ("pair","right-reference","out"):p.add_argument("--"+name,required=True,type=Path)
    p.add_argument("--geometry",type=Path);p.add_argument("--context",type=Path)
    a=p.parse_args();controls()
    l,xs,ys,_,left,right,train,counts,metadata,lids=sample_observations(a.pair,a.right_reference,a.geometry,a.context)
    a.out.mkdir(exist_ok=False,parents=True)
    report={"status":"NOT_MEASURED" if min(counts["calibration"],counts["reserved"])<100 else "OBSERVED_CROSS_VIEW_RADIANCE",
            "source_hashes":EXPECTED,"camera_metadata":metadata,"source_lids":lids,"counts":counts,
            "limits":"Static surface hypotheses; only left XYZ map, right-only occlusion unknown. Spatial held-out tiles, not independent acquisition. No intrinsic color/albedo, material, exposure calibration or render verdict."}
    if report["status"]!="NOT_MEASURED":
        m,gain,delta=metrics(left,right,train);report["held_out"]=m
        # Store per-tile support/held-out residual for inspection, no tuned mask.
        per=[]
        for row,col in sorted(set(zip(ys//64,xs//64))):
            mask=(ys//64==row)&(xs//64==col)
            per.append({"row":int(row),"col":int(col),"samples":int(mask.sum()),"calibration":bool((row+col)%2==0),
                        "median_abs_log_rgb_after_gain":float(np.median(abs(delta[mask]-gain)))})
        report["tiles"]=per
        board(l,xs,ys,left,right,train,delta,gain,a.out)
    (a.out/"receipt.json").write_text(json.dumps(report,indent=2))
    print(json.dumps({k:v for k,v in report.items() if k!="tiles"},indent=2))

if __name__=="__main__":main()
