"""Bake original Ingenuity vertex/UV/material data without changing its visible pose."""
from pathlib import Path
import json, bpy, numpy as np
folder=Path.cwd()/'assets'
names=json.loads((folder/'ingenuity-materials.json').read_text())['names']
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(folder/'ingenuity.glb'))
bpy.context.view_layer.update()
deps=bpy.context.evaluated_depsgraph_get()
objects=[]; groups={}
for obj in bpy.context.scene.objects:
    if obj.type!='MESH' or obj.name=='Icosphere':continue
    ev=obj.evaluated_get(deps);mesh=ev.to_mesh();mesh.calc_loop_triangles()
    count=len(mesh.loop_triangles)
    if not count:ev.to_mesh_clear();continue
    ids=np.empty(count*3,np.int32);mesh.loop_triangles.foreach_get('loops',ids)
    vi=np.empty(len(mesh.loops),np.int32);mesh.loops.foreach_get('vertex_index',vi)
    raw=np.empty(len(mesh.vertices)*3,np.float32);mesh.vertices.foreach_get('co',raw)
    m=np.array(ev.matrix_world,dtype=np.float32)
    points=raw.reshape(-1,3)[vi[ids]]@m[:3,:3].T+m[:3,3]
    normals=np.empty(len(mesh.loops)*3,np.float32);mesh.corner_normals.foreach_get('vector',normals)
    normal=normals.reshape(-1,3)[ids]@np.linalg.inv(m[:3,:3])
    normal/=np.maximum(1e-12,np.linalg.norm(normal,axis=1))[:,None]
    mi=np.empty(count,np.int32);mesh.loop_triangles.foreach_get('material_index',mi)
    material=np.array([names.index(slot.name) for slot in mesh.materials],dtype=np.float32)[np.repeat(mi,3)]
    uv=np.zeros((count*3,2),np.float32)
    if mesh.uv_layers.active is not None:
        rawuv=np.empty(len(mesh.loops)*2,np.float32);mesh.uv_layers.active.data.foreach_get('uv',rawuv)
        uv=rawuv.reshape(-1,2)[ids]
        uv[:,1]=1-uv[:,1] # Blender v is flipped from glTF's original texture coordinate.
    points=points[:,[0,2,1]]*[1,1,-1]
    normal=normal[:,[0,2,1]]*[1,1,-1]
    stream=np.column_stack((points,normal,uv,material)).astype('<f4')
    if np.linalg.det(m[:3,:3])<0:stream=stream.reshape(-1,3,9)[:,[0,2,1],:].reshape(-1,9)
    group=obj.name if obj.name.startswith(('rotors_','leg_')) else 'body'
    groups.setdefault(group,[]).append(stream)
    ev.to_mesh_clear()
for group, parts in groups.items():
    dst=np.concatenate(parts)
    old=np.fromfile(folder/f'ingenuity-{group}.f32',dtype='<f4').reshape(-1,9)
    assert np.array_equal(old[:,:6],dst[:,:6]) and np.isfinite(dst).all(),group
    assert np.all(dst[:,8].reshape(-1,3)==dst[::3,8,None])
    dst.tofile(folder/f'ingenuity-pbr-{group}.f32')
print('Position and normal match every vertex in the existing Ingenuity mesh.')
