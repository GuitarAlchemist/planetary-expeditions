"""Throwaway offline Sol 3 Lego tile: fixed seed, fit calibration only, evaluate held-out profiles."""
import argparse, hashlib, json, os, runpy
from pathlib import Path
os.environ.setdefault('OPENBLAS_NUM_THREADS','1')
import numpy as np
from PIL import Image, ImageDraw, ImageFont

VERSION='lego-spectrum-tile@1'
DIGEST='fa0e38951120c37e5323f7290f54b0ed0a37aff08a5ace6433a9420eb88a794a'
SCALES=(5,11,31); SIDE=256; SLOPES=np.arange(1.5,5.01,.25)
plane=runpy.run_path(str(Path(__file__).parents[1]/'stereo-depth-witness'/'sol3-scale-recipe.py'))['plane']

def digest(path): return hashlib.sha256(path.read_bytes()).hexdigest()
def spectrum(seed, beta, dx,dy,spacing, single=False):
    """Deterministic random-phase spectrum in physical-coordinate frequency units."""
    noise=np.random.default_rng(seed).normal(size=(SIDE,SIDE))
    f=np.hypot(np.fft.fftfreq(SIDE,d=dy)[:,None],np.fft.rfftfreq(SIDE,d=dx)[None,:])*spacing
    lo,hi=(1/12,1/6) if single else (1/64,.5)
    weight=np.zeros_like(f); mask=(f>=lo)&(f<=hi); weight[mask]=f[mask]**(-beta/2)
    h=np.fft.irfft2(np.fft.rfft2(noise)*weight,s=(SIDE,SIDE)); h-=h.mean(); return h/h.std()
def sample(h,x,y):
    i=np.floor(x).astype(int); j=np.floor(y).astype(int); fx=x-i;fy=y-j
    if i.min()<0 or j.min()<0 or i.max()+1>=SIDE or j.max()+1>=SIDE:raise ValueError('sample outside tile')
    return ((1-fx)*(1-fy)*h[j,i]+fx*(1-fy)*h[j,i+1]+(1-fx)*fy*h[j+1,i]+fx*fy*h[j+1,i+1])
def measure(h,dx,dy,region):
    # Matched physical spans even when held-out region has another native footprint.
    result=[]
    for n,entry in zip(SCALES,region['scales']):
        assert n==entry['pixels']; _,_,wx,wy=entry['median']
        y,x=np.meshgrid(np.linspace(-wy/2,wy/2,n),np.linspace(-wx/2,wx/2,n),indexing='ij')
        values=[]
        for cy in range(64,193,32):
            for cx in range(64,193,32):
                z=sample(h,cx+x/dx,cy+y/dy); values.append(plane(np.stack([x,y,z],axis=-1))[:2])
        result.append(np.median(values,axis=0))
    return np.array(result)
def target(region): return np.array([r['median'][:2] for r in region['scales']])
def score(values,truth): return float(np.mean(np.abs(values-truth)/truth))
def fit(cal,seed,single=False):
    _,_,x,y=cal['scales'][-1]['median']; dx=x/60;dy=y/60;spacing=(dx*dy)**.5*2
    truth=target(cal); best=None
    for beta in ([0.] if single else SLOPES):
        raw=spectrum(seed,beta,dx,dy,spacing,single)
        # Measure plane residual at a tiny trial scale (orthogonal plane fit is nonlinear for steep height).
        trial=spacing*.5; pred=measure(raw*trial,dx,dy,cal)
        amp=float(trial*np.median(truth/pred))
        # Fixed three amplitude factors, no held-out observations consulted.
        for factor in (.8,1.,1.25):
            a=amp*factor; values=measure(raw*a,dx,dy,cal); err=score(values,truth)
            if best is None or err<best[0]:best=(err,float(beta),a,values)
    err,beta,a,values=best
    return {'beta':beta,'amplitude':a,'dx':dx,'dy':dy,'spacing':spacing,'calibration_relative_error':err,'calibration_predicted':values.tolist(),'single_band':single}
def replay(p,seed): return spectrum(seed,p['beta'],p['dx'],p['dy'],p['spacing'],p['single_band'])*p['amplitude']
def board(tiles,output):
    im=Image.new('RGB',(1100,550),(20,25,33)); d=ImageDraw.Draw(im)
    font=lambda n: ImageFont.truetype('segoeui.ttf',n)
    d.text((24,10),'Sol 3 | Synthetic geometry, not a photograph',font=font(28),fill='white')
    for i,(name,tile,p,errors) in enumerate(tiles):
        gy,gx=np.gradient(tile,p['dy'],p['dx']); normal=np.stack([-gx,-gy,np.ones_like(tile)],-1);normal/=np.linalg.norm(normal,axis=-1,keepdims=True)
        light=np.array([-.7,-.35,.62]); light/=np.linalg.norm(light)
        illum=.15+.85*np.maximum(0,normal@light); gray=np.uint8(255*np.clip(illum,0,1)); image=Image.fromarray(gray).resize((480,480),Image.Resampling.NEAREST)
        x=25+i*550;im.paste(image,(x,55));d.rectangle((x,55,x+480,105),fill=(20,25,33));d.text((x+8,60),f'{name} | reserved error {errors*100:.1f}%',font=font(20),fill='white')
    im.save(output)
def main():
    ap=argparse.ArgumentParser();ap.add_argument('--recipe',type=Path,required=True);ap.add_argument('--out',type=Path,required=True);a=ap.parse_args()
    if digest(a.recipe)!=DIGEST:raise ValueError('unbound recipe')
    r=json.loads(a.recipe.read_text());assert r['status']=='HOLD' and r['seed']==42
    # Fit entire bounded candidate list before accessing reserved height targets.
    fits=[(fit(c,42),fit(c,42,True)) for c in r['calibrationRegions']]
    rows=[];tiles=[]
    for cal,held,(p,baseline) in zip(r['calibrationRegions'],r['heldOutRegions'],fits):
        assert cal['region'][0]==held['region'][0]
        h=replay(p,43); assert np.array_equal(h,replay(p,43)); assert not np.array_equal(h,replay(p,44))
        predicted=measure(h,p['dx'],p['dy'],held); b=measure(replay(baseline,43),baseline['dx'],baseline['dy'],held);truth=target(held)
        flat=measure(np.zeros_like(h),p['dx'],p['dy'],held);assert np.max(flat)<1e-12
        errors={'spectral':score(predicted,truth),'single_band':score(b,truth),'plane':score(flat,truth)}
        rows.append({'calibration':cal['region'],'reserved':held['region'],'calibration_centers':cal['completeCenters'],'reserved_centers':held['completeCenters'],'recipe':p,'control_recipe':baseline,'target':truth.tolist(),'spectral_predicted':predicted.tolist(),'single_band_predicted':b.tolist(),'relative_error':errors,'tile_sha256':hashlib.sha256(h.astype('<f8').tobytes()).hexdigest()})
        tiles.append((cal['region'],h,p,errors['spectral']))
    assert len(rows)==2
    a.out.mkdir(parents=True,exist_ok=False)
    result={'status':'HOLD','method':VERSION,'source_recipe_sha256':DIGEST,'train_seed':42,'eval_seed':43,'scales_pixels':list(SCALES),'fit_slopes':SLOPES.tolist(),'relative_error_definition':'mean abs relative error across 3 scales x 2 plane-residual statistics','rows':rows,'limits':'Synthetic geometric texture only; no materials, no actual world pose, no independent unseen capture. Tuning uses only R1/S1. R2/S2 were previously observed, not blind. Single-band is a synthetic comparator, not the current Vulkan shader. No runtime promotion.'}
    (a.out/'receipt.json').write_text(json.dumps(result,indent=2));board(tiles,a.out/'tiles.png');print(json.dumps(result,indent=2))
if __name__=='__main__':main()
