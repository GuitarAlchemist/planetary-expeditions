"""NASA normal-map reference: compare local XYZ tangents, never infer material."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import numpy as np

xyr = runpy.run_path(str(Path(__file__).with_name('compare-jpl-xyr.py')))
api, decode, fields, value = (xyr[key] for key in ('api','decode','fields','value'))
EXPECTED = {
    'label': 'a13dd711a9d4cbeff01e03d362f3ffae2c9945fbb0176819d071caa9af6f5e9f',
    'image': 'f33903b5ba66b8479b51bf05c1b26eea9a60fcac506b71fed335efbcfe7f4603',
}


def compare(points, support, vectors, valid, center):
    """Centered geometric tangents, oriented toward the camera; no normal flipping on reference."""
    lengths = np.linalg.norm(vectors[valid], axis=1)
    unit = np.zeros(valid.shape,bool)
    unit[valid] = abs(lengths-1) <= 1e-3
    mask = support[1:-1,1:-1] & support[:-2,1:-1] & support[2:,1:-1] & support[1:-1,:-2] & support[1:-1,2:]
    mask &= unit[1:-1,1:-1]
    y,x = np.nonzero(mask); y+=1; x+=1
    dx = points[y,x+1] - points[y,x-1]
    dy = points[y+1,x] - points[y-1,x]
    cross = np.cross(dx,dy)
    length = np.linalg.norm(cross,axis=1)
    good = np.isfinite(length) & (length>1e-12)
    own = cross[good] / length[good,None]
    y,x = y[good],x[good]
    towards = center-points[y,x]
    own = np.where((np.sum(own*towards,axis=1)<0)[:,None],-own,own)
    published = vectors[y,x]/np.linalg.norm(vectors[y,x],axis=1)[:,None]
    angles = np.degrees(np.arccos(np.clip(np.sum(own*published,axis=1),-1,1)))
    def quantiles(a):
        return {str(k):float(np.percentile(a,k)) for k in (0,5,50,95,100)} if len(a) else None
    stats = {'valid_uvw':int(valid.sum()),'unit_uvw':int(unit.sum()),'normal_length_error_quantiles':quantiles(abs(lengths-1)),
             'joint_xyz_uvw_unit':int((support & unit).sum()),'four_neighbor_candidates':int(mask.sum()),
             'central_tangent_count':len(angles),'degenerate_count':int((~good).sum()),'angle_deg_quantiles':quantiles(angles),
             'fraction_within_5_deg':float((angles<=5).mean()) if len(angles) else None,
             'fraction_within_15_deg':float((angles<=15).mean()) if len(angles) else None}
    return stats, unit


def self_test():
    y,x=np.indices((5,5));points=np.stack([x,y,np.full_like(x,2)],axis=2).astype(float)
    support=np.ones((5,5),bool); normals=np.zeros_like(points);normals[:,:,2]=-1
    valid=support.copy()
    stats,_=compare(points,support,normals,valid,np.zeros(3))
    assert stats['central_tangent_count']==9 and stats['fraction_within_5_deg']==1
    normals[:,:,2]=1
    stats,_=compare(points,support,normals,valid,np.zeros(3))
    assert stats['angle_deg_quantiles']['50']==180 and stats['fraction_within_15_deg']==0
    normals[:,:,2]=-1; support[2,2]=False; normals[1,1,2]=-2
    stats,_=compare(points,support,normals,valid,np.zeros(3))
    assert stats['unit_uvw']==24 and stats['central_tangent_count']==3
    print('PASS UVW planar orientation, reversed normals, missing neighbor and nonunit exclusion')


def board(camera, normals, unit, out):
    from PIL import Image,ImageDraw,ImageFont
    # Only the published normal geometry; the two light directions are
    # explicitly illustrative, not inferred solar ephemeris or material.
    axes=[np.array([.6,-.3,-.74]),np.array([-.6,-.3,-.74])]
    valid_normals=normals[unit]/np.linalg.norm(normals[unit],axis=1)[:,None]
    data=[camera.rgb]
    normal_rgb=np.zeros_like(camera.rgb);normal_rgb[unit]=((valid_normals+1)*127.5).astype(np.uint8);data.append(normal_rgb)
    for axis in axes:
        shade=np.zeros_like(camera.rgb)
        intensity=(12+243*np.maximum(0,valid_normals @ api['norm'](axis))).astype(np.uint8)
        shade[unit]=np.repeat(intensity[:,None],3,axis=1);data.append(shade)
    if unit.any():
        ys,xs=np.nonzero(unit); margin=32
        x0,x1=max(0,int(xs.min())-margin),min(unit.shape[1],int(xs.max())+margin+1)
        y0,y1=max(0,int(ys.min())-margin),min(unit.shape[0],int(ys.max())+margin+1)
    else:
        x0,y0,x1,y1=0,0,unit.shape[1],unit.shape[0]
    # All four panes use exactly the same bounding crop, no resynthesis.
    data=[array[y0:y1,x0:x1] for array in data]
    w=770;h=max(1,round(w*(y1-y0)/(x1-x0)))
    canvas=Image.new('RGB',(w*2+36,h*2+118),(17,22,28)); draw=ImageDraw.Draw(canvas)
    try: font=ImageFont.truetype('segoeui.ttf',22); small=ImageFont.truetype('segoeui.ttf',17)
    except OSError: font=ImageFont.load_default();small=font
    labels=['NASA Mastcam-Z photograph','JPL normal vectors (RGB axes)','Geometry only: illustrative light A','Geometry only: illustrative light B']
    for i,array in enumerate(data):
        px=12+(i%2)*(w+12);py=12+(i//2)*(h+37)
        draw.text((px,py),labels[i],font=font,fill='white')
        canvas.paste(Image.fromarray(array).resize((w,h),Image.Resampling.NEAREST),(px,py+29))
    draw.text((12,2*h+87),f'Same raw crop ({x0},{y0})-({x1},{y1}). Black = missing normal. No material, texture or actual solar illumination.',font=small,fill=(220,225,224))
    canvas.save(out/'normal-board.png')


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--self-test',action='store_true')
    for name in ('left-label','left-browse','xyr-label','xyr-image','uvw-label','uvw-image','out'):
        p.add_argument('--'+name,type=Path)
    a=p.parse_args();self_test()
    if a.self_test:return
    if not all((a.left_label,a.left_browse,a.xyr_label,a.xyr_image,a.uvw_label,a.uvw_image,a.out)):
        p.error('All actual input paths required')
    for path,expected in ((a.xyr_label,xyr['EXPECTED']['label']),(a.xyr_image,xyr['EXPECTED']['image']),(a.uvw_label,EXPECTED['label']),(a.uvw_image,EXPECTED['image'])):
        if api['sha'](path)!=expected:raise ValueError('Unbound source: '+str(path))
    for path,md5 in [(a.uvw_label,'eaea3ceb3f500ed583a77ca6fe829c18'),(a.uvw_image,'c6a5b44aa5d6aa44406928fa937a99b9')]:
        if hashlib.md5(path.read_bytes()).hexdigest()!=md5:raise ValueError('Registry MD5 mismatch')
    science=api['Camera'](a.left_label,a.left_browse)
    if science.label_sha!='53981aec0e2f472cf39b0b71a774c78cd946aa4f92ab14bf7245b03566b7d919' or science.image_sha!='3d866e15026588834f3646f8de65292ffa6dc5dc1f04064401dd8ea3b955f7cc':
        raise ValueError('Unbound science camera')
    src,normal=[api['Camera'](path,a.left_browse) for path in (a.xyr_label,a.uvw_label)]
    for cam,expected in ((src,'XYZ_FILTER_MAP'),(normal,'UVW_MAP')):
        dp=fields(cam.root,'Derived_Product_Parameters')[0]
        frame=[(value(e,'coordinate_space_frame_type'),[(value(i,'index_id'),value(i,'index_value_number')) for i in fields(e,'Coordinate_Space_Index')]) for e in fields(dp,'Coordinate_Space_Reference')]
        sources=[value(e,'lidvid_reference') for e in fields(cam.root,'Source_Product_Internal')]
        pair=[s for s in sources if '0667301401_000ecm_n0010052aut_04096_110085j' in s]
        if science.utc!=cam.utc or science.frame!=cam.frame or frame!=science.frame or any(not np.array_equal(getattr(science,n),getattr(cam,n)) for n in 'cahvor') or value(dp,'derived_image_type_name')!=expected or value(cam.root,'geometry_projection_type')!='Raw' or len(pair)!=2:
            raise ValueError('Frame/camera/source mismatch')
    points,valid_xyz=decode(src.root,a.xyr_image.read_bytes());vectors,valid_uvw=decode(normal.root,a.uvw_image.read_bytes())
    if points.shape!=(1200,1648,3) or vectors.shape!=points.shape:raise ValueError('Raw grid mismatch')
    # Positive projection uses the science optical axis; the angular witness
    # only depends on local XYZ tangents, not the rectified depth convention.
    _,support,_=xyr['audit_map'](points,valid_xyz,science,science.a)
    stats,unit=compare(points,support,vectors,valid_uvw,science.c)
    report={'status':'OBSERVED_GEOMETRY_NORMALS' if stats['central_tangent_count'] else 'NOT_MEASURED_NO_SUPPORT',
            'stats':stats,'normal_hashes':EXPECTED,'xy_hashes':{key:xyr['EXPECTED'][key] for key in ('label','image')},'frame':science.frame,'normal_source_lids':[value(e,'lidvid_reference') for e in fields(normal.root,'Source_Product_Internal')],
            'limit':'JPL normals derived from XYZ site product, same acquisitions; local tangents from XYR rover product. No independent ground truth, material, or real solar model.'}
    if a.out.exists():raise ValueError('output exists')
    a.out.mkdir(parents=True);(a.out/'receipt.json').write_text(json.dumps(report,indent=2));board(science,vectors,unit,a.out);print(json.dumps(report,indent=2))

if __name__=='__main__':main()
