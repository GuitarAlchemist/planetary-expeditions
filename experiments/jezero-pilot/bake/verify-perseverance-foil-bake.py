"""Independent CPU check of the source normal mip atlas and previous layer preservation.
Usage: verify-perseverance-foil-bake.py <source GLB> <15-layer payload> <18-layer payload>.
"""
import hashlib, io, json, math, struct, sys
from pathlib import Path
import numpy as np
from PIL import Image

source,previous,candidate=map(Path,sys.argv[1:]);sha=lambda b:hashlib.sha256(b).hexdigest()
blob=source.read_bytes();assert sha(blob)=="10db7c03a5e63a5a3b3e7baa6243aa4918ba045fa8ff0a731d0217491adc727f"
n=struct.unpack_from('<I',blob,12)[0];meta=json.loads(blob[20:20+n]);raw=blob[28+n:]
old=json.loads((previous/'perseverance-metal-materials.json').read_text());new=json.loads((candidate/'perseverance-metal-materials.json').read_text())
assert old['layers']==15 and new['layers']==18 and new['names'][:15]==old['names'] and new['triangleCounts'][:15]==old['triangleCounts']
assert new['triangleCounts'][15:]==[141,1464,690] and new['normalSize']==512 and new['normalLayers']==1
old_geo=np.fromfile(previous/'perseverance-metal.f32',dtype='<u4').reshape(-1,9)
new_geo=np.fromfile(candidate/'perseverance-metal.f32',dtype='<u4').reshape(-1,9)
old_by_span={(x['firstVertex'],x['vertices'],x['layer'],x['group']):x for x in old['spans']}
for span in new['spans']:
    if span['layer']>=15:continue
    first,count=span['materialOffset'],span['vertices'];key=(span['firstVertex'],count,span['layer'],span['group']);p=old_by_span.pop(key)['materialOffset']
    assert np.array_equal(old_geo[p:p+count],new_geo[first:first+count]),key
assert not old_by_span
for suffix in ('base','mr'):
    a=(previous/f'perseverance-metal-{suffix}.rgba').read_bytes();b=(candidate/f'perseverance-metal-{suffix}.rgba').read_bytes()
    assert a==b[:15*16]+b[18*16:18*16+15*4],suffix
print('PASS all 258546 previous vertices, all nine words, and previous constant texels unchanged')
# Decode the exact source image directly, then use a box over original bytes for every sampled mip.
ref=meta['materials'][33]['normalTexture'];tex=meta['textures'][ref['index']];image=meta['images'][tex['extensions']['EXT_texture_webp']['source']];view=meta['bufferViews'][image['bufferView']];offset=view.get('byteOffset',0)
encoded=raw[offset:offset+view['byteLength']];assert sha(encoded)=="74ea208d3d49600e918776910e0688dd6530bcb8a2b1fbeb0397e25fbafe54a5"
pic=np.asarray(Image.open(io.BytesIO(encoded)).convert('RGB'),dtype=np.uint8);assert pic.shape==(512,512,3)
packed=(candidate/'perseverance-metal-normal.rgba').read_bytes();assert len(packed)==1398100
cursor=0;visited=0;unscaled_rejected=0
for mip in range(10):
    side=512>>mip;step=1<<mip
    for y,x in {(0,0),(side-1,side-1),(side//2,side//3),(side//3,side//2),(side-1,0)}:
        means=pic[y*step:(y+1)*step,x*step:(x+1)*step].mean(axis=(0,1));v=[(float(v)/255*2-1)*s for v,s in zip(means,(2,2,1))];length=math.sqrt(sum(z*z for z in v))
        expected=bytes(round((.5+.5*z/length)*255) for z in v)+b'\xff';i=cursor+(y*side+x)*4
        assert packed[i:i+4]==expected,(mip,x,y,expected,packed[i:i+4]);visited+=1
        plain=[v[0]/2,v[1]/2,v[2]];length=math.sqrt(sum(z*z for z in plain));wrong=bytes(round((.5+.5*z/length)*255) for z in plain)+b'\xff'
        unscaled_rejected+=wrong!=expected
    cursor+=side*side*4
assert cursor==len(packed) and unscaled_rejected>20
print(f'PASS all ten mips; {visited} independent source samples, unscaled normal mutant differs at {unscaled_rejected}')
base=np.frombuffer(packed,dtype=np.uint8,count=512*512*4).reshape(-1,4)[:,:3]/255*2-1
angle=np.degrees(np.arctan2(np.linalg.norm(base[:,:2],axis=1),base[:,2]));print('Source normal tilt quantiles degrees:',np.percentile(angle,[5,50,95]).round(2).tolist())