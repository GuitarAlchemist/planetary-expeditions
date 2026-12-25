"""Sol 3 reference-only multiscale geometric residuals on fixed photo regions."""
import argparse
import json
from pathlib import Path
import runpy
import numpy as np

near=runpy.run_path(str(Path(__file__).with_name('sol3-near-reference.py')))
xyr,api=near['xyr'],near['api']
REGIONS={'R1-rock-dominant':[390,120,550,260], 'R2-rock-dominant':[900,720,1050,880],
         'S1-soil-dominant':[780,280,930,430], 'S2-soil-dominant':[1260,140,1410,290]}
SCALES=(5,11,31)


def plane(patch):
    """Orthogonal residual to a local best-fit plane; never inferred albedo/BRDF."""
    coords=patch.reshape(-1,3)
    centered=coords-coords.mean(axis=0)
    _,_,vh=np.linalg.svd(centered,full_matrices=False)
    dist=abs(centered@vh[-1])
    width_x=np.linalg.norm(patch[:,-1]-patch[:,0],axis=1).mean()
    width_y=np.linalg.norm(patch[-1]-patch[0],axis=1).mean()
    return np.array([np.sqrt(np.mean(dist**2)),np.percentile(dist,95),width_x,width_y])


def self_test():
    y,x=np.indices((5,5));flat=np.stack([x*.001,y*.001,(x+2*y)*.001],axis=2)
    clean=plane(flat);assert clean[0]<1e-12 and clean[1]<1e-12
    perturbed=flat.copy();perturbed[2,2,2]+=.001
    assert plane(perturbed)[0]>1e-5
    print('PASS local plane residual: arbitrary planar slope and known geometric outlier')


def summarize(points,support):
    result={}
    for name,(x0,y0,x1,y1) in REGIONS.items():
        rows={n:[] for n in SCALES}; attempted=0
        for cy in range(y0+15,y1-15,12):
            for cx in range(x0+15,x1-15,12):
                attempted+=1
                if not support[cy-15:cy+16,cx-15:cx+16].all():continue
                for size in SCALES:
                    r=size//2;rows[size].append(plane(points[cy-r:cy+r+1,cx-r:cx+r+1]))
        result[name]={'raw_bounds':[x0,y0,x1,y1],'attempted_centers':attempted,'complete_centers':len(rows[31]),
                      'scales':{str(n):{'median':np.median(a,axis=0).tolist(),'p05':np.percentile(a,5,axis=0).tolist(),'p95':np.percentile(a,95,axis=0).tolist()} if len(a) else None for n,a in rows.items()}}
    return result


def board(camera, regions, out):
    from PIL import Image,ImageDraw,ImageFont
    image=Image.fromarray(camera.rgb).resize((824,600),Image.Resampling.LANCZOS);draw=ImageDraw.Draw(image)
    try:font=ImageFont.truetype('segoeui.ttf',18)
    except OSError:font=ImageFont.load_default()
    for key,bounds in REGIONS.items():
        x0,y0,x1,y1=[v/2 for v in bounds];color='#ffc67a' if key[0]=='R' else '#65d6b0';draw.rectangle((x0,y0,x1,y1),outline=color,width=3);draw.text((x0+4,y0+4),key[:2],font=font,fill=color,stroke_width=2,stroke_fill='black')
        rr=regions[key];count=rr['complete_centers'];draw.text((x0,y1+2),f'{count}/{rr["attempted_centers"]}',font=font,fill=color,stroke_width=2,stroke_fill='black')
    image.save(out/'fixed-rois.png')


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--self-test',action='store_true')
    for name in ('rad-label','browse','xyr-label','xyr-image','out'):p.add_argument('--'+name,type=Path)
    a=p.parse_args();self_test()
    if a.self_test:return
    if not all((a.rad_label,a.browse,a.xyr_label,a.xyr_image,a.out)):p.error('All actual inputs required')
    for key,h in near['EXPECTED'].items():
        if api['sha'](getattr(a,key))!=h:raise ValueError('Unbound source '+key)
    camera=api['Camera'](a.rad_label,a.browse);ops=api['Camera'](a.xyr_label,a.browse)
    if camera.frame!=ops.frame or camera.utc!=ops.utc or any(not np.array_equal(getattr(camera,n),getattr(ops,n)) for n in 'cahvor'):raise ValueError('Camera mismatch')
    points,valid=xyr['decode'](ops.root,a.xyr_image.read_bytes());_,support,_=xyr['audit_map'](points,valid,camera,camera.a)
    regions=summarize(points,support);report={'status':'OBSERVED_SCALE_GEOMETRY' if any(r['complete_centers'] for r in regions.values()) else 'NOT_MEASURED_NO_SUPPORT',
             'frozen_input_hashes':near['EXPECTED'],'metric_order':['plane_rms','plane_abs_residual_p95','horizontal_span','vertical_span'],'regions':regions,
             'limit':'Reference-only local XYZ geometric residuals in coordinate units, including stereo uncertainty. Photo-selected rock/soil-dominant rectangles not pure materials; not physical roughness, no candidate scoring.'}
    if a.out.exists():raise ValueError('output exists')
    a.out.mkdir(parents=True);(a.out/'receipt.json').write_text(json.dumps(report,indent=2));board(camera,regions,a.out);print(json.dumps(report,indent=2))
if __name__=='__main__':main()
