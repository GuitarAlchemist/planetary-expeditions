"""Directional Haar witness on held-out Sol3 XYZ; no refit, no runtime integration."""
import argparse, hashlib, json, os, runpy, subprocess
from pathlib import Path
os.environ.setdefault('OPENBLAS_NUM_THREADS','1')
import numpy as np
HERE=Path(__file__).parent
near=runpy.run_path(str(HERE.parent/'stereo-depth-witness'/'sol3-near-reference.py'))
tile=runpy.run_path(str(HERE/'proto-sol3-spectrum-tile.py'))
scale=runpy.run_path(str(HERE.parent/'stereo-depth-witness'/'sol3-scale-recipe.py'))
IX='d7c22fdd6a62becb66b9d7246ea85850e7c55854'
RECEIPT='eb2d4d158e59657a379d0c976d74954a2e27b0be4118cd39ef6c79229c106364'

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def detrend(p):
    c=p.reshape(-1,3);c-=c.mean(axis=0);_,_,vh=np.linalg.svd(c,full_matrices=False);return (c@vh[-1]).reshape(32,32)
def profiles(z):return np.concatenate([z,z.T],axis=0)
def main():
    p=argparse.ArgumentParser();p.add_argument('--ix',type=Path,required=True);p.add_argument('--reference',type=Path,required=True);p.add_argument('--receipt',type=Path,required=True);p.add_argument('--out',type=Path,required=True);p.add_argument('--phase-audit',action='store_true');a=p.parse_args()
    assert sha(a.receipt)==RECEIPT
    a.out.mkdir(parents=True,exist_ok=False)
    pinned=subprocess.check_output(['git','-C',str(a.ix),'show',IX+':crates/ix-signal/src/wavelet.rs']);(a.out/'wavelet.rs').write_bytes(pinned)
    (a.out/'adapter.rs').write_bytes((HERE/'proto-ix-haar-adapter.rs').read_bytes())
    exe=a.out/'ix-haar.exe';subprocess.run(['rustc','--edition=2021','-O',str(a.out/'adapter.rs'),'-o',str(exe)],check=True)
    # Known x alternating -> finest band only; zero -> no energy. Roundtrip asserted by actual IX.
    lines=['flat,'+','.join(['0']*32),'alternating,'+','.join(str((-1)**i) for i in range(32))]
    input_paths=dict(rad_label=a.reference/'rad.xml',browse=a.reference/'browse.png',xyr_label=a.reference/'xyr.xml',xyr_image=a.reference/'xyr.IMG')
    for key,file in input_paths.items():assert sha(file)==near['EXPECTED'][key]
    api=near['api'];xyr=near['xyr'];camera=api['Camera'](input_paths['rad_label'],input_paths['browse']);ops=api['Camera'](input_paths['xyr_label'],input_paths['browse']);assert camera.frame==ops.frame and camera.utc==ops.utc and all(np.array_equal(getattr(camera,n),getattr(ops,n)) for n in 'cahvor')
    points,valid=xyr['decode'](ops.root,input_paths['xyr_image'].read_bytes());_,support,_=xyr['audit_map'](points,valid,camera,camera.a)
    truth=json.loads(a.receipt.read_text());counts={};span_stats={};phases=range(4) if a.phase_audit else range(1);margin=3 if a.phase_audit else 0
    for row in truth['rows']:
        name=row['reserved'];x0,y0,x1,y1=scale['REGIONS'][name];recipe=row['recipe'];control=row['control_recipe'];h=tile['replay'](recipe,43);b=tile['replay'](control,43)
        assert hashlib.sha256(h.astype('<f8').tobytes()).hexdigest()==row['tile_sha256']
        windows=0;spans={phase:[] for phase in phases}
        for cy in range(y0+16,y1-16-margin,12):
            for cx in range(x0+16,x1-16-margin,12):
                # Every offset uses exactly the same valid 35x35 native support.
                if not support[cy-16:cy+16+margin,cx-16:cx+16+margin].all():continue
                tx=64+(windows%5)*32;ty=64+((windows//5)%5)*32
                for phase in phases:
                    patch=points[cy-16+phase:cy+16+phase,cx-16+phase:cx+16+phase].copy();wx=np.linalg.norm(patch[:,-1]-patch[:,0],axis=1).mean();wy=np.linalg.norm(patch[-1]-patch[0],axis=1).mean();spans[phase].append([wx,wy]);yy,xx=np.meshgrid(np.linspace(-wy/2,wy/2,32),np.linspace(-wx/2,wx/2,32),indexing='ij')
                    # Match the physical offset approximately without wrapping or filling NASA support.
                    def synthetic(z,p):return detrend(np.stack([xx,yy,tile['sample'](z,tx+(xx+phase*wx/31)/p['dx'],ty+(yy+phase*wy/31)/p['dy'])],axis=-1))
                    for kind,z in [('nasa',detrend(patch)),('spectral',synthetic(h,recipe)),('single',synthetic(b,control))]:
                        for i,line in enumerate(profiles(z)):
                            prefix=f'{name}|{phase}' if a.phase_audit else name
                            lines.append(f'{prefix}|{kind}|{"x" if i<32 else "y"},'+','.join(f'{v:.17e}' for v in line))
                windows+=1
        counts[name]=windows;span_stats[name]={phase:np.median(v,axis=0).tolist() if v else None for phase,v in spans.items()}
    assert all(counts.values());res=subprocess.run([str(exe.resolve())],input='\n'.join(lines)+'\n',text=True,capture_output=True,check=True);groups={}
    for line in res.stdout.splitlines():
        id,*parts=line.split(',');groups.setdefault(id,[]).append([float(x) for x in parts])
    assert np.max(np.abs(groups['flat']))==0 and np.allclose(groups['alternating'][0],[2**.5,0,0,0,0])
    rows=[]
    for name,n in counts.items():
        for phase in phases:
            prefix=f'{name}|{phase}' if a.phase_audit else name
            for axis in ('x','y'):
                vals={k:np.median(groups[f'{prefix}|{k}|{axis}'],axis=0) for k in ['nasa','spectral','single']};reference=vals['nasa'];assert np.all(reference>0)
                row={'region':name,'axis':axis,'windows':n,'line_count':len(groups[f'{prefix}|nasa|{axis}']),'approx_median_span':span_stats[name][phase][0 if axis=='x' else 1],'nasa_band_rms':reference.tolist(),'spectral_band_rms':vals['spectral'].tolist(),'single_band_rms':vals['single'].tolist(),'spectral_relative_error':float(np.mean(abs(vals['spectral']-reference)/reference)),'single_relative_error':float(np.mean(abs(vals['single']-reference)/reference))}
                if a.phase_audit:row['diagonal_phase']=phase
                rows.append(row)
    result={'status':'HOLD','ix_commit':IX,'ix_wavelet_sha256':hashlib.sha256(pinned).hexdigest(),'tile_receipt_sha256':RECEIPT,'support':counts,'rows':rows,'limits':'Same previously observed Sol3 reserved regions, not a new capture. 32px complete windows. Directional signed distance to local orthogonal plane; matched approximate median XYZ span per patch but raw camera grid is irregular. Haar levels measured by RMS of coefficients (not power spectral density). No refit, no Vulkan or material claim. Synthetic centers can repeat across windows.'}
    if a.phase_audit:result['phase_audit']='Four diagonal offsets 0..3 on common 35x35 valid support, no wrap, no refit; not all Haar phases.'
    (a.out/'receipt.json').write_text(json.dumps(result,indent=2));print(json.dumps(result,indent=2))
if __name__=='__main__':main()
