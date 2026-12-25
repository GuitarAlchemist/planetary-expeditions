"""Independent Sol15 XYZ transfer from frozen Sol3 Lego recipes (HOLD)."""
import argparse, hashlib, json, os, runpy, subprocess
from pathlib import Path
os.environ.setdefault('OPENBLAS_NUM_THREADS','1')
import numpy as np
from PIL import Image,ImageDraw,ImageFont
HERE=Path(__file__).parent
near=runpy.run_path(str(HERE.parent/'stereo-depth-witness'/'sol3-near-reference.py'))
tile=runpy.run_path(str(HERE/'proto-sol3-spectrum-tile.py'))
wave=runpy.run_path(str(HERE/'proto-sol3-ix-wavelet.py'))
ROIS={'R15A':(850,290,1020,460),'R15B':(1050,480,1220,650),'S15A':(350,500,520,650),'S15B':(450,850,620,1000)}
EXPECTED={'rad.xml':'704b3d8ff8fe9b62bc5b3a37e02afd854f6d6a9298e5193a9ed4e424a413191e','browse.png':'de3ddb43c16ec1436137cb60f44a06e8e926ca16e9a68d71f406d46f7ef8c1ac','xyr.xml':'8158a659217717a9bca1fd3188e6199b7640620b305eae329e384b4f492d483d','xyr.IMG':'a3ccf71a68d4a905d25331dfa0c4af977f3ca8d91c5927149d4162f6e1dc843d'}
SOL16_ROIS={'R16A':(285,520,455,665),'R16B':(850,650,1030,790),'S16A':(350,250,530,430),'S16B':(1150,850,1330,1030)}
SOL16_EXPECTED={'rad.xml':'335a0a9383d32c2656f16d9b6617fbe85e4da66fb447ed50ac2943d04643efe1','browse.png':'b61747b07583d366ea2420894b5ace3f0df824ade00d4ac446f9668c82118247','xyr.xml':'b4acdbf77abcb6abea3144db58f944b4c02e587a1eadf91fdf001710cc32dfde','xyr.IMG':'69654fa2891ee559d29f09400e366b17f93577bd8f8e69086b09863f3653a37a'}
IX_SHA='13f50cdaa06730104876ec620c0ae45c9ae85c51ddff855b80ed66de554de656'

def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def spans(p):return np.array([np.linalg.norm(p[:,-1]-p[:,0],axis=1).mean(),np.linalg.norm(p[-1]-p[0],axis=1).mean()])
def main():
    p=argparse.ArgumentParser();p.add_argument('--ix',type=Path,required=True);p.add_argument('--reference',type=Path,required=True);p.add_argument('--receipt',type=Path,required=True);p.add_argument('--recipe',type=Path,required=True);p.add_argument('--out',type=Path,required=True);p.add_argument('--sol',choices=['15','16'],default='15');a=p.parse_args()
    rois,expected,token,capture=(ROIS,EXPECTED,'0668273255_213ecm_n0030110zcam08000_1000luj','Sol15 0668273255 213') if a.sol=='15' else (SOL16_ROIS,SOL16_EXPECTED,'0668361165_087ecm_n0030386zcam03101_0630luj','Sol16 0668361165 087')
    assert sha(a.receipt)==wave['RECEIPT'] and sha(a.recipe)==tile['DIGEST'];assert all(sha(a.reference/k)==h for k,h in expected.items())
    a.out.mkdir(parents=True,exist_ok=False)
    pinned=subprocess.check_output(['git','-C',str(a.ix),'show',wave['IX']+':crates/ix-signal/src/wavelet.rs']);assert hashlib.sha256(pinned).hexdigest()==IX_SHA;(a.out/'wavelet.rs').write_bytes(pinned);(a.out/'adapter.rs').write_bytes((HERE/'proto-ix-haar-adapter.rs').read_bytes());exe=a.out/'ix-haar.exe';subprocess.run(['rustc','--edition=2021','-O',str(a.out/'adapter.rs'),'-o',str(exe)],check=True)
    # Display-only 16-bit grayscale browse -> RGB grid, no spatial transform.
    raw=Image.open(a.reference/'browse.png');assert raw.size==(1648,1200) and raw.mode=='I;16';gray=(np.asarray(raw)/257).astype(np.uint8);rgb=Image.fromarray(np.repeat(gray[...,None],3,axis=2));grid=a.out/'browse-rgb-grid.png';rgb.save(grid)
    api=near['api'];xyr=near['xyr'];camera=api['Camera'](a.reference/'rad.xml',grid);ops=api['Camera'](a.reference/'xyr.xml',grid);assert camera.frame==ops.frame and camera.utc==ops.utc and all(np.array_equal(getattr(camera,n),getattr(ops,n)) for n in 'cahvor')
    dp=near['fields'](ops.root,'Derived_Product_Parameters')[0];assert near['value'](dp,'derived_image_type_name')=='XYZ_FILTER_MAP' and near['value'](ops.root,'geometry_projection_type')=='Raw'
    sources=[near['value'](e,'lidvid_reference') for e in near['fields'](ops.root,'Source_Product_Internal')];assert len(sources)==2 and all(token in s for s in sources)
    points,valid=xyr['decode'](ops.root,(a.reference/'xyr.IMG').read_bytes());_,support,_=xyr['audit_map'](points,valid,camera,camera.a);assert points.shape==(1200,1648,3)
    frozen=json.loads(a.receipt.read_text());cal=json.loads(a.recipe.read_text());profiles={r['calibration'][0]:r for r in frozen['rows']};calibrations={r['region'][0]:r for r in cal['calibrationRegions']};lines=['flat,'+','.join(['0']*32),'alternating,'+','.join(str((-1)**i) for i in range(32))];results=[]
    for name,(x0,y0,x1,y1) in rois.items():
        typ=name[0];r=profiles[typ];recipe=r['recipe'];control=r['control_recipe'];refspan=np.array(calibrations[typ]['scales'][-1]['median'][2:]);h=tile['replay'](recipe,43);b=tile['replay'](control,43);assert hashlib.sha256(h.astype('<f8').tobytes()).hexdigest()==r['tile_sha256']
        roi=points[y0:y1,x0:x1];mask=support[y0:y1,x0:x1];edges=[np.linalg.norm(roi[:,1:]-roi[:,:-1],axis=-1)[mask[:,1:]&mask[:,:-1]],np.linalg.norm(roi[1:]-roi[:-1],axis=-1)[mask[1:]&mask[:-1]]]
        if any(not len(e) for e in edges):results.append({'region':name,'status':'NOT_MEASURED_NO_SUPPORT'});continue
        spacing=np.array([np.median(e) for e in edges]);sx,sy=np.clip(np.rint(refspan/30/spacing),1,8).astype(int);w=31*sx+1;hh=31*sy+1;attempted=full=accepted=0;ratios=[];metrics={k:[] for k in ('nasa','spectral','single')}
        for py in range(y0,y1-hh+1,12):
            for px in range(x0,x1-w+1,12):
                attempted+=1
                if not support[py:py+hh,px:px+w].all():continue
                full+=1;actual=points[py:py+hh:sy,px:px+w:sx].copy();assert actual.shape==(32,32,3);width=spans(actual);ratio=width/refspan;ratios.append(ratio.tolist())
                if np.any(ratio<.75) or np.any(ratio>1.25):continue
                wx,wy=width;yy,xx=np.meshgrid(np.linspace(-wy/2,wy/2,32),np.linspace(-wx/2,wx/2,32),indexing='ij');tx=64+(accepted%5)*32;ty=64+((accepted//5)%5)*32
                def synthetic(z,p):return np.stack([xx,yy,tile['sample'](z,tx+xx/p['dx'],ty+yy/p['dy'])],axis=-1)
                for kind,patch in [('nasa',actual),('spectral',synthetic(h,recipe)),('single',synthetic(b,control))]:
                    stats=[]
                    for n in tile['SCALES']:
                        half=n//2;stats.append(tile['plane'](patch[16-half:16+half+1,16-half:16+half+1])[:2])
                    metrics[kind].append(stats);z=wave['detrend'](patch.copy())
                    for i,line in enumerate(wave['profiles'](z)):lines.append(f'{name}|{kind}|{"x" if i<32 else "y"},'+','.join(f'{v:.17e}' for v in line))
                accepted+=1
        rr={'region':name,'raw_bounds':[x0,y0,x1,y1],'native_spacing':spacing.tolist(),'stride_xy':[int(sx),int(sy)],'attempted':attempted,'complete_native_support':full,'comparable_windows':accepted,'footprint_ratio_median':np.median(ratios,axis=0).tolist() if ratios else None,'status':'OBSERVED' if accepted else 'NOT_MEASURED_NO_COMPARABLE_SUPPORT'}
        if accepted:
            values={k:np.median(v,axis=0) for k,v in metrics.items()};ref=values['nasa'];rr['plane']={k:v.tolist() for k,v in values.items()};rr['plane_spectral_error']=tile['score'](values['spectral'],ref);rr['plane_single_error']=tile['score'](values['single'],ref)
        results.append(rr)
    res=subprocess.run([str(exe.resolve())],input='\n'.join(lines)+'\n',text=True,capture_output=True,check=True);groups={}
    for line in res.stdout.splitlines():
        id,*v=line.split(',');groups.setdefault(id,[]).append([float(x) for x in v])
    assert np.max(np.abs(groups['flat']))==0 and np.allclose(groups['alternating'][0],[2**.5,0,0,0,0])
    for rr in results:
        if rr.get('comparable_windows',0)==0:continue
        rr['haar']={}
        for axis in ('x','y'):
            v={k:np.median(groups[f'{rr["region"]}|{k}|{axis}'],axis=0) for k in ('nasa','spectral','single')};ref=v['nasa'];assert np.all(ref>0);rr['haar'][axis]={**{k:x.tolist() for k,x in v.items()},'spectral_error':tile['score'](v['spectral'],ref),'single_error':tile['score'](v['single'],ref)}
    result={'status':'HOLD','capture':capture,'source_hashes':expected,'frame':camera.frame,'utc':camera.utc,'sources':sources,'supported_pixels':int(support.sum()),'seed':43,'tile_receipt_sha256':wave['RECEIPT'],'ix_wavelet_sha256':IX_SHA,'rows':results,'limits':'Different acquisition and frame, no refit. Four visually chosen dominant ROIs. Native complete 32 sampled posts, integer strides selected from geometry spacing only; approximate matched spans with 0.75?1.25 gate. No interpolation of missing NASA points. Very small sample counts may be inconclusive. No renderer/material promotion.'}
    (a.out/'receipt.json').write_text(json.dumps(result,indent=2));print(json.dumps(result,indent=2))
    im=rgb.resize((824,600));d=ImageDraw.Draw(im);font=ImageFont.truetype('segoeui.ttf',20)
    for row in results:
        name=row['region'];x0,y0,x1,y1=[v/2 for v in rois[name]];color='orange' if name[0]=='R' else 'cyan';d.rectangle((x0,y0,x1,y1),outline=color,width=3);d.text((x0,y0-25),f'{name}: {row.get("comparable_windows",0)} valid',fill=color,font=font,stroke_width=1,stroke_fill='black')
    im.save(a.out/'fixed-rois.png')
if __name__=='__main__':main()
