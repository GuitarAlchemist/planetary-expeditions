"""PROTOTYPE: turn calibrated NASA XYR samples into an open measured surface.
No hole fill, texture projection, intrinsic material inference, or world placement.
"""
import argparse
import json
import hashlib
import runpy
from pathlib import Path
import numpy as np
from PIL import Image

HERE=Path(__file__).parent
near=runpy.run_path(str(HERE.parent/'stereo-depth-witness'/'sol3-near-reference.py'))
api,xyr=near['api'],near['xyr']

def mesh(points,support,step,max_edge_per_px=.005):
    """Only accept cells with complete native support and bounded edges."""
    h,w=support.shape
    ny,nx=(h-1)//step,(w-1)//step
    p=points[:ny*step+1:step,:nx*step+1:step]
    keep=np.ones((ny,nx),bool)
    for dy in range(step+1):
        for dx in range(step+1):
            keep &= support[dy:dy+ny*step:step,dx:dx+nx*step:step]
    a,b,c,d=p[:-1,:-1],p[:-1,1:],p[1:,:-1],p[1:,1:]
    for x,y in ((a,b),(a,c),(b,d),(c,d),(b,c)):
        keep &= np.linalg.norm(x-y,axis=2)<=max_edge_per_px*step
    ids=np.arange(p.shape[0]*p.shape[1]).reshape(p.shape[:2])
    tl,tr,bl,br=[v[keep] for v in (ids[:-1,:-1],ids[:-1,1:],ids[1:,:-1],ids[1:,1:])]
    faces=np.concatenate([np.stack([tl,bl,tr],axis=1),np.stack([tr,bl,br],axis=1)])
    used,remap=np.unique(faces,return_inverse=True)
    vertices=p.reshape(-1,3)[used]
    # The cell midpoint is withheld: predictions use only opposite corners.
    actual=points[step//2:step//2+ny*step:step,step//2:step//2+nx*step:step][keep]
    prediction=(b[keep]+c[keep])*.5
    return vertices,remap.reshape(-1,3),keep,actual,prediction

def quantiles(a):
    return {str(q):float(np.percentile(a,q)) for q in (50,90,95,99,100)}

def self_test():
    y,x=np.indices((9,9))
    q=np.stack([x*.001,y*.001,(x+y)*.001],axis=-1)
    s=np.ones((9,9),bool)
    v,f,k,a,p=mesh(q,s,2)
    assert len(f)==32 and np.max(np.abs(a-p))<1e-12
    s[1,1]=False
    assert mesh(q,s,2)[2].sum()==15
    q[2,2,2]+=.1
    assert mesh(q,np.ones((9,9),bool),2)[2].sum()==12
    print('PASS plane exact; native hole rejected; discontinuity rejected')

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--reference',type=Path,required=True)
    p.add_argument('--out',type=Path,required=True)
    a=p.parse_args();self_test()
    files=dict(rad_label='rad.xml',browse='browse.png',xyr_label='xyr.xml',xyr_image='xyr.IMG')
    for key,name in files.items():
        assert api['sha'](a.reference/name)==near['EXPECTED'][key]
    cam=api['Camera'](a.reference/'rad.xml',a.reference/'browse.png')
    ops=api['Camera'](a.reference/'xyr.xml',a.reference/'browse.png')
    assert cam.utc==ops.utc and cam.frame==ops.frame and all(np.array_equal(getattr(cam,n),getattr(ops,n)) for n in 'cahvor')
    dp=near['fields'](ops.root,'Derived_Product_Parameters')[0]
    assert near['value'](dp,'derived_image_type_name')=='XYZ_FILTER_MAP'
    xyz,valid=xyr['decode'](ops.root,(a.reference/'xyr.IMG').read_bytes())
    stats,support,depth=xyr['audit_map'](xyz,valid,cam,cam.a)
    # A rigid camera-local transform preserves all distances.
    forward=api['norm'](cam.a)
    right=api['norm'](cam.h-(cam.h@forward)*forward)
    up=api['norm'](np.cross(right,forward))
    assert up@cam.v<0
    basis=np.stack([right,up,-forward],axis=1)
    assert np.max(np.abs(basis.T@basis-np.eye(3)))<1e-8
    points=(xyz-cam.c)@basis
    supported=points[support]
    center=np.median(supported,axis=0)
    # Fit a global plane only as a deliberately simple comparison.
    _,_,vh=np.linalg.svd(supported[::32]-center,full_matrices=False)
    plane=vh[-1]
    a.out.mkdir(parents=True,exist_ok=False)
    rows=[]
    cell_support={}
    for step in (2,4,8):
        v,f,k,actual,pred=mesh(points,support,step)
        cell_support[step]=k
        err=np.linalg.norm(actual-pred,axis=1)
        flat=np.abs((actual-center)@plane)
        assert len(f)==2*k.sum() and np.isfinite(v).all()
        # All mesh points are unmodified camera-local native samples.
        np.savez_compressed(a.out/f'mesh-{step}.npz',vertices=v.astype('f4'),faces=f.astype('i4'))
        rows.append(dict(step=step,vertices=len(v),triangles=len(f),cells=int(k.sum()),eligible_cells=k.size,coverage=float(k.mean()),withheld_midpoint_count=len(err),interpolation_error_mm=quantiles(err*1000),global_plane_residual_mm=quantiles(flat*1000)))
    # Compare LODs on exactly the same held-out odd raw samples (not vertices
    # of any tested mesh), restricted to cells supported by every LOD.
    ys,xs=np.meshgrid(np.arange(1,support.shape[0]-8,4),np.arange(1,support.shape[1]-8,4),indexing='ij')
    ys,xs=ys.ravel(),xs.ravel()
    shared=support[ys,xs].copy()
    for step,k in cell_support.items():
        shared &= k[ys//step,xs//step]
    ys,xs=ys[shared],xs[shared]
    assert len(xs)>1000 and (xs%2==1).all() and (ys%2==1).all()
    actual=points[ys,xs]
    common={}
    for step in cell_support:
        x=(xs//step)*step; y=(ys//step)*step
        u=((xs-x)/step)[:,None]; v=((ys-y)/step)[:,None]
        tl,tr,bl,br=points[y,x],points[y,x+step],points[y+step,x],points[y+step,x+step]
        pred=np.where(u+v<=1,tl*(1-u-v)+tr*u+bl*v,br*(u+v-1)+tr*(1-v)+bl*(1-u))
        common[str(step)]=quantiles(np.linalg.norm(actual-pred,axis=1)*1000)
    common_holdout=dict(count=len(xs),error_mm=common,baseline_plane_mm=quantiles(np.abs((actual-center)@plane)*1000))
    # Visible-area geometry distribution, no material/population labels.
    tiles=[]
    for y in range(0,support.shape[0]-79,80):
        for x in range(0,support.shape[1]-79,80):
            m=support[y:y+80,x:x+80];q=points[y:y+80,x:x+80][m]
            if len(q)<.8*m.size:continue
            z=q-q.mean(axis=0)
            _,_,vh=np.linalg.svd(z,full_matrices=False)
            residual=np.abs(z@vh[-1])
            tiles.append(dict(pixel_bounds=[x,y,x+80,y+80],support=float(m.mean()),plane_rms_mm=float(np.sqrt(np.mean(residual**2))*1000),plane_p95_mm=float(np.percentile(residual,95)*1000)))
    # Approximate pinhole camera is only for the Blender preview, not the XYR audit.
    fx=float(cam.h@right);fy=float(-cam.v@up);cx=float(cam.h@cam.a);cy=float(cam.v@cam.a)
    ys,xs=np.nonzero(support); sample=points[ys[::64],xs[::64]]
    uv=np.column_stack([cx+fx*sample[:,0]/-sample[:,2],cy-fy*sample[:,1]/-sample[:,2]])
    err=np.linalg.norm(uv-np.column_stack([xs[::64],ys[::64]]),axis=1)
    receipt=dict(status='OBSERVED_GEOMETRY_ONLY',source_hashes=near['EXPECTED'],source_frame=cam.frame,camera_utc=cam.utc,source_support=stats,rigid_basis=basis.tolist(),camera=dict(fx=fx,fy=fy,cx=cx,cy=cy,width=cam.rgb.shape[1],height=cam.rgb.shape[0],pinhole_preview_error_px=quantiles(err)),center=center.tolist(),mesh_levels=rows,common_holdout=common_holdout,tile_observations=tiles,limits='Within-capture withheld samples, not independent survey; incomplete/occluded areas remain holes. Preview uses approximate pinhole; no intrinsic material, inferred grain size or physical solar calibration.')
    (a.out/'receipt.json').write_text(json.dumps(receipt,indent=2),encoding='utf-8')
    Image.fromarray(cam.rgb).resize((824,600)).save(a.out/'nasa-source.png')
    print(json.dumps({k:receipt[k] for k in ('status','camera','mesh_levels','common_holdout')},indent=2))

if __name__=='__main__':main()



