"""Offline Blender evaluated Body object. Match its exact contiguous old
rover-body span; all other objects and the wheel stream remain untouched."""
import bpy, hashlib, json, numpy as np, sys
from pathlib import Path

source,legacy,out=map(Path,sys.argv[sys.argv.index("--")+1:])
manifest_path=out/"perseverance-body-materials.json"
manifest=json.loads(manifest_path.read_text(encoding="utf-8"))
assert hashlib.sha256(source.read_bytes()).hexdigest()==manifest["sourceSha256"]=="10db7c03a5e63a5a3b3e7baa6243aa4918ba045fa8ff0a731d0217491adc727f"
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.gltf(filepath=str(source));bpy.context.view_layer.update()
deps=bpy.context.evaluated_depsgraph_get();offset=0;found=[]
for obj in bpy.context.scene.objects:
    if obj.type!="MESH" or obj.name=="Icosphere" or obj.name.startswith("Wheels_objs"):continue
    ev=obj.evaluated_get(deps);mesh=ev.to_mesh()
    try:
        mesh.calc_loop_triangles();count=len(mesh.loop_triangles)
        if obj.name=="Body":
            assert count==2785
            ids=np.empty(count*3,np.int32);mesh.loop_triangles.foreach_get("loops",ids)
            vi=np.empty(len(mesh.loops),np.int32);mesh.loops.foreach_get("vertex_index",vi)
            raw=np.empty(len(mesh.vertices)*3,np.float32);mesh.vertices.foreach_get("co",raw)
            m=np.array(ev.matrix_world,dtype=np.float32)
            points=raw.reshape(-1,3)[vi[ids]]@m[:3,:3].T+m[:3,3]
            norms=np.empty(len(mesh.loops)*3,np.float32);mesh.corner_normals.foreach_get("vector",norms)
            normal=norms.reshape(-1,3)[ids]@np.linalg.inv(m[:3,:3]);normal/=np.maximum(1e-12,np.linalg.norm(normal,axis=1))[:,None]
            mi=np.empty(count,np.int32);mesh.loop_triangles.foreach_get("material_index",mi)
            material=np.array([manifest["names"].index(slot.name) for slot in mesh.materials],dtype=np.float32)[np.repeat(mi,3)]
            assert len(mesh.uv_layers)==1 and mesh.uv_layers.active is not None
            rawuv=np.empty(len(mesh.loops)*2,np.float32);mesh.uv_layers.active.data.foreach_get("uv",rawuv)
            uv=rawuv.reshape(-1,2)[ids];uv[:,1]=1-uv[:,1]
            points=points[:,[0,2,1]]*[1,1,-1];normal=normal[:,[0,2,1]]*[1,1,-1]
            stream=np.column_stack((points,normal,uv,material)).astype("<f4")
            if np.linalg.det(m[:3,:3])<0:stream=stream.reshape(-1,3,9)[:,[0,2,1],:].reshape(-1,9)
            found.append((offset,stream))
        offset+=count*3
    finally:ev.to_mesh_clear()
assert len(found)==1
start,stream=found[0]
old=np.fromfile(legacy,dtype="<f4").reshape(-1,9)
assert len(old)==offset==131505*3 and len(stream)==8355
assert np.isfinite(stream).all() and np.array_equal(old[start:start+len(stream),:6].view("<u4"),stream[:,:6].view("<u4"))
assert np.all(stream[:,8].reshape(-1,3)==stream[::3,8,None])
assert np.bincount(stream[::3,8].astype(np.int64),minlength=6).tolist()==manifest["triangleCounts"]
target=out/"perseverance-pbr-body.f32";assert not target.exists();stream.tofile(target)
manifest["legacyBodySha256"]=hashlib.sha256(legacy.read_bytes()).hexdigest();manifest["geometrySha256"]=hashlib.sha256(target.read_bytes()).hexdigest()
manifest["firstVertex"]=start;manifest["vertices"]=len(stream)
manifest_path.write_text(json.dumps(manifest,indent=2),encoding="utf-8")
print(f"PASS exact original Body span: firstVertex={start}, vertices={len(stream)}, totalBody={offset}")
