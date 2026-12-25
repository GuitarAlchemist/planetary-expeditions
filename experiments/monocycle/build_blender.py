"""Original civilian concept detail meshes; Blender 5.2 headless CPU only.
Engine X across, Y up, Z forwards; Blender X across, Z up, -Y forwards.
"""
import bpy, math, struct, pathlib
from mathutils import Vector, Matrix
out = pathlib.Path(__file__).parent
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
palette = [
("Tread", (.045,.041,.035), .84,0),
("Graphite ceramic", (.075,.085,.095), .51,0),
("Titanium", (.59,.61,.62), .29,1),
("Canopy opaque proxy", (.025,.18,.22), .15,0),
("Dark rail", (.095,.11,.12), .58,1),
("Civil accent", (.18,.68,.82), .35,0), ("Dust", (.43,.30,.19), .95,0), ("Copper anodized", (.42,.21,.095), .42,1)]
materials=[]
for name,color,rough,metal in palette:
    m=bpy.data.materials.new(name); m.diffuse_color=(*color,1); m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=(*color,1); bs.inputs['Roughness'].default_value=rough; bs.inputs['Metallic'].default_value=metal
    materials.append(m)
parts = {'wheel':[], 'cabin':[]}
def loc(p): return (p[0],-p[2],p[1])
def register(obj,group,name,mat,bevel=0):
    obj.name=name; obj.data.materials.append(materials[mat]); obj['engine_material']=mat
    if bevel:
        mod=obj.modifiers.new('Machined edge','BEVEL'); mod.width=bevel; mod.segments=2
        mod=obj.modifiers.new('Weighted corners','WEIGHTED_NORMAL')
    parts[group].append(obj)
def box(group,name,center,size,mat,angle=0,bevel=.005):
    bpy.ops.mesh.primitive_cube_add(size=1,location=loc(center))
    obj=bpy.context.object; obj.dimensions=(size[0],size[2],size[1]); obj.rotation_euler.x=angle
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    register(obj,group,name,mat,bevel)
def cylinder(group,name,center,radius,depth,mat,direction='x'):
    bpy.ops.mesh.primitive_cylinder_add(vertices=24,radius=radius,depth=depth,location=loc(center))
    obj=bpy.context.object
    if direction=='x': obj.rotation_euler.y=math.pi/2
    if direction=='z': obj.rotation_euler.x=math.pi/2
    for f in obj.data.polygons: f.use_smooth=len(f.vertices)==4
    register(obj,group,name,mat,.004)
# Segmented shoulder shoe assemblies and fasteners. Contact envelope is untouched.
for i in range(72):
    a=2*math.pi*i/72
    for side in (-1,1):
        def pos(x,r): return (side*x,r*math.cos(a),r*math.sin(a))
        box('wheel','Beveled traction shoe',pos(.205,1.407),(.12,.065,.109),0,a,.009)
        box('wheel','Shoulder tread insert',pos(.253,1.34),(.028,.105,.084),4,a,.005)
        if i%3==0:
            cylinder('wheel','Recessed rim fastener',pos(.274,1.19),.014,.012,2)
# Independent carriage roller assemblies, frame and painted access panels.
for side in (-1,1):
    for i in range(8):
        a=2*math.pi*i/8+math.pi/8
        p=(side*.505,.812*math.cos(a),.812*math.sin(a))
        cylinder('cabin','Guide roller sleeve',p,.066,.075,4)
        cylinder('cabin','Guide roller cap',(side*.549,p[1],p[2]),.039,.018,2)
    for z in (-.42,.42):
        box('cabin','Ceramic service panel',(side*.53,-.20,z),(.12,.19,.26),1,0,.024)
        box('cabin','Panel latch',(side*.596,-.18,z),(.018,.033,.075),2,0,.006)
        for j in range(3):
            box('cabin','Dark panel vent seam',(side*.599,-.25,z-.075+j*.058),(.016,.025,.034),4,0,.004)
    box('cabin','Lower sill rail',(side*.47,-.39,0),(.07,.065,.92),2,0,.012)
    box('cabin','Front sensor housing',(side*.30,-.08,.77),(.19,.15,.10),4,0,.025)
    cylinder('cabin','Opaque optical lens',(side*.30,-.08,.831),.035,.015,3,'z')
    box('cabin','Running light',(side*.30,-.16,.79),(.15,.035,.065),5,0,.008)
    # Side framing for clearly defined windshield and access panel.
    for j in range(5):
        a=-.50+j*.25
        box('cabin','Window mullion corner',(side*.552,.24+(.15*math.cos(a)),.60*math.sin(a)),(.048,.065,.16),4,0,.009)
# Sculpted long side shrouds and restrained copper inlays.
for side in (-1,1):
    box('cabin','Streamlined side fairing',(side*.565,-.10,0),(.15,.19,.97),1,0,.06)
    box('cabin','Copper fairing pinstripe',(side*.644,-.08,0),(.018,.018,.72),7,0,.007)
    box('cabin','Machined sill protector',(side*.58,-.26,.03),(.08,.07,.94),2,0,.025)
# Front short transverse lower framing and upper central strip
box('cabin','Windscreen lower frame',(0,.13,.855),(.42,.045,.032),4,0,.012)
box('cabin','Front bumper plate',(0,-.27,.75),(.44,.12,.10),2,0,.025)
# Rounded protective housings make cab look mechanical, not a bare sphere.
for side in (-1,1):
    box('cabin','Upper shoulder cladding',(side*.48,.32,-.23),(.15,.15,.33),1,0,.028)
    box('cabin','Rear radiator cover',(side*.36,-.11,-.69),(.24,.26,.095),4,0,.025)
    for j in range(5):
        box('cabin','Rear radiator fin',(side*.36,-.215+j*.049,-.748),(.19,.021,.022),2,0,.004)
# Base envelopes for .blend editing context only. Engine retains original base mesh.
bpy.ops.mesh.primitive_torus_add(major_radius=1.245,minor_radius=.235,major_segments=96,minor_segments=16,rotation=(0,math.pi/2,0))
preview=bpy.context.object; preview.name='Base tire envelope (preview only)'; preview.scale.x=.27/.235; preview.data.materials.append(materials[0])
for f in preview.data.polygons: f.use_smooth=True
bpy.ops.mesh.primitive_uv_sphere_add(segments=32,ring_count=20,location=loc((0,.02,.04)))
preview=bpy.context.object; preview.name='Base capsule envelope (preview only)'; preview.scale=(.62,.89,.56); preview.data.materials.append(materials[1]); preview.data.materials.append(materials[3])
for f in preview.data.polygons:
    f.use_smooth=True
    if f.center.z*.56+.02>.12 and -f.center.y*.89+.04>-.38: f.material_index=1
# Concept interior, archived but deliberately not exported into exterior mesh.
interior=bpy.data.collections.new('Cockpit design reference (hidden exterior, not exported)')
bpy.context.scene.collection.children.link(interior)
def interior_box(name,center,size,mat,bevel):
    box('cabin',name,center,size,mat,0,bevel)
    o=parts['cabin'].pop()
    for c in list(o.users_collection): c.objects.unlink(o)
    interior.objects.link(o)
interior_box('Ergonomic seat',(0,-.28,-.26),(.48,.15,.48),4,.055)
interior_box('Cushioned backrest',(0,.02,-.49),(.48,.57,.13),4,.055)
interior_box('Digital panoramic display enclosure',(0,.20,.54),(.78,.31,.09),4,.035)
interior_box('Opaque unpowered display concept',(0,.20,.485),(.72,.25,.02),3,.014)
interior.hide_render=True
interior.hide_viewport=True
bpy.context.preferences.filepaths.save_version=0
# Archive editable source; export evaluated triangles including bevel/split normals.
bpy.ops.object.select_all(action='DESELECT')
bpy.ops.wm.save_as_mainfile(filepath=str(out/'monocycle-details.blend'),compress=True)
deps=bpy.context.evaluated_depsgraph_get()
def enu(v): return (v.x,v.z,-v.y)
with open(out/'monocycle-details.bin','wb') as f:
    f.write(b'MONOLOD1')
    for group in ('wheel','cabin'):
        rows=[]
        for obj in parts[group]:
            evaluated=obj.evaluated_get(deps); mesh=evaluated.to_mesh(); mesh.calc_loop_triangles()
            transform=evaluated.matrix_world; normal_transform=transform.to_3x3().inverted().transposed()
            for tri in mesh.loop_triangles:
                pts=[transform@mesh.vertices[mesh.loops[k].vertex_index].co for k in tri.loops]
                ns=[(normal_transform@mesh.corner_normals[k].vector).normalized() for k in tri.loops]
                if (pts[1]-pts[0]).cross(pts[2]-pts[0]).length_squared<1e-14: continue
                if (pts[1]-pts[0]).cross(pts[2]-pts[0]).dot(ns[0]+ns[1]+ns[2])<0:
                    pts[1],pts[2]=pts[2],pts[1]; ns[1],ns[2]=ns[2],ns[1]
                for p,n in zip(pts,ns): rows.append((*enu(p),*enu(n),float(obj['engine_material'])))
            evaluated.to_mesh_clear()
        f.write(struct.pack('<I',len(rows)))
        for row in rows: f.write(struct.pack('<7f',*row))
        print(group,len(rows)//3,'triangles; radius',max(math.hypot(r[1],r[2]) for r in rows))


