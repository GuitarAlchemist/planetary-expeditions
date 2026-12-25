"""Exact NASA source constant materials and optional foil/krinkle normals. Blender CPU only.
Never changes legacy geometry, wheels, painted panels, or glass.
"""
import bpy, hashlib, json, numpy as np, sys, struct
from pathlib import Path
args=sys.argv[sys.argv.index("--")+1:]
assert len(args) in (3,4) and (len(args)==3 or args[3] in ("--expanded","--foil"))
expanded=len(args)==4;foil=expanded and args[3]=="--foil";source, legacy, out=map(Path,args[:3])
blob=source.read_bytes();sha=lambda b:hashlib.sha256(b).hexdigest()
assert sha(blob)=="10db7c03a5e63a5a3b3e7baa6243aa4918ba045fa8ff0a731d0217491adc727f"
length=struct.unpack_from("<I",blob,12)[0];meta=json.loads(blob[20:20+length]);groups=("suspension","turret_obj","rtg","Body_Parts")
IDS=(2,3,9,12,13,17,24,34,38,39,40,43)+( (6,18,30) if expanded else () )+( (33,28,42) if foil else () )
names=[meta['materials'][i]['name'] for i in IDS]; counts=[0]*len(IDS); constants=[]
for i in IDS:
    m=meta['materials'][i];p=m['pbrMetallicRoughness'];assert m.get('alphaMode','OPAQUE')=='OPAQUE' and not m.get('extensions') and not p.get('baseColorTexture') and not p.get('metallicRoughnessTexture')
    if i in (33,28,42):assert foil and m['normalTexture']['scale']==2 and p.get('metallicFactor',1)==(1 if i==33 else 0)
    else:assert not m.get('normalTexture') and p.get('metallicFactor',1)==1
    constants.append((p['baseColorFactor'][:3],p.get('roughnessFactor',1),p.get('metallicFactor',1)))
assert not out.exists();out.mkdir(parents=True)
old=np.fromfile(legacy,dtype='<f4').reshape(-1,9);assert len(old)==131505*3
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.gltf(filepath=str(source));bpy.context.view_layer.update();deps=bpy.context.evaluated_depsgraph_get();offset=0;found=[];streams=[];spans=[];materialOffset=0
for obj in bpy.context.scene.objects:
    if obj.type!='MESH' or obj.name=='Icosphere' or obj.name.startswith('Wheels_objs'):continue
    ev=obj.evaluated_get(deps);mesh=ev.to_mesh()
    try:
        mesh.calc_loop_triangles();count=len(mesh.loop_triangles)
        if obj.name in groups or (expanded and obj.name!='Body' and any(slot.name in names for slot in mesh.materials)):
            found.append(obj.name);ids=np.empty(count*3,np.int32);mesh.loop_triangles.foreach_get('loops',ids)
            vi=np.empty(len(mesh.loops),np.int32);mesh.loops.foreach_get('vertex_index',vi)
            raw=np.empty(len(mesh.vertices)*3,np.float32);mesh.vertices.foreach_get('co',raw);m=np.array(ev.matrix_world,dtype=np.float32)
            points=raw.reshape(-1,3)[vi[ids]]@m[:3,:3].T+m[:3,3]
            norms=np.empty(len(mesh.loops)*3,np.float32);mesh.corner_normals.foreach_get('vector',norms)
            normal=norms.reshape(-1,3)[ids]@np.linalg.inv(m[:3,:3]);normal/=np.maximum(1e-12,np.linalg.norm(normal,axis=1))[:,None]
            mi=np.empty(count,np.int32);mesh.loop_triangles.foreach_get('material_index',mi)
            material=np.array([names.index(slot.name) if slot.name in names else -1 for slot in mesh.materials],np.int32)[mi]
            points=points[:,[0,2,1]]*[1,1,-1];normal=normal[:,[0,2,1]]*[1,1,-1]
            uv=np.zeros((count*3,2),np.float32)
            if foil and np.any(material>=15):
                assert len(mesh.uv_layers)>=1,(obj.name,[x.name for x in mesh.uv_layers])
                print("FOIL UV",obj.name,[x.name for x in mesh.uv_layers])
                rawuv=np.empty(len(mesh.loops)*2,np.float32);mesh.uv_layers[0].data.foreach_get('uv',rawuv)
                chosen=np.repeat(material>=15,3);uv[chosen]=rawuv.reshape(-1,2)[ids[chosen]]
                uv[chosen,1]=1-uv[chosen,1] # original glTF convention
            stream=np.column_stack((points,normal,uv,np.repeat(material,3))).astype('<f4')
            if np.linalg.det(m[:3,:3])<0:stream=stream.reshape(-1,3,9)[:,[0,2,1],:].reshape(-1,9)
            assert np.isfinite(stream).all() and np.array_equal(old[offset:offset+len(stream),:6].view('<u4'),stream[:,:6].view('<u4')),obj.name
            # Compare source primitive counts independent of Blender material ordering.
            node=next(n for n in meta['nodes'] if n.get('name')==obj.name);expected={names.index(meta['materials'][p['material']]['name']):meta['accessors'][p['indices']]['count']//3 for p in meta['meshes'][node['mesh']]['primitives'] if p['material'] in IDS}
            assert {int(i):int((material==i).sum()) for i in set(material) if i>=0}==expected,(obj.name,expected)
            start=0
            while start<count:
                layer=int(material[start]);end=start+1
                while end<count and int(material[end])==layer:end+=1
                if layer>=0:
                    vertices=(end-start)*3;spans.append(dict(firstVertex=offset+start*3,vertices=vertices,materialOffset=materialOffset,layer=layer,group=obj.name));streams.append(stream[start*3:end*3]);materialOffset+=vertices;counts[layer]+=end-start
                start=end
        offset+=count*3
    finally:ev.to_mesh_clear()
assert (set(found)>=set(groups) if expanded else set(found)==set(groups)) and offset==len(old)
geometry=np.concatenate(streams);assert len(geometry)==materialOffset
geo=out/'perseverance-metal.f32';geometry.tofile(geo)
# Constant source values need only a two-pixel array and 1px mip. No fabricated maps.
def srgb(x):return 12.92*x if x<=.0031308 else 1.055*x**(1/2.4)-.055
def pack(x):return max(0,min(255,round(x*255)))
colors=[bytes([*(pack(srgb(x)) for x in c),255]) for c,_,_ in constants]
mr=[bytes([255,pack(r),pack(m),255]) for _,r,m in constants]
normal=[bytes([128,128,255,255])]*len(IDS)
files={}
for key,texels in [('base',colors),('mr',mr)]+([] if foil else [('normal',normal)]):
    path=out/f'perseverance-metal-{key}.rgba';data=b''.join(t*4 for t in texels)+b''.join(texels);path.write_bytes(data);files[path.name]=sha(data)
manifest=dict(size=2,layers=len(IDS),names=names,sourceSha256=sha(blob),legacyBodySha256=sha(legacy.read_bytes()),geometrySha256=sha(geo.read_bytes()),files=files,spans=spans,triangleCounts=counts,sourceMaterials=[dict(id=i,name=n,baseColorFactor=constants[k][0],roughness=constants[k][1],metallic=constants[k][2]) for k,(i,n) in enumerate(zip(IDS,names))],credit='NASA/JPL-Caltech, Perseverance Rover 3D model')
(out/'perseverance-metal-materials.json').write_text(json.dumps(manifest,indent=2),encoding='utf8')
print('PASS source groups',found,'triangles',sum(counts),'counts',counts,'spans',len(spans),'exact legacy vertices',len(geometry))
for s in spans:print(s)
