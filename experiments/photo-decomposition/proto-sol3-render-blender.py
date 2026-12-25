"""Blender proof of measured native-sample geometry under two illustrative lights."""
import sys,json
from pathlib import Path
import bpy,numpy as np
from mathutils import Vector

out=Path(sys.argv[sys.argv.index('--')+1])
rec=json.loads((out/'receipt.json').read_text())
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
scene=bpy.context.scene
scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=12
scene.cycles.use_denoising=True
scene.render.resolution_x=824;scene.render.resolution_y=600;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG'
scene.world.color=(.12,.12,.12)
scene.view_settings.view_transform='AgX'
camera=bpy.data.objects.new('Approximate calibrated camera',bpy.data.cameras.new('Mastcam-Z preview'))
scene.collection.objects.link(camera);scene.camera=camera
p=rec['camera'];camera.data.sensor_fit='HORIZONTAL';camera.data.sensor_width=36
camera.data.lens=p['fx']/p['width']*36
camera.data.shift_x=(p['width']*.5-p['cx'])/p['width']
camera.data.shift_y=(p['cy']-p['height']*.5)/p['width']
camera.data.clip_start=.05;camera.data.clip_end=20
scene.render.pixel_aspect_x=1;scene.render.pixel_aspect_y=p['fx']/p['fy']
mat=bpy.data.materials.new('Neutral clay - NOT NASA albedo');mat.diffuse_color=(.43,.36,.29,1);mat.use_nodes=True
bsdf=mat.node_tree.nodes.get('Principled BSDF');bsdf.inputs['Base Color'].default_value=(.43,.36,.29,1);bsdf.inputs['Roughness'].default_value=.85
sun=bpy.data.objects.new('Illustrative Sun',bpy.data.lights.new('Illustrative Sun','SUN'))
scene.collection.objects.link(sun);sun.data.energy=2.4;sun.data.angle=.035
def point_sun(toward):
    sun.rotation_euler=(-Vector(toward)).to_track_quat('-Z','Y').to_euler()
def add_mesh(step):
    z=np.load(out/f'mesh-{step}.npz')
    v,f=z['vertices'],z['faces']
    mesh=bpy.data.meshes.new(f'Measured native grid step {step}')
    mesh.vertices.add(len(v));mesh.vertices.foreach_set('co',v.ravel())
    mesh.loops.add(f.size);mesh.loops.foreach_set('vertex_index',f.ravel())
    mesh.polygons.add(len(f));mesh.polygons.foreach_set('loop_start',np.arange(len(f),dtype=np.int32)*3)
    mesh.polygons.foreach_set('use_smooth',np.ones(len(f),dtype=bool))
    mesh.update(calc_edges=True)
    obj=bpy.data.objects.new(f'XYR measured step {step}',mesh);scene.collection.objects.link(obj);obj.data.materials.append(mat)
    return obj
def render(name):
    scene.render.filepath=str(out/f'{name}.png');bpy.ops.render.render(write_still=True)
coarse=add_mesh(8);dense=add_mesh(2);dense.hide_render=True
point_sun((-0.65,.45,.55));render('coarse-neutral')
coarse.hide_render=True;dense.hide_render=False;render('dense-neutral')
# Novel view deliberately not claimed to reconstruct occluded surfaces.
camera.location=(.11,0,.04);camera.rotation_euler=(Vector(rec['center'])-camera.location).to_track_quat('-Z','Y').to_euler()
point_sun((.65,.42,.55));render('dense-novel-relit')
bpy.ops.wm.save_as_mainfile(filepath=str(out/'measured-surface.blend'))
print('PASS Blender renders and editable mesh saved')

