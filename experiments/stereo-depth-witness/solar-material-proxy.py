"""Solar cosine from archived SITE normals, apparent radiance/cosine only."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import numpy as np

xyr=runpy.run_path(str(Path(__file__).with_name('compare-jpl-xyr.py')))
rad_api=runpy.run_path(str(Path(__file__).with_name('science-rad-diagnostic.py')))
api, fields, value=xyr['api'],xyr['fields'],xyr['value']
EXPECTED={'rad_label':'53981aec0e2f472cf39b0b71a774c78cd946aa4f92ab14bf7245b03566b7d919',
          'rad_image':'126d0d164f9e5ad7649bda8a6546af68a14cbb01757f974e99171424032d3009',
          'browse':'3d866e15026588834f3646f8de65292ffa6dc5dc1f04064401dd8ea3b955f7cc',
          'uvs_label':'4d64c036353af2bd21af3f7c39805555367c824eae055fd00866532c69bfddb8',
          'uvs_image':'6d623eb7184c4a068f38811c87cd925b1c6a1701925b4be3163a2aac104256ba'}


def site_sun(az_deg, el_deg):
    az,el=np.radians([az_deg,el_deg])
    return np.array([np.cos(el)*np.cos(az),np.cos(el)*np.sin(az),-np.sin(el)])


def derive(vectors, valid, radiance, sun):
    lengths=np.linalg.norm(vectors,axis=2)
    units=valid & (abs(lengths-1)<=1e-3)
    cosine=np.full(valid.shape,np.nan)
    cosine[units]=np.clip((vectors[units]/lengths[units,None])@sun,0,1)
    positive=np.isfinite(radiance).all(axis=2)&(radiance>0).all(axis=2)
    support=units&positive&(cosine>=.3)
    proxy=np.full(radiance.shape,np.nan)
    proxy[support]=radiance[support]/cosine[support,None]
    return cosine,support,proxy,units,positive


def self_test():
    assert np.allclose(site_sun(0,0),[1,0,0]) and np.allclose(site_sun(90,0),[0,1,0]) and np.allclose(site_sun(0,90),[0,0,-1])
    v=np.array([[[0,0,-1],[0,0,1],[1,0,0],[0,0,0],[0,0,-1]]],float)
    valid=np.array([[True,True,True,False,True]])
    r=np.full(v.shape,2.);r[0,4,1]=np.nan
    c,s,p,_,_=derive(v,valid,r,site_sun(0,90))
    assert np.allclose(c[0,:3],[1,0,0]) and s.tolist()==[[True,False,False,False,False]] and np.allclose(p[0,0],2) and np.isnan(p[0,1:]).all()
    print('PASS solar SITE cardinal, zenith, facing/away, zero-normal and missing radiance')


def frame_of(node):
    return [(value(e,'coordinate_space_frame_type'),[(value(i,'index_id'),value(i,'index_value_number')) for i in fields(e,'Coordinate_Space_Index')]) for e in fields(node,'Coordinate_Space_Reference')]


def get_solar(root):
    candidates=[e for e in fields(root,'Derived_Geometry') if fields(e,'solar_azimuth') and frame_of(e)==[('SITE_FRAME',[('SITE','1')])]]
    if len(candidates)!=1:raise ValueError('Expected exact SITE solar angles')
    node=candidates[0]
    if fields(node,'solar_azimuth')[0].attrib.get('unit')!='deg' or fields(node,'solar_elevation')[0].attrib.get('unit')!='deg':raise ValueError('Expected degrees')
    if value(root,'positive_azimuth_direction').lower()!='clockwise' or value(root,'positive_elevation_direction').lower()!='up':raise ValueError('Angle convention mismatch')
    return float(value(node,'solar_azimuth')),float(value(node,'solar_elevation'))


def figure(radiance,cosine,support,proxy,out):
    from PIL import Image,ImageDraw,ImageFont
    if not support.any():return
    yy,xx=np.nonzero(support);pad=32;y0,y1=max(0,yy.min()-pad),min(support.shape[0],yy.max()+pad+1);x0,x1=max(0,xx.min()-pad),min(support.shape[1],xx.max()+pad+1)
    pooled=np.concatenate([radiance[support],proxy[support]])
    lo,hi=np.percentile(pooled,[2,98],axis=0);hi=np.maximum(hi,lo+1e-10)
    def display(data):
        img=np.zeros(radiance.shape,np.uint8);img[support]=(255*np.clip((data[support]-lo)/(hi-lo),0,1)).astype(np.uint8);return img
    raw=display(radiance);norm=display(proxy);factor=np.zeros_like(raw);factor[support]=np.repeat((255*cosine[support,None]).astype(np.uint8),3,axis=1)
    width=620;height=round(width*(y1-y0)/(x1-x0)); image=Image.new('RGB',(3*width+48,height+103),(17,22,28));draw=ImageDraw.Draw(image)
    try:font=ImageFont.truetype('segoeui.ttf',22);small=ImageFont.truetype('segoeui.ttf',17)
    except OSError:font=ImageFont.load_default();small=font
    for i,(name,a) in enumerate(zip(['Calibrated NASA radiance','Solar incidence (cosine)','Radiance / cosine (not albedo)'],[raw,factor,norm])):
        x=12+i*(width+12);draw.text((x,8),name,font=font,fill='white');image.paste(Image.fromarray(a[y0:y1,x0:x1]).resize((width,height),Image.Resampling.NEAREST),(x,37))
    draw.text((12,height+46),'Same raw crop and support; cosine >=0.30. RGB panels share per-band 2-98% scale; black = unavailable.',font=small,fill=(220,225,224))
    draw.text((12,height+73),'Direct-light proxy only: cast shadows, atmosphere, BRDF and actual material remain mixed.',font=small,fill=(220,225,224))
    image.save(out/'solar-proxy-board.png')


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--self-test',action='store_true')
    for name in ('rad-label','rad-image','browse','uvs-label','uvs-image','out'):p.add_argument('--'+name,type=Path)
    a=p.parse_args();self_test()
    if a.self_test:return
    if not all((a.rad_label,a.rad_image,a.browse,a.uvs_label,a.uvs_image,a.out)):p.error('All actual inputs required')
    for key,sha in EXPECTED.items():
        if api['sha'](getattr(a,key))!=sha:raise ValueError('Unbound input '+key)
    for path,md5 in [(a.uvs_label,'30d010c3b24edf0f27805d0b43f5eee4'),(a.uvs_image,'92b33091b95451ced1b42d0fe109c588')]:
        if hashlib.md5(path.read_bytes()).hexdigest()!=md5:raise ValueError('Registry MD5 mismatch')
    sci=api['Camera'](a.rad_label,a.browse);uvs=api['Camera'](a.uvs_label,a.browse)
    derived=fields(uvs.root,'Derived_Product_Parameters')[0]
    sources=[value(e,'lidvid_reference') for e in fields(uvs.root,'Source_Product_Internal')]
    if sci.utc!=uvs.utc or sci.frame!=uvs.frame or any(not np.array_equal(getattr(sci,n),getattr(uvs,n)) for n in 'cahvor') or frame_of(derived)!=[('SITE_FRAME',[('SITE','1')])] or value(derived,'derived_image_type_name')!='UVW_MAP' or value(uvs.root,'geometry_projection_type')!='Raw' or len([s for s in sources if '0667301401_000ecm_n0010052aut_04096_110085j' in s])!=2:
        raise ValueError('Camera / SITE normal provenance mismatch')
    az,el=get_solar(sci.root)
    if (az,el)!=get_solar(uvs.root):raise ValueError('Solar labels differ')
    normals,valid=xyr['decode'](uvs.root,a.uvs_image.read_bytes());rad,info=rad_api['decode'](sci.root,a.rad_image.read_bytes());radiance=rad.transpose(1,2,0)
    if normals.shape!=radiance.shape or normals.shape!=(1200,1648,3):raise ValueError('Raw image grid mismatch')
    sun=site_sun(az,el);cosine,support,proxy,unit,positive=derive(normals,valid,radiance,sun)
    def summary(values):
        if not len(values):return None
        return {'p05':np.percentile(values,5,axis=0).tolist(),'median':np.median(values,axis=0).tolist(),'p95':np.percentile(values,95,axis=0).tolist(),'coefficient_variation':(np.std(values,axis=0)/np.mean(values,axis=0)).tolist()}
    report={'status':'OBSERVED_DIRECT_PROXY' if support.any() else 'NOT_MEASURED_NO_SUPPORT','source_hashes':EXPECTED,
            'solar_az_deg':az,'solar_el_deg':el,'site_sun_vector':sun.tolist(),'site_frame':1,'valid_normals':int(valid.sum()),'unit_normals':int(unit.sum()),
            'positive_radiance_normal_overlap':int((unit&positive).sum()),'joint_cosine_support':int(support.sum()),
            'cosine_quantiles':[float(v) for v in np.percentile(cosine[support],[5,50,95])] if support.any() else None,
            'radiance_summary':summary(radiance[support]),'proxy_summary':summary(proxy[support]),
            'limit':'Same capture. Direct-light-normalized radiance only, not albedo: shadows, atmosphere, BRDF and unknown illumination remain.'}
    if a.out.exists():raise ValueError('output exists')
    a.out.mkdir(parents=True);(a.out/'receipt.json').write_text(json.dumps(report,indent=2));figure(radiance,cosine,support,proxy,a.out);print(json.dumps(report,indent=2))

if __name__=='__main__':main()
