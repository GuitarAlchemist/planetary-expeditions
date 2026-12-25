"""Actual Blender visual hypothesis for a source-conditioned Lego terrain tile."""
import sys, json
from pathlib import Path
import bpy,numpy as np
from mathutils import Vector

out=Path(sys.argv[sys.argv.index('--')+1]);r=json.loads((out/'receipt.json').read_text())
data=np.load(out/'terrain-tile.npz');v=data['vertices'];inside=data['inside'];known=data['observed']
ny,nx=inside.shape
ids=np.arange(ny*nx).reshape(ny,nx)
cell=inside[:-1,:-1]&inside[:-1,1:]&inside[1:,:-1]&inside[1:,1:]
a,b,c,d=[z[cell] for z in (ids[:-1,:-1],ids[:-1,1:],ids[1:,:-1],ids[1:,1:])]
f=np.concatenate([np.stack([a,b,c],axis=1),np.stack([b,d,c],axis=1)]).astype('i4')
used,idx=np.unique(f,return_inverse=True);f=idx.reshape(-1,3).astype('i4');v=v.reshape(-1,3)[used]
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.samples=32;scene.cycles.use_denoising=True
scene.cycles.device='CPU';scene.render.resolution_x=1280;scene.render.resolution_y=800;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG';scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast'
scene.world.use_nodes=True;bg=scene.world.node_tree.nodes.get('Background');bg.inputs['Color'].default_value=(.42,.48,.55,1);bg.inputs['Strength'].default_value=.18
mesh=bpy.data.meshes.new('Sol3 measured-and-inferred surface');mesh.vertices.add(len(v));mesh.vertices.foreach_set('co',v.ravel());mesh.loops.add(f.size);mesh.loops.foreach_set('vertex_index',f.ravel());mesh.polygons.add(len(f));mesh.polygons.foreach_set('loop_start',np.arange(len(f),dtype='i4')*3);mesh.polygons.foreach_set('use_smooth',np.ones(len(f),bool));mesh.update(calc_edges=True)
obj=bpy.data.objects.new('Sol3 terrain (illustrative, not survey)',mesh);scene.collection.objects.link(obj)
# Store explicit provenance on mesh vertices (true means a native sample populated the bin).
attr=mesh.attributes.new('observed_bin','BOOLEAN','POINT');attr.data.foreach_set('value',known.ravel()[used])
mat=bpy.data.materials.new('Illustrative Mars dust and exposed stone');mat.use_nodes=True
n=mat.node_tree.nodes;l=mat.node_tree.links;bs=n.get('Principled BSDF')
bs.inputs['Metallic'].default_value=0;bs.inputs['Roughness'].default_value=.82
geom=n.new('ShaderNodeNewGeometry');pos=geom.outputs['Position']
def noise(scale,detail=2):
    q=n.new('ShaderNodeTexNoise');q.inputs['Scale'].default_value=scale;q.inputs['Detail'].default_value=detail;l.new(pos,q.inputs['Vector']);return q
def ramp(src,lo,hi,c0,c1):
    q=n.new('ShaderNodeValToRGB');q.color_ramp.elements[0].position=lo;q.color_ramp.elements[0].color=(*c0,1);q.color_ramp.elements[1].position=hi;q.color_ramp.elements[1].color=(*c1,1);l.new(src,q.inputs[0]);return q.outputs['Color']
dust=ramp(noise(30,4).outputs['Fac'],.24,.78,(.105,.063,.035),(.34,.20,.105))
stone=ramp(noise(190,3).outputs['Fac'],.22,.80,(.073,.060,.047),(.24,.19,.14))
sep=n.new('ShaderNodeSeparateXYZ');l.new(pos,sep.inputs[0])
height=n.new('ShaderNodeMapRange');height.clamp=True;height.inputs['From Min'].default_value=.003;height.inputs['From Max'].default_value=.021;l.new(sep.outputs['Z'],height.inputs['Value'])
mix=n.new('ShaderNodeMixRGB');mix.blend_type='MIX';l.new(height.outputs['Result'],mix.inputs[0]);l.new(dust,mix.inputs[1]);l.new(stone,mix.inputs[2]);l.new(mix.outputs[0],bs.inputs['Base Color'])
# Sub-resolution fine grain is illustrative, not measured stereo.
bump=n.new('ShaderNodeBump');bump.inputs['Strength'].default_value=.25;bump.inputs['Distance'].default_value=.00016;l.new(noise(950,2).outputs['Fac'],bump.inputs['Height']);l.new(bump.outputs['Normal'],bs.inputs['Normal'])
mesh.materials.append(mat)
sun=bpy.data.objects.new('Illustrative low Sun',bpy.data.lights.new('Low Sun','SUN'));scene.collection.objects.link(sun);sun.data.energy=2.8;sun.data.angle=.012
toward=Vector((-.86,-.36,.36));sun.rotation_euler=(-toward).to_track_quat('-Z','Y').to_euler()
cam=bpy.data.objects.new('Terrain camera',bpy.data.cameras.new('Terrain camera'));scene.collection.objects.link(cam);scene.camera=cam;cam.data.clip_start=.02;cam.data.clip_end=10;cam.data.lens=46
def shot(name,loc,aim):
    cam.location=loc;cam.rotation_euler=(Vector(aim)-cam.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath=str(out/f'{name}.png');bpy.ops.render.render(write_still=True)
shot('lego-garden-close',(0,-.38,.39),(.01,.10,.005))
shot('lego-garden-overview',(-.08,-.16,.79),(.00,.07,.0))
bpy.ops.wm.save_as_mainfile(filepath=str(out/'lego-garden.blend'))
print('PASS actual Cycles render and editable tile; triangles',len(f))

