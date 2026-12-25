"""Complete an expanded --foil geometry payload using the pinned GLB normal maps.
The three material layers 15..17 share identical source normal bytes. Original
WebP bytes, glTF UV0 and scale=2; mip vectors are averaged then normalized.
No new textures are invented, and no GPU or download is required.
"""
import hashlib, io, json, struct, sys
from pathlib import Path
import numpy as np
from PIL import Image

source,folder=map(Path,sys.argv[1:])
sha=lambda x:hashlib.sha256(x).hexdigest()
blob=source.read_bytes()
assert sha(blob)=="10db7c03a5e63a5a3b3e7baa6243aa4918ba045fa8ff0a731d0217491adc727f"
length=struct.unpack_from('<I',blob,12)[0];meta=json.loads(blob[20:20+length]);raw=blob[28+length:]
manifest_path=folder/'perseverance-metal-materials.json'
manifest=json.loads(manifest_path.read_text())
assert manifest['sourceSha256']==sha(blob) and manifest['layers']==18 and manifest['names'][15:]==['foil_orange','gray_krinkle','black_krinkle']
output=folder/'perseverance-metal-normal.rgba'
assert not output.exists() and 'perseverance-metal-normal.rgba' not in manifest['files']
normal_sources=[];vectors=[]
for i,name in zip((33,28,42),manifest['names'][15:]):
    material=meta['materials'][i];ref=material['normalTexture'];assert material['name']==name and ref.get('texCoord',0)==0 and ref['scale']==2 and 'extensions' not in ref
    tex=meta['textures'][ref['index']];sampler=meta['samplers'][tex['sampler']]
    assert sampler['magFilter']==9729 and sampler['minFilter']==9987 and sampler.get('wrapS',10497)==sampler.get('wrapT',10497)==10497
    image_id=tex['extensions']['EXT_texture_webp']['source'];info=meta['images'][image_id];view=meta['bufferViews'][info['bufferView']]
    start=view.get('byteOffset',0);encoded=raw[start:start+view['byteLength']]
    pic=Image.open(io.BytesIO(encoded)).convert('RGB');assert info['mimeType']=='image/webp' and pic.size==(512,512)
    v=np.array(pic,dtype=np.float64)/255*2-1;v[:,:,:2]*=ref['scale'];vectors.append(v)
    normal_sources.append(dict(material=i,name=name,texture=ref['index'],image=image_id,imageName=info['name'],sha256=sha(encoded),scale=ref['scale'],texCoord=0))
    print('SOURCE',name,info['name'],sha(encoded))
assert len({s["sha256"] for s in normal_sources})==1 and all(np.array_equal(vectors[0],v) for v in vectors[1:])
a=np.stack(vectors[:1]) # exact shared image, no unnecessary duplicate array layers
with output.open('wb') as f:
    while True:
        norm=np.linalg.norm(a,axis=3,keepdims=True);assert np.isfinite(norm).all() and np.min(norm)>1e-6
        rgb=np.clip(np.rint((.5+.5*a/norm)*255),0,255).astype(np.uint8)
        f.write(np.concatenate((rgb,np.full((*rgb.shape[:3],1),255,np.uint8)),axis=3).tobytes())
        if a.shape[1]==1:break
        layers,t,_,_=a.shape;a=a.reshape(layers,t//2,2,t//2,2,3).mean(axis=(2,4))
manifest['files'][output.name]=sha(output.read_bytes())
manifest['normalSize']=512;manifest['normalLayers']=1;manifest['normalSources']=normal_sources
manifest_path.write_text(json.dumps(manifest,indent=2),encoding='utf8')
print('PASS',output.stat().st_size,manifest['files'][output.name])