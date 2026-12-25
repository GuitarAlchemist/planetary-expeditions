"""Sol3 conservative local hole completion + Haar detail audit.
Measured samples remain immutable. A successful fit is an inferred patch,
not new NASA data. Large gaps and discontinuities remain UNKNOWN.
"""
import argparse, hashlib, json, runpy
from pathlib import Path
import numpy as np
from scipy import ndimage
from PIL import Image
HERE=Path(__file__).parent
measured=runpy.run_path(str(HERE/'proto-sol3-measured-surface.py'))
near,api,xyr=measured['near'],measured['api'],measured['xyr']
MAX_SIDE=17
MAX_RING_RMS=.00045
MAX_RING_P95=.0009
MAX_EDGE=.003
MAX_EXTRAP=.001
RING=3

def design(y,x):
    return np.column_stack([np.ones(len(y)),y,x])

def estimate(patch,known,hole):
    """Affine fit to 3px complete native ring; fail closed on rough edges."""
    ring=ndimage.binary_dilation(hole,iterations=RING)&~hole
    if not ring.any() or not known[ring].all():
        return None
    for dy,dx in [(0,1),(1,0)]:
        a=patch[:patch.shape[0]-dy,:patch.shape[1]-dx]
        b=patch[dy:,dx:]
        m=ring[:ring.shape[0]-dy,:ring.shape[1]-dx]&ring[dy:,dx:]
        if m.any() and np.max(np.linalg.norm(a[m]-b[m],axis=1))>MAX_EDGE:
            return None
    y,x=np.nonzero(ring);yy,xx=np.nonzero(hole)
    X=design(y,x);q=patch[ring]
    coeff,_,rank,_=np.linalg.lstsq(X,q,rcond=None)
    if rank!=3:return None
    residual=np.linalg.norm(X@coeff-q,axis=1)
    if np.sqrt(np.mean(residual**2))>MAX_RING_RMS or np.percentile(residual,95)>MAX_RING_P95:
        return None
    pred=design(yy,xx)@coeff
    if (pred<q.min(axis=0)-MAX_EXTRAP).any() or (pred>q.max(axis=0)+MAX_EXTRAP).any():
        return None
    nearest_idx=ndimage.distance_transform_edt(~ring,return_distances=False,return_indices=True)
    nearest=patch[nearest_idx[0,yy,xx],nearest_idx[1,yy,xx]]
    return pred,nearest

def haar_energy(h):
    """Orthonormal 2D Haar detail energy at 2/4/8/16/32 samples."""
    h=h.astype(float,copy=True); energies=[]
    while min(h.shape)>=2:
        a,b,c,d=h[::2,::2],h[::2,1::2],h[1::2,::2],h[1::2,1::2]
        bands=((a-b+c-d)/2,(a+b-c-d)/2,(a-b-c+d)/2)
        energies.append([float(np.sum(t*t)) for t in bands])
        h=(a+b+c+d)/2
    return np.array(energies),h

def self_test():
    y,x=np.indices((32,32));p=np.stack([x*.0007,y*.0007,(x+2*y)*.0001],axis=-1)
    hole=(abs(y-16)<=4)&(abs(x-16)<=4);known=~hole
    estimate_plane=estimate(p,known,hole)
    assert estimate_plane is not None and np.max(np.abs(estimate_plane[0]-p[hole]))<1e-10
    poisoned=p.copy();poisoned[:,16:,2]+=.01
    assert estimate(poisoned,known,hole) is None
    bad=known.copy();bad[10,16]=False
    assert estimate(p,bad,hole) is None
    constant=np.full((32,32),2.)
    e,mean=haar_energy(constant);assert not e.any() and np.isclose(mean[0,0]**2,np.sum(constant**2))
    pattern=(-1.)**(x+y);e,mean=haar_energy(pattern)
    assert e[0,2]==1024 and np.count_nonzero(e)==1 and not mean.any()
    e,mean=haar_energy(p[...,2]);assert np.isclose(e.sum()+np.sum(mean**2),np.sum(p[...,2]**2))
    print('PASS affine plane; depth discontinuity; incomplete ring; Haar constant/checkerboard/Parseval')

def holdout(p,support):
    """Predeclared nonoverlapping 32px windows, tested at three hole sizes."""
    report={}
    for side in (5,9,17):
        rows=[];attempted=eligible=0;energy_actual=np.zeros((5,3));energy_fit=energy_actual.copy();energy_near=energy_actual.copy()
        for y in range(0,p.shape[0]-31,48):
            for x in range(0,p.shape[1]-31,48):
                attempted+=1
                mask=support[y:y+32,x:x+32]
                if not mask.all():continue
                eligible+=1
                q=p[y:y+32,x:x+32]
                hole=np.zeros((32,32),bool);lo=(32-side)//2;hole[lo:lo+side,lo:lo+side]=True
                r=estimate(q,~hole,hole)
                if r is None:continue
                pred,nn=r;gt=q[hole]
                rows.append((np.linalg.norm(pred-gt,axis=1),np.linalg.norm(nn-gt,axis=1)))
                # Determine normal only from visible ring/exterior, not withheld data.
                visible=q[~hole];origin=visible.mean(axis=0)
                _,_,vh=np.linalg.svd(visible-origin,full_matrices=False);normal=vh[-1]
                h=(q-origin)@normal
                recon=h.copy();recon[hole]=(pred-origin)@normal
                control=h.copy();control[hole]=(nn-origin)@normal
                energy_actual+=haar_energy(h)[0];energy_fit+=haar_energy(recon)[0];energy_near+=haar_energy(control)[0]
        if not rows:
            report[str(side)]={'attempted':attempted,'eligible':eligible,'accepted':0,'status':'NOT_MEASURED'};continue
        a=np.concatenate([r[0] for r in rows]);b=np.concatenate([r[1] for r in rows])
        q=measured['quantiles']
        report[str(side)]=dict(attempted=attempted,eligible=eligible,accepted=len(rows),coverage=len(rows)/eligible,points=len(a),
              affine_mm=q(a*1000),nearest_mm=q(b*1000),
              haar_fit_energy_ratio_per_scale=(energy_fit.sum(axis=1)/np.maximum(energy_actual.sum(axis=1),1e-30)).tolist(),
              haar_nearest_energy_ratio_per_scale=(energy_near.sum(axis=1)/np.maximum(energy_actual.sum(axis=1),1e-30)).tolist(),
              status='PASS' if np.percentile(a,95)<=.001 and np.median(a)<np.median(b) and len(rows)>=30 else 'HOLD')
    return report

def complete(p,support,admitted_sides):
    """Connected holes. No border extrapolation, no chain propagation."""
    labels,count=ndimage.label(~support)
    out=p.copy();inferred=np.zeros(support.shape,bool)
    reasons={'large_or_open':0,'ring_or_fit':0,'admitted':0}
    for id,sl in enumerate(ndimage.find_objects(labels),1):
        if sl is None:continue
        sy,sx=sl;h,w=sy.stop-sy.start,sx.stop-sx.start
        side=next((n for n in admitted_sides if max(h,w)<=n),None)
        if side is None or sy.start<RING or sx.start<RING or sy.stop+RING>support.shape[0] or sx.stop+RING>support.shape[1]:
            reasons['large_or_open']+=1;continue
        box=(slice(sy.start-RING,sy.stop+RING),slice(sx.start-RING,sx.stop+RING))
        hole=labels[box]==id
        r=estimate(p[box],support[box],hole)
        if r is None:reasons['ring_or_fit']+=1;continue
        out[box][hole]=r[0];inferred[box][hole]=True;reasons['admitted']+=1
    assert np.array_equal(out[support],p[support]) and not np.any(inferred&support)
    return out,inferred,reasons,count

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--reference',type=Path,required=True);parser.add_argument('--out',type=Path,required=True)
    parser.add_argument('--prior',type=Path,required=True);a=parser.parse_args()
    self_test()
    for key,name in dict(rad_label='rad.xml',browse='browse.png',xyr_label='xyr.xml',xyr_image='xyr.IMG').items():
        assert api['sha'](a.reference/name)==near['EXPECTED'][key]
    prior=json.loads((a.prior/'receipt.json').read_text())
    assert prior['source_hashes']==near['EXPECTED']
    cam=api['Camera'](a.reference/'rad.xml',a.reference/'browse.png')
    ops=api['Camera'](a.reference/'xyr.xml',a.reference/'browse.png')
    assert cam.utc==ops.utc and cam.frame==ops.frame and all(np.array_equal(getattr(cam,n),getattr(ops,n)) for n in 'cahvor')
    xyz,valid=xyr['decode'](ops.root,(a.reference/'xyr.IMG').read_bytes())
    _,support,_=xyr['audit_map'](xyz,valid,cam,cam.a)
    p=(xyz-cam.c)@np.array(prior['rigid_basis'])
    result=holdout(p,support)
    # A larger hole cannot pass unless all smaller tested sizes pass.
    admitted=[]
    for n in (5,9,17):
        if result[str(n)]['status']!='PASS':break
        admitted.append(n)
    out,inferred,reasons,count=complete(p,support,admitted)
    final=support|inferred
    a.out.mkdir(parents=True,exist_ok=False)
    mask=np.zeros((*support.shape,3),np.uint8);mask[support]=[61,165,142];mask[inferred]=[255,195,58]
    Image.fromarray(mask).save(a.out/'provenance.png')
    comparison=[]
    for stride in (2,4,8):
        old_v,old_f,old_k,_,_=measured['mesh'](p,support,stride)
        v,f,k,_,_=measured['mesh'](out,final,stride)
        assert (k|old_k==k).all() and not np.any(old_k&~k)
        # Verify the original native samples exactly against prior mesh.
        before=np.load(a.prior/f'mesh-{stride}.npz')
        assert np.array_equal(old_v.astype('f4'),before['vertices']) and np.array_equal(old_f.astype('i4'),before['faces'])
        np.savez_compressed(a.out/f'mesh-{stride}.npz',vertices=v.astype('f4'),faces=f.astype('i4'))
        comparison.append(dict(stride=stride,old_triangles=len(old_f),new_triangles=len(f),new_cells=int(k.sum()-old_k.sum())))
    report=prior|dict(status='HOLD_INFERRED_SURFACE',completion=dict(holdout=result,admitted_sizes=admitted,connected_holes=count,reasons=reasons,measured=int(support.sum()),inferred=int(inferred.sum()),unknown=int((~final).sum()),total=final.size,mesh=comparison,haar_scale_unit='native sample grid, approximate physical footprint varies; 2/4/8/16/32 samples',limits='Same-acquisition artificial square holes, not true hidden rock validation. Affine fill only on complete smooth boundary ring; no chain propagation. Haar ratios are full-window pooled energies, diluted by unchanged pixels. Unknown remains unknown.'))
    (a.out/'receipt.json').write_text(json.dumps(report,indent=2),encoding='utf-8')
    print(json.dumps(report['completion'],indent=2))
if __name__=='__main__':main()

