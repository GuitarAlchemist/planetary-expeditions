"""Second calibrated NASA ground reference: reuse the fixed XYR audit."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import numpy as np

xyr=runpy.run_path(str(Path(__file__).with_name('compare-jpl-xyr.py')))
api,fields,value=xyr['api'],xyr['fields'],xyr['value']
EXPECTED={
 'rad_label':'080a1f233d3a0d0f4da1872ea9137bb8103870d5c213210798af927e1bed7924',
 'browse':'9bcb6a42eafca3aed51f0bdfafc4dbf1e316776488553796e0070cf42ec7b424',
 'xyr_label':'82ca0800bca774bcf165e4e15ce1aa10a41963b9d0b0ba22a2af1e3c4a122ad9',
 'xyr_image':'9afd46758947046b88314872a9cff94dbdc0f523466ac18441515ad777166312'}


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    for name in ('rad-label','browse','xyr-label','xyr-image','out'):parser.add_argument('--'+name,type=Path,required=True)
    a=parser.parse_args()
    for key,sha in EXPECTED.items():
        if api['sha'](getattr(a,key))!=sha:raise ValueError('Unbound source '+key)
    for path,md5 in [(a.rad_label,'b426f22904fca1e327b33c25b9b4c41a'),(a.xyr_label,'ca0b84b8bb82a53ec64b565607992367'),(a.xyr_image,'6eb78a1bdb3df51eca1dcc70028ab44a')]:
        if hashlib.md5(path.read_bytes()).hexdigest()!=md5:raise ValueError('Registry MD5 mismatch')
    sci=api['Camera'](a.rad_label,a.browse);ops=api['Camera'](a.xyr_label,a.browse)
    dp=fields(ops.root,'Derived_Product_Parameters')[0]
    frame=[(value(e,'coordinate_space_frame_type'),[(value(i,'index_id'),value(i,'index_value_number')) for i in fields(e,'Coordinate_Space_Index')]) for e in fields(dp,'Coordinate_Space_Reference')]
    sources=[value(e,'lidvid_reference') for e in fields(ops.root,'Source_Product_Internal')]
    if sci.utc!=ops.utc or sci.frame!=ops.frame or frame!=sci.frame or any(not np.array_equal(getattr(sci,n),getattr(ops,n)) for n in 'cahvor') or value(dp,'derived_image_type_name')!='XYZ_FILTER_MAP' or value(ops.root,'geometry_projection_type')!='Raw' or len(sources)!=2 or any('0667220316_000ecm_n0010052aut_04096_034085j' not in s for s in sources):
        raise ValueError('Camera/frame/source mismatch')
    points,valid=xyr['decode'](ops.root,a.xyr_image.read_bytes())
    if points.shape!=(1200,1648,3):raise ValueError('Raw grid mismatch')
    summary,support,depth=xyr['audit_map'](points,valid,sci,sci.a)
    if a.out.exists():raise ValueError('output exists')
    a.out.mkdir(parents=True)
    report={'status':'OBSERVED_NEAR_GEOMETRY' if support.any() else 'NOT_MEASURED_NO_SUPPORT','hashes':EXPECTED,'source_lids':sources,'camera_time':sci.utc,'frame':sci.frame,'valid_pixels':int(valid.sum()),'total_pixels':valid.size,'survey':summary,
            'limit':'Optical-axis distance, not rectified depth; no independent metric survey, rock/soil segmentation, inferred grain size, or world registration.'}
    (a.out/'receipt.json').write_text(json.dumps(report,indent=2))
    xyr['draw_board'](sci,valid,support,depth,summary,a.out,'NASA Mastcam-Z Sol 3: near rover','JPL optical-axis distance')
    print(json.dumps(report,indent=2))

if __name__=='__main__':main()
