"""Lighting-only pass on the prior terrain, no geometry/material changes."""
import bpy,sys
from pathlib import Path
from mathutils import Vector
out=Path(sys.argv[sys.argv.index('--')+1]);s=bpy.context.scene
s.view_settings.look='AgX - Medium Low Contrast';s.view_settings.exposure=.65
s.world.node_tree.nodes.get('Background').inputs['Strength'].default_value=.58
sun=bpy.data.objects['Illustrative low Sun'];sun.data.energy=3.2
sun.rotation_euler=(-Vector((-.74,.22,.64))).to_track_quat('-Z','Y').to_euler()
s.cycles.samples=48
s.render.filepath=str(out/'lego-garden-balanced.png');bpy.ops.render.render(write_still=True)

