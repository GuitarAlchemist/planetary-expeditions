"""PROTOTYPE: source-conditioned multilevel Lego seed bank and visual terrain tile.
Observed grid bins are separate from inferred cells. No physical material/occluded shape claim.
"""
import argparse,json,runpy
from pathlib import Path
import numpy as np
from scipy import ndimage
from scipy.spatial import Delaunay,ConvexHull
from PIL import Image
HERE=Path(__file__).parent
prev=runpy.run_path(str(HERE/'proto-sol3-conservative-completion.py'))
near,api,xyr=prev['near'],prev['api'],prev['xyr']

def decompose(h):
    levels=[]
    while min(h.shape)>1:
        a,b,c,d=h[::2,::2],h[::2,1::2],h[1::2,::2],h[1::2,1::2]
        levels.append(((a-b+c-d)/2,(a+b-c-d)/2,(a-b-c+d)/2))
        h=(a+b+c+d)/2
    return h,levels

def recompose(base,levels):
    for x,y,d in reversed(levels):
        h=np.empty((base.shape[0]*2,base.shape[1]*2))
        h[::2,::2]=(base+x+y+d)/2
        h[::2,1::2]=(base-x+y-d)/2
        h[1::2,::2]=(base+x-y-d)/2
        h[1::2,1::2]=(base-x-y+d)/2
        base=h
    return base

def plane_residual(q):
    c=q.reshape(-1,3).mean(axis=0)
    _,_,vh=np.linalg.svd(q.reshape(-1,3)-c,full_matrices=False)
    normal=vh[-1]
    if normal[2]<0:normal=-normal
    h=(q-c)@normal
    span=[float(np.linalg.norm(q[:,-1]-q[:,0],axis=1).mean()),float(np.linalg.norm(q[-1]-q[0],axis=1).mean())]
    return h,span

def bank(p,support,size):
    """Fixed spatial train/holdout partition; no hole filling in seed observations."""
    tiles=[];split=p.shape[1]//2
    for y in range(0,p.shape[0]-size+1,size):
        for x in range(0,p.shape[1]-size+1,size):
            if not support[y:y+size,x:x+size].all() or x<split<x+size:continue
            h,span=plane_residual(p[y:y+size,x:x+size])
            base,bands=decompose(h)
            assert np.max(np.abs(recompose(base,bands)-h))<1e-12
            rms=float(np.sqrt(np.mean(h*h)))
            levels=[float(sum(np.sum(b*b) for b in lev)/h.size) for lev in bands]
            feature=np.log(np.maximum([rms*rms]+levels,1e-16))
            tiles.append(dict(x=x,y=y,size=size,span=span,rms=rms,levels=levels,feature=feature,h=h,partition='train' if x+size<=split else 'held'))
    tr=[t for t in tiles if t['partition']=='train'];he=[t for t in tiles if t['partition']=='held']
    if len(tr)<12 or len(he)<8:return [],dict(size=size,train=len(tr),held=len(he),status='NOT_MEASURED')
    f=np.stack([t['feature'] for t in tr]);mid=np.median(f,axis=0);scale=np.maximum(np.percentile(f,75,axis=0)-np.percentile(f,25,axis=0),.25)
    z=(f-mid)/scale
    center=int(np.argmin(np.linalg.norm(z,axis=1)))
    # Diversity via farthest point picks, no heldout inputs.
    picked=[center]
    while len(picked)<min(12,len(tr)):
        dist=np.min(np.linalg.norm(z[:,None]-z[picked][None,:],axis=2),axis=1)
        dist[picked]=-1;picked.append(int(np.argmax(dist)))
    selected=[tr[i] for i in picked]
    held=(np.stack([t['feature'] for t in he])-mid)/scale
    def ed(a,b):
        return float(2*np.linalg.norm(a[:,None]-b[None,:],axis=2).mean()-np.linalg.norm(a[:,None]-a[None,:],axis=2).mean()-np.linalg.norm(b[:,None]-b[None,:],axis=2).mean())
    result=dict(size=size,train=len(tr),held=len(he),selected=len(selected),single_energy_distance=ed(z[[center]],held),multi_energy_distance=ed(z[picked],held),status='OBSERVED')
    return selected,result

def quilt(shape,seeds,spacing,seed=37):
    rng=np.random.default_rng(seed);out=np.zeros(shape);weight=np.zeros(shape)
    # Resample observed tiles to a shared small metric grid. Preserve amplitudes.
    tile_n=32;hop=16;window=np.outer(np.hanning(tile_n+2)[1:-1],np.hanning(tile_n+2)[1:-1])
    prepared=[]
    for s in seeds:
        h=s['h'];sy,sx=s['span'][1]/(h.shape[0]-1),s['span'][0]/(h.shape[1]-1)
        yy,xx=np.meshgrid((np.arange(tile_n)-15.5)*spacing/sy+(h.shape[0]-1)/2,(np.arange(tile_n)-15.5)*spacing/sx+(h.shape[1]-1)/2,indexing='ij')
        # Do not extrapolate seed topology; reflect only for illustration.
        prepared.append(ndimage.map_coordinates(h,[yy,xx],order=1,mode='reflect'))
    for y in range(-hop,shape[0],hop):
        for x in range(-hop,shape[1],hop):
            t=prepared[rng.integers(len(prepared))]
            t=np.rot90(t,int(rng.integers(4)))
            y0,x0=max(y,0),max(x,0);y1,x1=min(y+tile_n,shape[0]),min(x+tile_n,shape[1])
            sel=(slice(y0-y,y1-y),slice(x0-x,x1-x));w=window[sel]
            out[y0:y1,x0:x1]+=t[sel]*w;weight[y0:y1,x0:x1]+=w
    return out/np.maximum(weight,1e-9)

def tile(v,seeds,spacing):
    q=v.astype(float);origin=np.median(q,axis=0)
    _,_,vh=np.linalg.svd(q[::8]-origin,full_matrices=False);normal=vh[-1]
    if normal[2]<0:normal=-normal
    for _ in range(3):
        h=(q-origin)@normal
        mask=(h>=np.percentile(h,10))&(h<=np.percentile(h,65))
        sample=q[mask][::6];origin=sample.mean(axis=0)
        _,_,vh=np.linalg.svd(sample-origin,full_matrices=False);normal=vh[-1]
        if normal[2]<0:normal=-normal
    x=np.array([1.,0,0]);x-=normal*(x@normal);x/=np.linalg.norm(x)
    y=np.cross(normal,x)
    basis=np.stack([x,y,normal],axis=1)
    q=(q-origin)@basis
    # Grid pitch is explicit in the experiment recipe.
    lo=q[:,:2].min(axis=0);hi=q[:,:2].max(axis=0)
    nx,ny=np.ceil((hi-lo)/spacing).astype(int)+1
    ij=np.rint((q[:,:2]-lo)/spacing).astype(int)
    height=np.full((ny,nx),-np.inf)
    np.maximum.at(height,(ij[:,1],ij[:,0]),q[:,2])
    known=np.isfinite(height)
    gy,gx=np.indices(height.shape);xy=np.column_stack([gx.ravel(),gy.ravel()])
    hull=Delaunay(ij[ConvexHull(ij).vertices])
    inside=(hull.find_simplex(xy)>=0).reshape(height.shape)|known
    distance,idx=ndimage.distance_transform_edt(~known,sampling=spacing,return_indices=True)
    nearest=height[idx[0],idx[1]]
    # This is explicitly novel geometry in missing bins, never scientific depth.
    # Small gaps follow nearest surface; larger holes fade toward local ground.
    fine=quilt(height.shape,seeds,spacing,seed=37)
    fade=np.exp(-((distance/.013)**2))
    hypoth=ndimage.gaussian_filter(nearest*fade,1.15)+fine*(1-fade)
    filled=np.where(known,height,hypoth)
    assert np.array_equal(filled[known],height[known])
    xx=lo[0]+gx*spacing;yy=lo[1]+gy*spacing
    verts=np.stack([xx,yy,filled],axis=2)
    provenance=np.zeros((*known.shape,3),np.uint8);provenance[inside]=[244,174,69];provenance[known]=[62,177,145]
    rays=(np.zeros(3)-origin)@basis
    return verts,inside,known,provenance,dict(spacing_m=spacing,shape=[int(ny),int(nx)],observed_bins=int(known.sum()),inferred_bins=int((inside&~known).sum()),outside_bins=int((~inside).sum()),camera_ground=rays.tolist(),bbox_m=[lo.tolist(),hi.tolist()],origin_camera=origin.tolist(),basis=basis.tolist())

def main():
    a=argparse.ArgumentParser(description=__doc__);a.add_argument('--reference',type=Path,required=True);a.add_argument('--prior',type=Path,required=True);a.add_argument('--out',type=Path,required=True);a.add_argument('--dense',action='store_true');a=a.parse_args()
    for key,name in dict(rad_label='rad.xml',browse='browse.png',xyr_label='xyr.xml',xyr_image='xyr.IMG').items():
        assert api['sha'](a.reference/name)==near['EXPECTED'][key]
    prior=json.loads((a.prior/'receipt.json').read_text());assert prior['source_hashes']==near['EXPECTED']
    cam=api['Camera'](a.reference/'rad.xml',a.reference/'browse.png');ops=api['Camera'](a.reference/'xyr.xml',a.reference/'browse.png')
    assert cam.utc==ops.utc and cam.frame==ops.frame and all(np.array_equal(getattr(cam,n),getattr(ops,n)) for n in 'cahvor')
    xyz,valid=xyr['decode'](ops.root,(a.reference/'xyr.IMG').read_bytes());_,support,_=xyr['audit_map'](xyz,valid,cam,cam.a)
    p=(xyz-cam.c)@np.array(prior['rigid_basis'])
    selections=[];reports=[]
    for size in (32,64,128):
        selected,report=bank(p,support,size);reports.append(report);selections+=selected
    if not selections:raise RuntimeError('No seed support')
    a.out.mkdir(parents=True,exist_ok=False)
    records=[]
    for i,s in enumerate(selections):
        base,bands=decompose(s['h'])
        payload={'base':base}
        for j,lev in enumerate(bands):
            for k,b in enumerate(lev):payload[f'L{j}_{k}']=b
        np.savez_compressed(a.out/f'seed-{i:02}.npz',**payload)
        records.append(dict(id=i,raw_origin=[s['x'],s['y']],grid=s['size'],span_m=s['span'],height_rms_mm=s['rms']*1000,band_energy_m2=s['levels'],source='Sol3 XYR visible surface, local plane removed',sha256=api['sha'](a.out/f'seed-{i:02}.npz')))
    fine=[s for s in selections if s['size']==64] or selections
    v=p[support] if a.dense else np.load(a.prior/'mesh-2.npz')['vertices']
    verts,inside,known,provenance,meta=tile(v,fine,.0010 if a.dense else .0015)
    np.savez_compressed(a.out/'terrain-tile.npz',vertices=verts.astype('f4'),inside=inside,observed=known)
    Image.fromarray(provenance).save(a.out/'tile-provenance.png')
    report=dict(status='ILLUSTRATIVE_HOLD',source_hashes=near['EXPECTED'],source_frame=cam.frame,seed_selection=reports,seeds=records,tile=meta,limits='Same-capture held-out blocks; complete patches disproportionately smooth. Normalized log multiscale energy distance not visual realism or transferable classifier. Grid bin maxima approximate measured surface; original mesh unchanged. Synthetic gap heights and rotations are illustrative, not NASA measurements. No material calibration.')
    (a.out/'receipt.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
    print(json.dumps({k:report[k] for k in ('status','seed_selection','tile')},indent=2))
if __name__=='__main__':main()




