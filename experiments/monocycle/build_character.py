"""Original civilian concept detail meshes; Blender 5.2 headless CPU only.
Engine X across, Y up, Z forwards; Blender X across, Z up, -Y forwards.
"""
import bpy, math, struct, pathlib
from mathutils import Vector, Matrix
out = pathlib.Path(__file__).parent
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
palette = [
("Airless alloy traction shoe proxy", (.18,.17,.155), .70,1),
("Graphite ceramic", (.075,.085,.095), .51,0),
("Titanium", (.59,.61,.62), .29,1),
("Canopy opaque proxy", (.025,.18,.22), .15,0),
("Dark rail", (.095,.11,.12), .58,1),
("Civil accent", (.18,.68,.82), .35,0), ("Dust", (.43,.30,.19), .95,0), ("Copper anodized", (.42,.21,.095), .42,1), ("Warm white civil light", (1,.69,.32), .30,0), ("Deep charcoal armour", (.026,.03,.034), .68,0), ("Dusty tread wear", (.115,.088,.061), .91,0), ("Machined alloy face", (.80,.77,.70), .40,1), ("Polished chrome fasteners", (.55,.56,.57), .12,1), ("Brushed steel bearings", (.56,.57,.58), .36,1), ("Carbon composite woven panel", (.042,.046,.05), .37,0), ("Matte dark composite coating (illustrative)", (.025,.028,.031), .74,0)]
materials=[]
for name,color,rough,metal in palette:
    m=bpy.data.materials.new(name); m.diffuse_color=(*color,1); m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=(*color,1); bs.inputs['Roughness'].default_value=rough; bs.inputs['Metallic'].default_value=metal
    if name=="Warm white civil light":
        bs.inputs["Emission Color"].default_value=(*color,1); bs.inputs["Emission Strength"].default_value=.8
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
# Original industrial cruiser design, derived from the generated design board,
# not an external game model. The old C# rolling-contact mesh is retained.
import bmesh

def solid(group,name,vertices,faces,ids,bevel=0):
    m=bpy.data.meshes.new(name); m.from_pydata([loc(p) for p in vertices],[],faces); m.update()
    for material in materials: m.materials.append(material)
    for poly,mid in zip(m.polygons,ids): poly.material_index=mid
    bm=bmesh.new(); bm.from_mesh(m); bmesh.ops.recalc_face_normals(bm,faces=bm.faces); bm.to_mesh(m); bm.free()
    obj=bpy.data.objects.new(name,m); bpy.context.collection.objects.link(obj)
    if bevel:
        mod=obj.modifiers.new('Precision panel chamfer','BEVEL'); mod.width=bevel; mod.segments=2
        obj.modifiers.new('Weighted corner normals','WEIGHTED_NORMAL')
    parts[group].append(obj)
    return obj

def band(group,name,profile,mat,segments=96):
    # profile is ordered (axial X, radial distance) around a closed section
    verts=[(x,r*math.cos(2*math.pi*i/segments),r*math.sin(2*math.pi*i/segments)) for i in range(segments) for x,r in profile]
    n=len(profile); faces=[(i*n+j,((i+1)%segments)*n+j,((i+1)%segments)*n+(j+1)%n,i*n+(j+1)%n) for i in range(segments) for j in range(n)]
    return solid(group,name,verts,faces,[mat]*len(faces))
# Broad faceted shoulders, leaving the original crown contact radius at 1.480m.
band('wheel','Wide angular carcass shoulder', [(-.267,1.25),(-.267,1.375),(-.21,1.42),(-.12,1.442),(.12,1.442),(.21,1.42),(.267,1.375),(.267,1.25),(.22,1.205),(-.22,1.205)],0)
# Chunky 48 angular step blocks across each shoulder; alternate offset and chamfer.
for i in range(48):
    for side in (-1,1):
        a=2*math.pi*(i+(0.23 if side>0 else 0))/48
        def radial(x,r,t): return (side*x,r*math.cos(a)-t*math.sin(a),r*math.sin(a)+t*math.cos(a))
        # Hexagonal footprint, slopes make the tread visible in silhouette.
        plan=[(.025,-.069),(.178,-.092),(.255,-.053),(.255,.060),(.12,.093),(.025,.063)]
        v=[radial(x,r-.045*(x/.255)**2,t) for r in (1.385,1.458) for x,t in plan]
        f=[tuple(range(6)),tuple(range(6,12))]+[(j,(j+1)%6,(j+1)%6+6,j+6) for j in range(6)]
        solid('wheel','Angled all-terrain tread shoe',v,f,[0,10 if (i*7+(1 if side>0 else 0))%5<2 else 0]+[0]*6,.008)
# Side-wall armour and copper annular trim. Separate rotor annulus from stationary carriage.
for side in (-1,1):
    band('wheel','Titanium chamfered rim',[(side*.224,1.09),(side*.271,1.12),(side*.284,1.25),(side*.245,1.27),(side*.224,1.23)],2)
    band('wheel','Copper trim ring',[(side*.285,1.185),(side*.288,1.189),(side*.288,1.227),(side*.285,1.231)],7)
    band('wheel','Dark inner rail',[(side*.18,1.02),(side*.235,1.025),(side*.24,1.085),(side*.18,1.10)],4)
    for i in range(24):
        a=2*math.pi*i/24
        cylinder('wheel','Rim recessed screw',(side*.283,1.16*math.cos(a),1.16*math.sin(a)),.012,.009,12)
# Cabin: 2-piece faceted, wide low-pressure pod with tapered nose and tail.
# Section octagon: bottom corners, side sill, upper shoulder at beltline.
def lower_section(z,width,low,high):
    return [(-width*.72,low,z),(width*.72,low,z),(width,low+.12,z),(width,high-.055,z),(width*.83,high,z),(-width*.83,high,z),(-width,high-.055,z),(-width,low+.12,z)]
def loft(name,sections,face_material,cap_material,bevel):
    n=len(sections[0]); verts=[p for sec in sections for p in sec]; faces=[tuple(range(n))]; ids=[cap_material]
    for i in range(len(sections)-1):
        for j in range(n):
            faces.append((i*n+j,i*n+(j+1)%n,(i+1)*n+(j+1)%n,(i+1)*n+j)); ids.append(face_material(i,j))
    faces.append(tuple(range((len(sections)-1)*n,len(sections)*n))); ids.append(cap_material)
    return solid('cabin',name,verts,faces,ids,bevel)
loft('Faceted graphite and satin titanium lower hull', [lower_section(-.77,.35,-.22,.11),lower_section(-.52,.54,-.35,.12),lower_section(.40,.58,-.34,.13),lower_section(.825,.33,-.21,.095)], lambda i,j: 11 if j in (3,4,5,6) else 9, 4,.022)
# Separate greenhouse: sloping windshield and side opaque optical proxy panels,
# framed with structural roof, not modeled transparent glass.
def glass_section(z,bw,tw,bottom,top):
    return [(-bw,bottom,z),(bw,bottom,z),(tw,top,z),(-tw,top,z)]
loft('Angular panoramic optical cabin (opaque glazing proxy)',[glass_section(-.69,.34,.26,.105,.20),glass_section(-.40,.43,.33,.115,.43),glass_section(.22,.45,.36,.125,.45),glass_section(.65,.36,.29,.12,.19)],lambda i,j: 1 if j==0 or (j==2 and i==1) else 3,3,.014)
# Wide sloping forward window is the *face* of a separate sloped faceted cowl.
# Model split windscreen panels with genuine normals and matte framing.
for side in (-1,1):
    # Side service panels, lower step and trim.
    box('cabin','Graphite side hatch',(side*.555,-.16,-.12),(.035,.15,.60),1,0,.021)
    box('cabin','Copper belt line',(side*.562,.012,-.05),(.015,.018,.58),7,0,.005)
    box('cabin','Dark radiator side grille',(side*.56,-.15,-.40),(.035,.12,.20),4,0,.012)
    for j in range(4): box('cabin','Grille fin',(side*.581,-.15,-.465+j*.042),(.013,.085,.018),2,0,.003)
    box('cabin','Amber front marker wing',(side*.25,.022,.831),(.15,.042,.045),8,0,.008)
    cylinder('cabin','Front navigation camera optical housing',(side*.13,-.095,.813),.046,.065,4,'z')
    cylinder('cabin','Forward navigation optic',(side*.13,-.095,.852),.029,.015,3,'z')
    # Broad stationary carriage suspension around the cabin, with discrete rollers.
    for sign in (-1,1):
        # Cross-brace is aligned in rolling plane, never intersects wheel bore.
        box('cabin','Stationary carrier diagonal',(side*.43,sign*.52,-.25),(.105,.56,.11),2,sign*.40,.019)
        cylinder('cabin','Carriage roller',(side*.47,sign*.80,-.19),.077,.115,4)
        cylinder('cabin','Carriage roller titanium cover',(side*.535,sign*.80,-.19),.055,.022,13)
        cylinder('cabin','Roller copper bearing cap',(side*.55,sign*.80,-.19),.030,.013,7)
    # Window pillars following a swept cabin edge, not a spherical shell.
    def pillar(a,b,name):
        # Blender cube aligned in direction a->b, dimensions controlled by explicit vertices.
        pa=Vector(loc(a)); pb=Vector(loc(b)); d=pb-pa; mid=(pa+pb)*.5
        bpy.ops.mesh.primitive_cube_add(size=1,location=mid); obj=bpy.context.object
        obj.dimensions=(.042,.053,d.length); obj.rotation_euler=d.to_track_quat('Z','Y').to_euler()
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True); register(obj,'cabin',name,4,.006)
    pillar((side*.35,.125,.65),(side*.36,.44,.22),'Swept windscreen pillar')
    pillar((side*.43,.115,-.40),(side*.33,.43,-.40),'Rear door pillar')
    pillar((side*.45,.125,.22),(side*.36,.45,.22),'Intermediate side mullion')
pillar((0,.205,.65),(0,.454,.22),"Central swept windscreen separator")
# Solid front and rear crash protection, roof crown and sensors.
box('cabin','Front slim bumper',(0,-.20,.827),(.53,.065,.075),2,0,.014)
box('cabin','Front camera surround',(0,-.09,.836),(.44,.13,.045),9,0,.014)
box('cabin','Roof graphite cap',(0,.45,-.08),(.58,.048,.53),14,0,.02)
box('cabin','Roof civil sensor enclosure',(0,.495,-.06),(.30,.075,.20),4,0,.015)
box('cabin','Roof optical indicator',(0,.508,.054),(.22,.025,.027),5,0,.004)
box('cabin','Rear tail marker',(0,.010,-.777),(.39,.036,.030),5,0,.007)
# Distinct premium identity: broad black recessed-looking radiator mouth in a
# thick chamfered alloy housing, asymmetrical utility hatch opposite, visible
# diagonal orange inlay and continuous front warm-white signature strip.
# A shaped prism is actual 3D mesh, not a texture or coincident decal.
def flank(name,side,poly,inner,outer,mat,bevel=.008):
    verts=[(side*x,y,z) for x in (inner,outer) for y,z in poly]; n=len(poly)
    faces=[tuple(range(n)),tuple(range(n,2*n))]+[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    return solid('cabin',name,verts,faces,[mat]*len(faces),bevel)
# Passenger-side mechanical radiator: large dark deep-looking pocket, fairing
# perimeter and prominently angled fins. A contrasting utility door sits left.
flank('Starboard angular radiator armour',1,[(-.28,-.54),(-.29,.32),(-.12,.47),(.055,.19),(.06,-.49)],.555,.626,11,.018)
flank('Starboard black radiator recessed face',1,[(-.24,-.46),(-.24,.25),(-.11,.37),(-.005,.13),(.008,-.42)],.626,.637,15,.010)
for j in range(5):
    z=-.36+j*.116
    flank('Exposed slanted cooling vane',1,[(-.21,z-.035),(-.21,z+.018),(-.027,z+.08),(-.027,z+.028)],.637,.654,13,.004)
flank('Copper lower slash inlay',1,[(-.29,-.50),(-.29,.23),(-.14,.40),(-.12,.43),(-.30,.24),(-.315,-.50)],.628,.65,7,.003)
flank('Port asymmetrical heavy utility hatch',-1,[(-.27,-.48),(-.28,.27),(-.14,.43),(.06,.12),(.06,-.44)],.55,.618,14,.024)
flank('Port titanium angular protective plate',-1,[(-.25,-.39),(-.26,.22),(-.14,.35),(-.035,.08),(-.035,-.36)],.618,.636,11,.016)
flank('Port copper protective pinstripe',-1,[(-.265,-.40),(-.265,.20),(-.14,.365),(-.128,.365),(-.25,.205),(-.25,-.40)],.637,.651,7,.004)
for side in (-1,1):
    for z in (-.39,.18):
        cylinder('cabin','Visible panel captive hex fastener',(side*.650,-.075,z),.022,.013,12)
# Its nose has a continuous warm-white position signature, in an actual solid
# dark fascia, visible at three-quarter angle. Emissive material emits no light rays.
box('cabin','Front aero fascia graphite',(0,.045,.834),(.63,.12,.045),9,0,.017)
box('cabin','Continuous warm-white civil signature',(0,.055,.868),(.57,.042,.026),8,0,.012)
# two bright corner shoulders wrap toward flanks rather than only point forward
for side in (-1,1):
    box('cabin','Corner wraparound lamp',(side*.304,.040,.828),(.052,.041,.070),8,0,.009)
    box('cabin','Titanium lower bash corner',(side*.25,-.21,.815),(.14,.10,.085),11,0,.022)
# Assertive titanium crown guards and low graphite top plates.
box('cabin','Roof spine alloy',(0,.467,-.08),(.45,.042,.50),11,0,.012)
for side in (-1,1):
    box('cabin','Roof graphite longitudinal guard',(side*.24,.47,-.06),(.07,.065,.43),9,0,.016)
# Old contact geometry represented in the Blender preview only; exact engine torus is retained.
bpy.ops.mesh.primitive_torus_add(major_radius=1.245,minor_radius=.235,major_segments=96,minor_segments=16,rotation=(0,math.pi/2,0))
preview=bpy.context.object;preview.name='Original fixed contact envelope (runtime supplied)';preview.data.materials.append(materials[0]);preview.scale.z=.27/.235
for f in preview.data.polygons:f.use_smooth=True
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
bpy.ops.wm.save_as_mainfile(filepath=str(out/'monocycle-character.blend'),compress=True)
deps=bpy.context.evaluated_depsgraph_get()
def enu(v): return (v.x,v.z,-v.y)
with open(out/'monocycle-character.bin','wb') as f:
    f.write(b'MONOLOD3')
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
                for p,n in zip(pts,ns): rows.append((*enu(p),*enu(n),float(obj['engine_material'] if 'engine_material' in obj else mesh.polygons[tri.polygon_index].material_index)))
            evaluated.to_mesh_clear()
        f.write(struct.pack('<I',len(rows)))
        for row in rows: f.write(struct.pack('<7f',*row))
        print(group,len(rows)//3,'triangles; radius',max(math.hypot(r[1],r[2]) for r in rows))
