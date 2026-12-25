"""Preregistered CPU-only Sol3 blind-hole witness; see PROTO-SOL3-BLIND-HOLES.md."""
import argparse, hashlib, json, os, runpy
from pathlib import Path
os.environ.setdefault('OPENBLAS_NUM_THREADS','1')
import numpy as np
from scipy import ndimage
from scipy.interpolate import LinearNDInterpolator

HERE=Path(__file__).parent
lego=runpy.run_path(str(HERE/'proto-sol3-lego-seeds.py'))
near,api,xyr=lego['near'],lego['api'],lego['xyr']
SIZE=32
PITCH=.001
HALF=1200
RMC=[1,52,16]
PRE_REG='c42469a0d014940b6d387fd20ab84fee385b0e2c'
BASE_SCENE='a0bf6cf879155cd12c4997480ca3f07fdf67b4d6'

def digest(a):
    return hashlib.sha256(np.ascontiguousarray(a,dtype='<f8').tobytes()).hexdigest()

def chart(points,cam):
    """Robust chart fit on training-only coordinates; no world/DTM fit."""
    q=points[::8].astype(float)-cam.c
    origin=np.median(q,axis=0)
    _,_,vh=np.linalg.svd(q-origin,full_matrices=False)
    normal=vh[-1]
    if normal[2]>0:normal=-normal
    for _ in range(3):
        h=(q-origin)@normal
        lo,hi=np.percentile(h,[10,65])
        s=q[(h>=lo)&(h<=hi)]
        origin=s.mean(axis=0)
        _,_,vh=np.linalg.svd(s-origin,full_matrices=False)
        normal=vh[-1]
        if normal[2]>0:normal=-normal
    x=np.array([1.,0.,0.])
    x-=normal*np.dot(x,normal)
    x/=np.linalg.norm(x)
    y=np.cross(normal,x)
    return origin,np.stack([x,y,normal],axis=1)

def raster(points,cam,origin,basis):
    q=(points.astype(float)-cam.c-origin)@basis
    ij=np.rint(q[:,:2]/PITCH).astype(np.int64)+HALF
    surface=np.full((2*HALF,2*HALF),-np.inf)
    inside=(ij>=0).all(axis=1)&(ij<2*HALF).all(axis=1)
    np.maximum.at(surface,(ij[inside,1],ij[inside,0]),q[inside,2])
    return surface,int((~inside).sum())

def seed_bank(surface):
    candidates=[]
    for row in range(0,surface.shape[0]-SIZE+1,SIZE):
        for col in range(0,surface.shape[1]-SIZE+1,SIZE):
            z=surface[row:row+SIZE,col:col+SIZE]
            if not np.isfinite(z).all():continue
            gy,gx=np.indices(z.shape)*PITCH
            h,span=lego['plane_residual'](np.stack((gx,gy,z),axis=-1))
            base,bands=lego['decompose'](h)
            restored=lego['recompose'](base,bands)
            assert np.max(abs(restored-h))<1e-12
            # Preserve metric heights: orient residual toward positive chart z.
            rms=np.mean(h*h)
            energy=[float(sum(np.sum(b*b) for b in lev)/h.size) for lev in bands]
            candidates.append(dict(x=col,y=row,h=restored,span=[(SIZE-1)*PITCH]*2,
                feature=np.log(np.maximum([rms]+energy,1e-16))))
    if len(candidates)<12:raise ValueError('NOT_MEASURED: fewer than 12 seeds')
    f=np.stack([s['feature'] for s in candidates])
    mid=np.median(f,axis=0);scale=np.maximum(np.percentile(f,75,axis=0)-np.percentile(f,25,axis=0),.25)
    z=(f-mid)/scale
    picked=[int(np.argmin(np.linalg.norm(z,axis=1)))]
    while len(picked)<12:
        dist=np.min(np.linalg.norm(z[:,None]-z[picked][None,:],axis=2),axis=1)
        dist[picked]=-1
        picked.append(int(np.argmax(dist)))
    return [candidates[i] for i in picked],len(candidates)

def masks():
    unknown=np.zeros((SIZE,SIZE),dtype=bool);unknown[4:28,4:28]=True
    score=np.zeros_like(unknown);score[8:24,8:24]=True
    return unknown,score
UNKNOWN,SCORE=masks()

def predict(visible,quilt):
    """Predictor receives a copy with a strictly inaccessible hole+guard."""
    assert visible.shape==(SIZE,SIZE) and np.isnan(visible[UNKNOWN]).all()
    assert np.isfinite(visible[~UNKNOWN]).all()
    gy,gx=np.indices(visible.shape)
    design=np.stack([np.ones_like(gx),gx*PITCH,gy*PITCH],axis=-1)
    coeff=np.linalg.lstsq(design[~UNKNOWN],visible[~UNKNOWN],rcond=None)[0]
    plane=design@coeff
    residual=visible-plane
    # Coordinate interpolation uses the revealed collar only, not held samples.
    xx=np.stack([gy,gx],axis=-1)
    linear=LinearNDInterpolator(xx[~UNKNOWN],visible[~UNKNOWN])(xx)
    distance,idx=ndimage.distance_transform_edt(UNKNOWN,sampling=PITCH,return_indices=True)
    nearest=residual[idx[0],idx[1]]
    fade=np.exp(-((distance/.013)**2))
    candidate=plane+ndimage.gaussian_filter(nearest*fade,1.15)+quilt*(1-fade)
    predictions={'plane':plane,'linear':linear,'lego':candidate}
    predictions={k:np.where(UNKNOWN,v,visible) for k,v in predictions.items()}
    assert all(np.array_equal(v[~UNKNOWN],visible[~UNKNOWN]) for v in predictions.values())
    return predictions

def score_patch(truth,quilt):
    visible=truth.copy();visible[UNKNOWN]=np.nan
    pred=predict(visible,quilt)
    common=SCORE&np.logical_and.reduce([np.isfinite(v) for v in pred.values()])
    n=int(common.sum())
    if not n:return None
    errors={k:abs(v[common]-truth[common])*1000 for k,v in pred.items()}
    return dict(common=n,required=int(SCORE.sum()),observed_hash=digest(visible[~UNKNOWN]),
        metrics={k:dict(mae_mm=float(np.mean(v)),p90_mm=float(np.percentile(v,90))) for k,v in errors.items()})

def self_test():
    y,x=np.indices((SIZE,SIZE))
    plane=.005+y*.00002-x*.00004
    vis=plane.copy();vis[UNKNOWN]=np.nan
    p=predict(vis,np.zeros_like(plane))
    assert max(abs(p['plane']-plane).ravel())<1e-12
    assert max(abs(p['linear']-plane).ravel())<1e-12
    assert max(abs(p['lego']-plane).ravel())<1e-12
    mutant=plane.copy();mutant[UNKNOWN]+=1
    assert score_patch(plane,np.zeros_like(plane))['observed_hash']==score_patch(mutant,np.zeros_like(plane))['observed_hash']
    assert score_patch(mutant,np.zeros_like(plane))['metrics']['plane']['mae_mm']>999
    # Direct inference receives a NaN center & guard; no truth passed to it.
    assert np.array_equal(p['plane'][~UNKNOWN],vis[~UNKNOWN])
    try:
        predict(plane,np.zeros_like(plane))
    except AssertionError:pass
    else:raise AssertionError('unmasked truth accepted')

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--reference',type=Path,required=True)
    parser.add_argument('--out',type=Path,required=True)
    a=parser.parse_args();self_test()
    for key,name in dict(rad_label='rad.xml',browse='browse.png',xyr_label='xyr.xml',xyr_image='xyr.IMG').items():
        assert api['sha'](a.reference/name)==near['EXPECTED'][key]
    cam=api['Camera'](a.reference/'rad.xml',a.reference/'browse.png')
    ops=api['Camera'](a.reference/'xyr.xml',a.reference/'browse.png')
    assert cam.utc==ops.utc and cam.frame==ops.frame and all(np.array_equal(getattr(cam,n),getattr(ops,n)) for n in 'cahvor')
    xyz,valid=xyr['decode'](ops.root,(a.reference/'xyr.IMG').read_bytes())
    _,support,_=xyr['audit_map'](xyz,valid,cam,cam.a)
    split=xyz.shape[1]//2
    train=xyz[:,:split][support[:,:split]]
    held=xyz[:,split:][support[:,split:]]
    origin,basis=chart(train,cam)
    t,train_out=raster(train,cam,origin,basis)
    # Everything model-related is established before processing the test-side raster.
    seeds,nseed=seed_bank(t)
    field=lego['quilt'](t.shape,seeds,PITCH,seed=37)
    assert np.isfinite(field).all()
    h,held_out=raster(held,cam,origin,basis)
    overlap=np.isfinite(t)&np.isfinite(h)
    h[overlap]=-np.inf  # training bins may never enter test collar/target
    rows=[];eligible=0;equivalent=0;counts={}
    for y in range(0,h.shape[0]-SIZE+1,SIZE):
        for x in range(0,h.shape[1]-SIZE+1,SIZE):
            z=h[y:y+SIZE,x:x+SIZE]
            if not np.isfinite(z).all():continue
            eligible+=1
            receipt=score_patch(z,field[y:y+SIZE,x:x+SIZE])
            if receipt is None:continue
            equivalent+=receipt['common']
            quadrant=('S' if y+SIZE//2<HALF else 'N')+('L' if x+SIZE//2<HALF else 'R')
            counts[quadrant]=counts.get(quadrant,0)+1
            rows.append(dict(origin_grid=[y,x],quadrant=quadrant,**receipt))
    coverage=equivalent/(eligible*int(SCORE.sum())) if eligible else 0.
    summary={}
    for method in ('plane','linear','lego'):
        if rows:
            summary[method]={key:float(np.median([r['metrics'][method][key] for r in rows])) for key in ('mae_mm','p90_mm')}
    gains={}
    for control in ('plane','linear'):
        if summary:
            gains[control]=dict(median_mae_gain=1-summary['lego']['mae_mm']/max(summary[control]['mae_mm'],1e-12),
                p90_ratio=summary['lego']['p90_mm']/max(summary[control]['p90_mm'],1e-12))
    criteria=dict(support=len(rows)>=12 and sum(v>=3 for v in counts.values())>=2,
        coverage=coverage>=.95,
        observed_unchanged=True,
        gain={k:(v['median_mae_gain']>=.15 and v['p90_ratio']<=1.10) for k,v in gains.items()})
    def hash_text(path):
        return hashlib.sha256(path.read_text(encoding='utf-8-sig').encode('utf-8')).hexdigest()
    code_hash=hash_text(Path(__file__))
    receipt=dict(status='HOLD' if criteria['support'] else 'NOT_MEASURED',preregistration_commit=PRE_REG,
        base_scene_commit=BASE_SCENE,code_sha256_lf=code_hash,lego_sha256_lf=hash_text(HERE/'proto-sol3-lego-seeds.py'),source_hashes=near['EXPECTED'],camera_time=cam.utc,camera_frame=cam.frame,
        world_placement='Known Sol3 RMC 1/52/16; metric local chart only. No DTM fit or new geographic placement.',
        uncertain='No independent stereo error bound or held third camera. PASS of numerical gates would not mean physical accuracy.',
        grid=dict(pitch_m=PITCH,shape=list(t.shape),origin_relative_camera=origin.tolist(),basis=basis.tolist(),
            train_samples=len(train),held_samples=len(held),train_clipped=train_out,held_clipped=held_out,
            overlap_bins=int(overlap.sum()),train_seed_windows=nseed,test_windows=eligible),
        seeds=[dict(origin_grid=[s['y'],s['x']],sha256=digest(s['h'])) for s in seeds],
        quilt_sha256=digest(field),common_coverage=coverage,quadrants=counts,criteria=criteria,
        metrics=summary,gain_vs=gains,rows=rows)
    a.out.mkdir(parents=True,exist_ok=False)
    (a.out/'receipt.json').write_text(json.dumps(receipt,indent=2)+'\n')
    print(json.dumps({k:v for k,v in receipt.items() if k not in ('rows','seeds')},indent=2))

if __name__=='__main__':main()

