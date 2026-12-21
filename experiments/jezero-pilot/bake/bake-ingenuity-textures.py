"""Offline ingest of the original NASA glTF textures for the Vulkan material pilot."""
from pathlib import Path
import io, json, struct
import numpy as np
from PIL import Image

root=Path('assets')
data=(root/'ingenuity.glb').read_bytes()
magic,v,total,length,kind=struct.unpack_from('<4s4I',data)
assert magic==b'glTF' and v==2 and total==len(data) and kind==0x4e4f534a
meta=json.loads(data[20:20+length]); raw=data[28+length:]
materials=meta['materials']
size=512
def linear(s):return np.where(s<=.04045,s/12.92,((s+.055)/1.055)**2.4)
def srgb(l):return np.where(l<=.0031308,l*12.92,1.055*np.maximum(l,0)**(1/2.4)-.055)
def pack(x):return np.clip(np.rint(x*255),0,255).astype(np.uint8)
def image(ref,default,purpose):
    if ref is None:return np.broadcast_to(np.array(default,np.float32),(size,size,3)).copy()
    assert ref.get('texCoord',0)==0 and 'extensions' not in ref, 'Unhandled texture coordinate binding'
    tex=meta['textures'][ref['index']]
    source=tex.get('extensions',{}).get('EXT_texture_webp',{}).get('source',tex['source'])
    view=meta['bufferViews'][meta['images'][source]['bufferView']]
    off=view.get('byteOffset',0)
    img=Image.open(io.BytesIO(raw[off:off+view['byteLength']])).convert('RGB')
    x=np.asarray(img,dtype=np.float32)/255
    if purpose=='base':x=linear(x)
    return np.stack([np.asarray(Image.fromarray(x[:,:,i]).resize((size,size),Image.Resampling.BOX)) for i in range(3)],axis=2)

layers=[[],[],[]]
for m in materials:
    p=m.get('pbrMetallicRoughness',{})
    base=image(p.get('baseColorTexture'),[1,1,1],'base')*np.array(p.get('baseColorFactor',[1,1,1,1])[:3])
    mr=image(p.get('metallicRoughnessTexture'),[1,1,1],'data')
    mr[:,:,0]=1
    mr[:,:,1]*=p.get('roughnessFactor',1.0);mr[:,:,2]*=p.get('metallicFactor',1.0)
    normal_ref=m.get('normalTexture')
    norm=np.zeros((size,size,3),np.float32);norm[:,:,2]=1
    if normal_ref:
        norm=image(normal_ref,[.5,.5,1],'data')*2-1
        norm[:,:,:2]*=normal_ref.get('scale',1)
    for col,value in zip(layers,[base,mr,norm]):col.append(value)

# Last layer is a constant numerical GPU witness, not a model material.
for col,value in zip(layers,[linear(np.array([128,128,128])/255),[1,64/255,192/255],[0,0,1]]):
    col.append(np.broadcast_to(value,(size,size,3)).copy())

def mips(name,col):
    a=np.stack(col)
    with (root/f'ingenuity-{name}.rgba').open('wb') as f:
        while True:
            if name=='base':rgb=pack(srgb(a))
            elif name=='normal':
                norms=np.linalg.norm(a,axis=3,keepdims=True)
                rgb=pack(.5+.5*a/np.maximum(norms,1e-7))
            else:rgb=pack(a)
            alpha=np.full((*rgb.shape[:3],1),255,np.uint8)
            f.write(np.concatenate((rgb,alpha),axis=3).tobytes())
            if a.shape[1]==1:break
            n,t,_,_=a.shape
            a=a.reshape(n,t//2,2,t//2,2,3).mean(axis=(2,4))

for name,col in zip(('base','mr','normal'),layers):mips(name,col)
(root/'ingenuity-materials.json').write_text(json.dumps({'size':size,'layers':len(materials)+1,'names':[m['name'] for m in materials]+['test swatch']},indent=2))
print('Precomputed',len(materials),'NASA materials and 1 number witness; three 512px arrays with linear-filterable mips.')
