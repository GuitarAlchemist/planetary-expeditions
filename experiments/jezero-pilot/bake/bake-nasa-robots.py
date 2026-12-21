"""Offline static asset bake for Jezero only, using installed Blender."""
from pathlib import Path
import bpy, numpy as np, json, hashlib, math
from mathutils import Vector

folder=Path.cwd()/'assets'
def sample(img,uv):
    if img.name not in cache:
        w,h=img.size
        pixels=np.empty(w*h*4,np.float32); img.pixels.foreach_get(pixels)
        cache[img.name]=(pixels.reshape(h,w,4),w,h)
    pix,w,h=cache[img.name]
    q=(uv%1.0)*np.array([w,h])-.5
    i=np.floor(q).astype(np.int64); f=(q-i).astype(np.float32)
    return sum(pix[(i[:,1]+dy)%h,(i[:,0]+dx)%w,:3] * ((f[:,0] if dx else 1-f[:,0])*(f[:,1] if dy else 1-f[:,1]))[:,None] for dx,dy in [(0,0),(0,1),(1,0),(1,1)])

def palette(material,uv,n):
    if not material or not material.use_nodes: return np.ones((n,3),np.float32)*.5
    bsdf=next((n for n in material.node_tree.nodes if n.type=='BSDF_PRINCIPLED'),None)
    if bsdf is None: return np.full((n,3),.5,np.float32)
    socket=bsdf.inputs['Base Color']
    factor=np.array(socket.default_value[:3],np.float32)
    if uv is None or not socket.links: return np.broadcast_to(factor,(n,3))
    tex=socket.links[0].from_node
    if tex.type=='TEX_IMAGE' and tex.image and all(tex.image.size):
        return sample(tex.image,uv)
    if tex.type in ('MIX_RGB','MIX'):
        links=[s.links[0].from_node for s in tex.inputs if s.is_linked]
        img=next((l.image for l in links if l.type=='TEX_IMAGE' and l.image and all(l.image.size)),None)
        if img: return sample(img,uv)*factor
    return np.broadcast_to(factor,(n,3))

def export(name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cache.clear()
    bpy.ops.import_scene.gltf(filepath=str(folder/(name+'.glb')))
    bpy.context.view_layer.update()
    deps=bpy.context.evaluated_depsgraph_get()
    groups={}
    for obj in bpy.context.scene.objects:
        if obj.type!='MESH' or obj.name == 'Icosphere': continue  # Blender armature display helper, not the NASA mesh
        ev=obj.evaluated_get(deps); mesh=ev.to_mesh()
        mesh.calc_loop_triangles()
        count=len(mesh.loop_triangles)
        if not count: ev.to_mesh_clear(); continue
        ids=np.empty(count*3,np.int32); mesh.loop_triangles.foreach_get('loops',ids)
        vi=np.empty(len(mesh.loops),np.int32); mesh.loops.foreach_get('vertex_index',vi)
        raw=np.empty(len(mesh.vertices)*3,np.float32); mesh.vertices.foreach_get('co',raw)
        m=np.array(ev.matrix_world,dtype=np.float32)
        points=raw.reshape(-1,3)[vi[ids]]@m[:3,:3].T+m[:3,3]
        norms=np.empty(len(mesh.loops)*3,np.float32); mesh.corner_normals.foreach_get('vector',norms)
        normal=norms.reshape(-1,3)[ids]@np.linalg.inv(m[:3,:3])
        normal/=np.maximum(1e-12,np.linalg.norm(normal,axis=1))[:,None]
        mi=np.empty(count,np.int32); mesh.loop_triangles.foreach_get('material_index',mi)
        mi=np.repeat(mi,3)
        uv=None
        if mesh.uv_layers.active:
            rawuv=np.empty(len(mesh.loops)*2,np.float32); mesh.uv_layers.active.data.foreach_get('uv',rawuv)
            uv=rawuv.reshape(-1,2)[ids]
        color=np.empty((count*3,3),np.float32)
        for index in np.unique(mi):
            sel=mi==index; mat=mesh.materials[index] if index<len(mesh.materials) else None
            color[sel]=palette(mat,uv[sel] if uv is not None else None,int(sel.sum()))
        # Blender (Z up) -> renderer (Y up); a proper rotation, not a mirror.
        points=points[:,[0,2,1]]*[1,1,-1]; normal=normal[:,[0,2,1]]*[1,1,-1]
        # Invert triangle order only if the object transform mirrored it.
        data=np.column_stack((points,normal,np.clip(color,.018,1))).astype('<f4')
        if np.linalg.det(m[:3,:3])<0: data=data.reshape(-1,3,9)[:,[0,2,1],:].reshape(-1,9)
        if name=='perseverance': print('ROVER_PART',obj.name, len(data)//3, data[:,:3].min(0), data[:,:3].max(0))
        group='body'
        if name=='ingenuity' and obj.name.startswith('rotors_'): group=obj.name
        if name=='perseverance' and obj.name.startswith('Wheels_objs'): group='wheels'
        if name=='ingenuity' and obj.name.startswith('leg_'): group=obj.name
        groups.setdefault(group,[]).append(data)
        ev.to_mesh_clear()
    out={}
    for tag, chunks in groups.items():
        v=np.concatenate(chunks); assert len(v)%3==0 and np.isfinite(v).all()
        key=f'{name}-{tag}.f32'; v.tofile(folder/key)
        out[tag]={'file':key,'triangles':len(v)//3,'min':v[:,:3].min(0).tolist(),'max':v[:,:3].max(0).tolist()}
    return out

cache={}
manifest={n:export(n) for n in ('perseverance','ingenuity')}
(folder/'baked-robots.json').write_text(json.dumps(manifest,indent=2),encoding='utf8')
print(json.dumps(manifest,indent=2))
