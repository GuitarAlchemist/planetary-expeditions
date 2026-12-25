"""Original streamlined civilian inspection serpent, Blender 5.2 CPU bake.
Uses the unchanged authored robot PBR palette. Local metres, Blender Y forward/Z up.
"""
import bpy, math, struct, pathlib, json, bmesh
from mathutils import Vector
root=pathlib.Path(__file__).resolve().parent
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
parts={}
materials=[]
for entry in json.loads((root/'material-palette.json').read_text()):
    m=bpy.data.materials.new(entry['name']); m.diffuse_color=(*entry['base'],1);m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF');p.inputs['Base Color'].default_value=(*entry['base'],1)
    p.inputs['Metallic'].default_value=entry['metallic'];p.inputs['Roughness'].default_value=entry['roughness']
    p.inputs['Emission Color'].default_value=(*entry['base'],1);p.inputs['Emission Strength'].default_value=entry['emission']
    materials.append(m)
def mesh(part,name,verts,faces,ids):
    me=bpy.data.meshes.new(name);me.from_pydata(verts,[],faces);me.update()
    for m in materials:me.materials.append(m)
    for face,mid in zip(me.polygons,ids):face.material_index=mid
    bm=bmesh.new();bm.from_mesh(me);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(me);bm.free()
    obj=bpy.data.objects.new(part+' / '+name,me);bpy.context.collection.objects.link(obj);parts.setdefault(part,[]).append(obj)
    return obj
def loft(part,name,sections,mat,n=8,sides=None):
    # Cross sections: Y along link, width, height radius, vertical centre.
    vertices=[(rx*math.cos(math.tau*i/n),y,z+rz*math.sin(math.tau*i/n)) for y,rx,rz,z in sections for i in range(n)]
    faces=[tuple(range(n))];ids=[mat]
    for j in range(len(sections)-1):
        for i in range(n):
            faces.append((j*n+i,(j+1)*n+i,(j+1)*n+(i+1)%n,j*n+(i+1)%n));ids.append(sides(i) if sides else mat)
    faces.append(tuple(range((len(sections)-1)*n,len(sections)*n)));ids.append(mat)
    return mesh(part,name,vertices,faces,ids)
def box(part,name,center,size,mat):
    x,y,z=center;dx,dy,dz=(v/2 for v in size)
    v=[(x+a*dx,y+b*dy,z+c*dz) for a,b,c in [(-1,-1,-1),(1,-1,-1),(1,1,-1),(-1,1,-1),(-1,-1,1),(1,-1,1),(1,1,1),(-1,1,1)]]
    return mesh(part,name,v,[(0,1,2,3),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)],[mat]*6)
def tube(part,name,center,radius,length,mat,n=8):
    x,y,z=center;verts=[(x+radius*math.cos(math.tau*i/n),y+d*length/2,z+radius*math.sin(math.tau*i/n)) for d in (-1,1) for i in range(n)]
    faces=[tuple(range(n)),tuple(range(n,2*n))]+[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    return mesh(part,name,verts,faces,[mat]*len(faces))
# A narrow dark spine/bellows in each link, rest of body is distinct V-section armor.
# Ends remain within +/- .108m, leaving angular clearance at articulated joints.
link='snake_sleek_link'
loft(link,'Recessed accordion joint',[
    (-.108,.033,.033,0),(-.100,.043,.042,0),(-.090,.032,.032,0),(-.080,.041,.040,0),(.080,.041,.040,0),(.090,.032,.032,0),(.100,.043,.042,0),(.108,.033,.033,0)],1,6)
loft(link,'Swept angular shield - titanium crown and woven carbon lower',[
    (-.078,.042,.038,.005),(-.058,.072,.049,.008),(.038,.073,.051,.009),(.078,.042,.037,.005)],0,8,lambda i:0 if i<4 else 9)
# Thin warm service collar recessed behind leading shell. Not decorative lighting.
loft(link,'Ochre joint scale',[(-.069,.054,.045,.008),(-.061,.068,.050,.008)],2,6)
# Keel connects narrow armor to real grounded traction skid; no extra wheels.
loft(link,'Protected lower chassis keel',[(-.050,.038,.055,-.064),(.050,.038,.055,-.064)],9,6)
loft(link,'Replaceable compact abrasion shoe',[(-.050,.030,.027,-.130),(.050,.030,.027,-.130)],3,8)
# A single back-set traction strip provides visible contrast and bottom plane remains -0.157m.
box(link,'Dark textured shoe wear face',(0,0,-.145),(.042,.047,.024),4)
# A tiny independently oriented central pin visually bridges the intentional
# articulation gap. Actual neighbor and pin clearances are checked at runtime poses.
tube('snake_sleek_joint','Dark protected central articulation pin',(0,0,0),.024,.014,1,8)
# Head is a distinctive long raked wedge rather than another segment. Positive Y is nose.
head='snake_sleek_head'
loft(head,'Sculpted titanium nose and carbon jaw',[
    (-.055,.041,.035,.001),(-.020,.076,.053,.015),(.066,.087,.053,.018),(.155,.066,.040,.012),(.222,.048,.027,-.007)],0,8,lambda i:0 if i<4 else 9)
# Deep dark sensor mask and framed optical face; lens sits inside its protective rim.
loft(head,'Recessed dark inspection face',[(.208,.045,.024,-.006),(.231,.043,.023,-.006)],1,8)
tube(head,'Brushed optical bezel',(0,.233,-.002),.020,.010,3,10)
tube(head,'Encapsulated optical lens',(0,.239,-.002),.014,.004,5,12)
# Two amber passive status markers at lower nose corners, emitted colour only.
for side in (-1,1):
    box(head,'Amber functional status blade',(side*.032,.229,-.003),(.015,.010,.008),11)
    box(head,'Side protective cheek rib',(side*.070,.074,.018),(.021,.074,.021),9)
    box(head,'Angular side armor sliver',(side*.068,.040,.036),(.017,.048,.014),2)
box(head,'Carbon dorsal sensor shroud',(0,.028,.075),(.075,.087,.022),9)
box(head,'Brushed protective skid',(0,.050,-.052),(.093,.105,.018),3)
# Geometry at the head remains lifted; traction contact is through each link skid.
# Exact palette and binary contract match the existing embedded resource format.
graph=bpy.context.evaluated_depsgraph_get()
with (root/'sleek-snake-parts.bin').open('wb') as f:
    f.write(b'FRB1');f.write(struct.pack('<I',len(parts)))
    for name,objects in parts.items():
        data=[]
        for ob in objects:
            ev=ob.evaluated_get(graph);me=ev.to_mesh();me.calc_loop_triangles()
            for tri in me.loop_triangles:
                coords=[ev.matrix_world@me.vertices[me.loops[k].vertex_index].co for k in tri.loops]
                normals=[(ev.matrix_world.to_3x3().inverted().transposed()@me.corner_normals[k].vector).normalized() for k in tri.loops]
                cross=(coords[1]-coords[0]).cross(coords[2]-coords[0]);
                if cross.length_squared<1e-14 or cross.dot(sum(normals,Vector()))<=0:raise ValueError('invalid winding '+ob.name)
                col=me.materials[tri.material_index].diffuse_color[:3]
                for k in (0,2,1):
                    pos=coords[k];normal=normals[k];data.append((pos.x,pos.z,pos.y,normal.x,normal.z,normal.y,*col))
            ev.to_mesh_clear()
        key=name.encode('ascii');f.write(struct.pack('<I',len(key)));f.write(key);f.write(struct.pack('<I',len(data)))
        for v in data:f.write(struct.pack('<9f',*v))
        print(name,len(data),'bounds',[(min(v[k] for v in data),max(v[k] for v in data)) for k in range(3)])
# Editable authored parts, placed next to each other AFTER exporting local geometry.
for index,(name,objects) in enumerate(parts.items()):
    collection=bpy.data.collections.new(name);bpy.context.scene.collection.children.link(collection)
    for ob in objects:
        for old in list(ob.users_collection):old.objects.unlink(ob)
        collection.objects.link(ob);ob.location.x+=index*.40
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(root/'sleek-snake.blend'),compress=True)
