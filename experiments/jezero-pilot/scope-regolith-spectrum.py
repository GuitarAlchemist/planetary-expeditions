"""CPU spectral counter-witness for the knitted V2 vs stochastic V3 regolith.
Reads actual GLSL constants. Numerical fields are not GPU images or NASA maps.
"""
import argparse, hashlib, json, re, subprocess
from pathlib import Path
import numpy as np

HERE=Path(__file__).resolve().parent
V2='13f13343b47144a016c4e69355f607095ba1f239'
V3_SHADER=HERE.parent.parent/'src/PlanetaryExpeditions/shaders/pilot/scope-regolith.glsl'
SHADER_GIT='src/PlanetaryExpeditions/shaders/pilot/scope-regolith.glsl'
V2_RE=r'regolithBand\(p,dpdx,dpdy,vec2\(([-.\d]+),([-.\d]+)\),([-.\d]+),([-.\d]+),([-.\d]+),([-.\d]+)\)'
V3_RE=r'regolithGrains\(p,dpdx,dpdy,([-.\d]+),([-.\d]+),([-.\d]+),0x([a-f0-9]+)u,density\)'

def smooth(l,h,v):
    t=np.clip((v-l)/(h-l),0,1);return t*t*(3-2*t)

def hash_draw(x,y,salt):
    h=x.astype(np.uint32)*np.uint32(0x9e3779b9)^y.astype(np.uint32)*np.uint32(0x85ebca6b)^np.uint32(salt)
    h=(h^(h>>np.uint32(16)))*np.uint32(0x7feb352d)
    h=(h^(h>>np.uint32(15)))*np.uint32(0x846ca68b)
    return ((h^(h>>np.uint32(16)))>>np.uint32(8)).astype(float)/16777215.

def v2(p,bands,dx,dy):
    o=np.zeros((3,*p.shape[1:]))
    for x,y,w,phase,height,albedo in bands:
        k=np.array([x,y])/w;du=k@dx;dv=k@dy
        gain=(1-smooth(.20,.45,max(abs(du),abs(dv))))*np.sinc(du)*np.sinc(dv)
        theta=2*np.pi*((k[:,None,None]*p).sum(axis=0)+phase)
        o[0]+=gain*albedo*np.cos(theta+1.13)
        o[1:]+=gain*(-2*np.pi*height)*k[:,None,None]*np.sin(theta)
    return .75*o

def kernel(q,r,tone,height):
    z=q/r
    t=np.maximum(0,1-(z*z).sum(axis=0))
    return np.concatenate([(t**3*tone)[None],-6*height*z*t**2/r],axis=0)

def v3(p,bands,dx,dy):
    o=np.zeros((3,*p.shape[1:]))
    density=.67;strength=.80
    for cell,height,albedo,salt in bands:
        coverage=.5*(np.linalg.norm(dx)+np.linalg.norm(dy))/(.29*cell)
        keep=1-smooth(.20,.63,coverage)
        if keep==0:continue
        mix=smooth(.06,.18,coverage)
        grid=p/cell;home=np.floor(grid).astype(np.int32);within=(grid-home)*cell
        sx=dx[:,None,None]*.288675134594813;sy=dy[:,None,None]*.288675134594813
        for y in range(-1,2):
            for x in range(-1,2):
                i=home[0]+x;j=home[1]+y
                occupied=hash_draw(i,j,salt)<=density
                center=cell*np.stack((x+hash_draw(i,j,salt^0x45b8a3f1),y+hash_draw(i,j,salt^0x91572d43)))
                r=cell*(.29+(.57-.29)*hash_draw(i,j,salt^0x21384fb9))
                tone=albedo*(2*hash_draw(i,j,salt^0xdf5488a1)-1)
                rise=height*(2*hash_draw(i,j,salt^0x4a761b29)-1)
                q=within-center
                val=kernel(q,r,tone,rise)
                if mix>0:
                    box=.25*sum(kernel(q+a*sx+b*sy,r,tone,rise) for a in (-1,1) for b in (-1,1))
                    val=(1-mix)*val+mix*box
                o+=val*occupied*keep
    o[0]=.12*o[0]/np.sqrt(.0144+o[0]**2)
    o[1:]*=.32/np.sqrt(.1024+(o[1:]**2).sum(axis=0))
    return strength*o

def metrics(z,spacing):
    n=z.shape[0]
    z=z-z.mean()
    win=np.outer(np.hanning(n),np.hanning(n))
    power=abs(np.fft.fftshift(np.fft.fft2(z*win)))**2
    power[n//2,n//2]=0
    peak=float(np.sort(power.ravel())[-10:].sum()/power.sum())
    # Nonzero directional-frequency energy, modulo 180 degrees.
    f=np.fft.fftshift(np.fft.fftfreq(n,spacing))
    fy,fx=np.meshgrid(f,f,indexing='ij')
    angle=np.mod(np.arctan2(fy,fx),np.pi)
    bins=np.histogram(angle,bins=np.linspace(0,np.pi,13),weights=power)[0]
    directional=float(bins.max()/bins.sum())
    ac=np.fft.fftshift(np.fft.ifft2(abs(np.fft.fft2(z))**2).real)
    ds=np.arange(-n//2,n//2)*spacing
    r=np.hypot(ds[:,None],ds[None,:])
    lag=(r>=.005)&(r<=.015)
    long_ac=float(np.max(abs(ac[lag]))/ac[n//2,n//2]) if lag.any() else None
    return dict(rms=float(np.sqrt(np.mean(z*z))),top10_peak_fraction=peak,direction_max12=directional,long_lag_max=long_ac)

def main():
    parser=argparse.ArgumentParser();parser.add_argument('--out',type=Path,required=True);a=parser.parse_args()
    src2=subprocess.check_output(['git','show',f'{V2}:{SHADER_GIT}'])
    src3=V3_SHADER.read_bytes()
    b2=[tuple(map(float,x)) for x in re.findall(V2_RE,src2.decode('utf-8-sig'))]
    b3=[(float(c),float(h),float(a),int(s,16)) for c,h,a,s in re.findall(V3_RE,src3.decode('utf-8-sig'))]
    assert len(b2)==10 and len(b3)==3
    rows=[]
    for name,field,n in [('high',.059852675,384),('extreme',.004280997,256)]:
        pix=field/720;dx=np.array([pix,0]);dy=np.array([0,pix/.39195126])
        sample=field/n
        grid=(np.arange(n)-n/2)*sample
        yy,xx=np.meshgrid(grid,grid,indexing='ij')
        for cx,cy in [(3.5,7.5),(3.6,7.5),(3.5,7.6),(3.6,7.6)]:
            p=np.stack((cx+xx,cy+yy))
            results={}
            for label,fn,bands in [('V2',v2,b2),('V3',v3,b3)]:
                color,sx,sy=fn(p,bands,dx,dy)
                # Use a directional-light proxy only for visible texture peak comparison.
                shade=color-.85*sx+.45*sy
                results[label]=dict(shade=metrics(shade,sample),albedo=metrics(color,sample),
                                    slope_rms=float(np.sqrt(np.mean(sx*sx+sy*sy))),mean_albedo=float(color.mean()))
            rows.append(dict(field=name,center=[cx,cy],metrics=results))
    high=[r for r in rows if r['field']=='high']
    def median(rs,v,key,kind='shade'):return float(np.median([r['metrics'][v][kind][key] for r in rs]))
    gates={}
    for label in ['high','extreme']:
        subset=[r for r in rows if r['field']==label]
        gates[label]=dict(v2_peak=median(subset,'V2','top10_peak_fraction'),v3_peak=median(subset,'V3','top10_peak_fraction'),
                          v2_direction=median(subset,'V2','direction_max12','albedo'),v3_direction=median(subset,'V3','direction_max12','albedo'))
    gates['high']['v2_long_ac']=median(high,'V2','long_lag_max')
    gates['high']['v3_long_ac']=median(high,'V3','long_lag_max')
    # Predeclared primary anti-pattern metric: high-field peak fraction and
    # long-range autocorrelation at least halved. Extreme close-up only a
    # diagnostic, since a 4mm field is too small for the 5..15mm lag test.
    passed=gates['high']['v3_peak']<=.5*gates['high']['v2_peak'] and gates['high']['v3_long_ac']<=.5*gates['high']['v2_long_ac']
    report=dict(status='HOLD_GPU' if passed else 'HOLD_CPU_PATTERN_GATE',v2_commit=V2,
        v2_shader_sha256=hashlib.sha256(src2).hexdigest(),v3_shader_sha256=hashlib.sha256(src3).hexdigest(),
        primary_gate_pass=passed,gates=gates,rows=rows,
        note='Numerical fields on four disjoint planes per scale, same actual scope footprint and nominal grazing direction. Not rasterized Vulkan or NASA evidence.')
    a.out.parent.mkdir(parents=True,exist_ok=True)
    a.out.write_text(json.dumps(report,indent=2)+'\n')
    print(json.dumps({k:v for k,v in report.items() if k!='rows'},indent=2))

if __name__=='__main__':main()
