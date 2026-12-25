"""Blender background evaluated mesh: preserve the exact existing wheel stream
positions/normals/order, changing only the three RGB words to UV0 + material.
Run only on a pinned original GLB and an already generated local material folder.
"""
import bpy
import hashlib
import json
import numpy as np
import sys
from pathlib import Path

source, legacy, out = map(Path, sys.argv[sys.argv.index("--")+1:])
source_sha = "10db7c03a5e63a5a3b3e7baa6243aa4918ba045fa8ff0a731d0217491adc727f"
assert hashlib.sha256(source.read_bytes()).hexdigest() == source_sha
manifest_path = out/"perseverance-wheel-materials.json"
manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
assert manifest["sourceSha256"] == source_sha
names = manifest["names"]

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=str(source))
bpy.context.view_layer.update()
deps = bpy.context.evaluated_depsgraph_get()
groups = [obj for obj in bpy.context.scene.objects if obj.type=="MESH" and obj.name.startswith("Wheels_objs")]
assert len(groups)==1
obj=groups[0]
ev=obj.evaluated_get(deps)
mesh=ev.to_mesh()
try:
    mesh.calc_loop_triangles()
    count=len(mesh.loop_triangles)
    assert count==68016
    ids=np.empty(count*3,np.int32)
    mesh.loop_triangles.foreach_get("loops",ids)
    vi=np.empty(len(mesh.loops),np.int32)
    mesh.loops.foreach_get("vertex_index",vi)
    raw=np.empty(len(mesh.vertices)*3,np.float32)
    mesh.vertices.foreach_get("co",raw)
    m=np.array(ev.matrix_world,dtype=np.float32)
    points=raw.reshape(-1,3)[vi[ids]]@m[:3,:3].T+m[:3,3]
    normals=np.empty(len(mesh.loops)*3,np.float32)
    mesh.corner_normals.foreach_get("vector",normals)
    normal=normals.reshape(-1,3)[ids]@np.linalg.inv(m[:3,:3])
    normal/=np.maximum(1e-12,np.linalg.norm(normal,axis=1))[:,None]
    mi=np.empty(count,np.int32)
    mesh.loop_triangles.foreach_get("material_index",mi)
    material=np.array([names.index(slot.name) for slot in mesh.materials],dtype=np.float32)[np.repeat(mi,3)]
    assert len(mesh.uv_layers)==1 and mesh.uv_layers.active is not None
    rawuv=np.empty(len(mesh.loops)*2,np.float32)
    mesh.uv_layers.active.data.foreach_get("uv",rawuv)
    uv=rawuv.reshape(-1,2)[ids]
    uv[:,1]=1-uv[:,1] # Blender v is flipped from the original glTF UV
    points=points[:,[0,2,1]]*[1,1,-1]
    normal=normal[:,[0,2,1]]*[1,1,-1]
    stream=np.column_stack((points,normal,uv,material)).astype("<f4")
    if np.linalg.det(m[:3,:3])<0:stream=stream.reshape(-1,3,9)[:,[0,2,1],:].reshape(-1,9)
    old=np.fromfile(legacy,dtype="<f4").reshape(-1,9)
    assert old.shape==stream.shape and np.array_equal(old[:,:6].view("<u4"),stream[:,:6].view("<u4")),"old positions/normals/order diverged"
    assert np.isfinite(stream).all()
    assert np.all(stream[:,8].reshape(-1,3)==stream[::3,8,None])
    counts=np.bincount(stream[::3,8].astype(np.int64),minlength=3).tolist()
    assert counts==[23616,43200,1200],counts
    target=out/"perseverance-pbr-wheels.f32"
    assert not target.exists()
    stream.tofile(target)
    manifest["legacyWheelSha256"]=hashlib.sha256(legacy.read_bytes()).hexdigest()
    manifest["geometrySha256"]=hashlib.sha256(target.read_bytes()).hexdigest()
    manifest["vertices"]=int(len(stream))
    manifest["triangleCounts"]=counts
    manifest_path.write_text(json.dumps(manifest,indent=2),encoding="utf-8")
    print(f"PASS {len(stream)} vertices, bit exact positions/normals/order, material triangles {counts}")
finally:
    ev.to_mesh_clear()
