"""Original inspection robot parts, metres, X lateral / Y forward / Z up.
Run Blender 5.2 in background. Produces editable scene + engine triangle bake.
No imported assets or rendering."""
import bpy, math, struct, pathlib, json, sys
from mathutils import Vector, Matrix

root=pathlib.Path(__file__).resolve().parent
shepherd="--german-shepherd" in sys.argv
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
parts={}
def material(name, rgb, metal, rough):
    m=bpy.data.materials.new(name); m.diffuse_color=(*rgb,1)
    m.use_nodes=True
    p=m.node_tree.nodes.get('Principled BSDF')
    p.inputs['Base Color'].default_value=(*rgb,1)
    p.inputs['Metallic'].default_value=metal
    p.inputs['Roughness'].default_value=rough
    return m
shell=material('Titanium alloy housing',(.49,.53,.52),.82,.32)
core=material('Dark composite',(.085,.095,.10),0,.64)
ochre=material('Dust-resistant ochre coated alloy',(.78,.31,.075),0,.42)
metal=material('Brushed alloy',(.37,.39,.39),.8,.3)
rubber=material('Dark elastomer',(.15,.13,.11),0,.83)
glass=material('Opaque optical glass proxy',(.025,.065,.09),0,.12)
blue=material('Muted status panel',(.09,.26,.33),0,.38)
cream=material('Cream ceramic-coated armor',(.65,.59,.48),0,.38)
chrome=material('Polished chromium bearing proxy',(.72,.74,.77),1,.13)
carbon=material('Dark woven carbon composite proxy',(.045,.052,.055),0,.52)
fawn=material('Canine fawn ceramic armor',(.78,.60,.39),0,.43)
indicator=material('Amber functional status lens',(.85,.32,.035),0,.28)
indicator.node_tree.nodes.get('Principled BSDF').inputs['Emission Color'].default_value=(.85,.32,.035,1)
indicator.node_tree.nodes.get('Principled BSDF').inputs['Emission Strength'].default_value=.65
def register(part,name,obj,mat,smooth=False):
    obj.name=part+' / '+name
    obj.data.materials.append(mat)
    if smooth:
        for p in obj.data.polygons:p.use_smooth=True
    parts.setdefault(part,[]).append(obj)
    return obj
def loft(part,name,sections,mat,n=10, offset=(0,0,0),smooth=True):
    verts=[]; faces=[]
    for y,rx,rz in sections:
        for i in range(n):
            a=math.tau*i/n
            verts.append((offset[0]+rx*math.cos(a),offset[1]+y,offset[2]+rz*math.sin(a)))
    for j in range(len(sections)-1):
        for i in range(n):
            # X/Z ring orientation around -Y; reverse for outward.
            k=(i+1)%n
            faces.append((j*n+i,(j+1)*n+i,(j+1)*n+k,j*n+k))
    faces.extend([tuple(range(n)),tuple(reversed(range((len(sections)-1)*n,len(sections)*n)))])
    mesh=bpy.data.meshes.new(name);mesh.from_pydata(verts,[],faces);mesh.update()
    obj=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(obj)
    register(part,name,obj,mat,smooth)
    # Caps flat; body smooth, Blender evaluates loop normals before baking.
    for p in list(mesh.polygons)[-2:]:p.use_smooth=False
    return obj
def tube(part,name,a,b,r,mat,n=8):
    a,b=Vector(a),Vector(b)
    bpy.ops.mesh.primitive_cylinder_add(vertices=n,radius=r,depth=(b-a).length,location=(a+b)/2)
    o=bpy.context.object;o.rotation_euler=(b-a).to_track_quat('Z','Y').to_euler()
    register(part,name,o,mat)
    for p in o.data.polygons:
        if len(p.vertices)==4:p.use_smooth=True
    return o
def box(part,name,center,size,bevel,mat):
    bpy.ops.mesh.primitive_cube_add(size=1,location=center)
    o=bpy.context.object;o.dimensions=size;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    if bevel:
        mod=o.modifiers.new('CNC relieved edges','BEVEL');mod.width=min(bevel,min(size)*.4);mod.segments=1
        o.modifiers.new('Weighted panel normals','WEIGHTED_NORMAL')
    return register(part,name,o,mat)

def profile(part,name,sections,mat,n=10,bevel=0):
    # Cross section Y, width radius, half-depth, vertical center.
    # Authored angular body with a rising belly line and tapering croup.
    verts=[]; faces=[]
    for y,rx,rz,z in sections:
        for i in range(n):
            a=math.tau*i/n;verts.append((rx*math.cos(a),y,z+rz*math.sin(a)))
    for j in range(len(sections)-1):
        for i in range(n):
            k=(i+1)%n;faces.append((j*n+i,(j+1)*n+i,(j+1)*n+k,j*n+k))
    faces.extend([tuple(range(n)),tuple(reversed(range((len(sections)-1)*n,len(sections)*n)))])
    me=bpy.data.meshes.new(name);me.from_pydata(verts,[],faces);me.update()
    ob=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(ob);register(part,name,ob,mat,False)
    if bevel:
        m=ob.modifiers.new('Armor relief bevel','BEVEL');m.width=bevel;m.segments=1
        ob.modifiers.new('Weighted armor normals','WEIGHTED_NORMAL')
    return ob

def ear_fin(part,side):
    # Two distinct upright directional sensor fins; solid bevel-like triangular
    # cross section, no anatomical tissue or exposed animal likeness.
    sign=side
    x0=sign*.070;x1=sign*.116
    verts=[(x0-.014,-.103,.084),(x0-.014,.035,.084),(x1-.010,-.067,.271),
           (x0+.014,-.103,.084),(x0+.014,.035,.084),(x1+.010,-.067,.271)]
    faces=[(0,2,1),(3,4,5),(0,1,4,3),(1,2,5,4),(2,0,3,5)]
    me=bpy.data.meshes.new('Triangular sensor fin');me.from_pydata(verts,[],faces);me.update()
    import bmesh
    bm=bmesh.new();bm.from_mesh(me);bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:]);bm.to_mesh(me);bm.free()
    ob=bpy.data.objects.new('Upright directional fin',me);bpy.context.collection.objects.link(ob);register(part,'Upright directional fin',ob,core)
    tube(part,'Fin hinge',(x0-.023,-.025,.086),(x0+.023,-.025,.086),.026,metal,8)

def side_panel(part,name,sign,points,mat,thickness=.009,bevel=.004):
    # Sculpted Y/Z outlines with independent X relief; closed angular armor.
    verts=[(sign*(x+depth),y,z) for depth in (-thickness,0) for y,z,x in points]
    n=len(points);faces=[tuple(range(n)),tuple(reversed(range(n,2*n)))]
    for i in range(n):
        j=(i+1)%n;faces.append((i,j,n+j,n+i))
    me=bpy.data.meshes.new(name);me.from_pydata(verts,[],faces);me.update()
    import bmesh
    bm=bmesh.new();bm.from_mesh(me);bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:]);bm.to_mesh(me);bm.free()
    ob=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(ob);register(part,name,ob,mat,False)
    if bevel:
        m=ob.modifiers.new('CNC edge break','BEVEL');m.width=bevel;m.segments=1
        ob.modifiers.new('Weighted armor normals','WEIGHTED_NORMAL')
    return ob

# Sculpted canine chest, segmented side armor, tucked waist and haunch.
p='dog_body'
profile(p,'Dark structural chest and tucked waist',[
    (-.56,.122,.070,.017),(-.43,.158,.106,.031),(-.17,.111,.085,.073),
    (.12,.190,.203,-.010),(.37,.199,.221,-.009),(.52,.149,.136,.010)],core,12,.006)
profile(p,'Fawn armored dorsal shell',[
    (-.52,.113,.047,.071),(-.41,.154,.065,.090),(-.14,.108,.050,.123),
    (.15,.168,.075,.160),(.38,.174,.081,.158),(.51,.116,.047,.100)],fawn,12,.007)
profile(p,'Reinforced graphite dorsal spine',[(-.50,.056,.024,.120),(-.26,.073,.026,.162),
    (.14,.090,.027,.233),(.40,.098,.023,.237)],carbon,10,.004)
for sign in (-1,1):
    side_panel(p,'Curved chest breastplate',sign,[(.08,-.15,.142),(.24,-.20,.125),(.43,-.14,.158),
        (.49,-.02,.176),(.40,.15,.177),(.20,.18,.174),(.09,.10,.165)],fawn,.016,.006)
    side_panel(p,'Upper shoulder shell',sign,[(.21,.08,.202),(.30,.17,.197),(.43,.17,.184),
        (.48,.08,.212),(.42,.015,.228),(.30,.025,.224)],fawn,.012,.005)
    side_panel(p,'Graphite recessed shoulder shield',sign,[(.17,-.07,.191),(.20,.105,.202),(.30,.13,.217),
        (.41,.05,.235),(.37,-.105,.213),(.25,-.145,.195)],carbon,.011,.004)
    side_panel(p,'Tucked midbody armor',sign,[(-.30,.035,.135),(-.21,.114,.146),(.12,.13,.191),
        (.12,.015,.203),(-.08,-.055,.159),(-.25,-.033,.119)],fawn,.010,.005)
    side_panel(p,'Rear haunch armor',sign,[(-.54,-.005,.137),(-.47,.10,.161),(-.32,.116,.141),
        (-.28,.034,.145),(-.36,-.08,.173),(-.50,-.067,.175)],fawn,.011,0)
    box(p,'Sealed radiator inset',(sign*.213,.265,.045),(.012,.115,.062),.004,shell)
    box(p,'Low-power chest status lens',(sign*.224,.16,.036),(.008,.009,.053),.002,indicator)
    for cy,cz,cx in ((.12,.115,.183),(.42,.105,.216),(-.23,.09,.146),(-.46,.045,.177)):
        tube(p,'Recessed service fastener',(sign*cx,cy,cz),(sign*(cx+.009),cy,cz),.010,metal,6)
# Breastplate front shield with dark inset beneath the neck.
box(p,'Forward chest impact armor',(0,.509,.014),(.242,.066,.215),.026,fawn)
box(p,'Central health/status light',(0,.547,.025),(.029,.009,.082),.006,indicator)
box(p,'Rear compact bumper',(0,-.554,.043),(.23,.055,.102),.018,rubber)

p='dog_neck'
loft(p,'Sealed neck bellows',[(0,.074,.075),(.03,.091,.094),(.06,.073,.074),(.09,.091,.093),
    (.12,.074,.075),(.16,.09,.090),(.19,.072,.073),(.23,.083,.083),(.27,.069,.071),(.32,.064,.065)],core,12)
loft(p,'Neck dorsal shell',[(.025,.068,.053),(.092,.089,.062),(.20,.081,.058),(.295,.058,.045)],fawn,10,(0,0,.055),False)
for sign in (-1,1):
    side_panel(p,'Segmented lateral neck shield',sign,[(.02,-.035,.083),(.07,.048,.093),
        (.135,.052,.090),(.17,-.022,.092),(.10,-.051,.088)],fawn,.009,.004)
    side_panel(p,'Upper lateral neck shield',sign,[(.18,-.024,.082),(.21,.046,.084),
        (.278,.04,.069),(.300,-.016,.065),(.24,-.045,.079)],fawn,.008,0)
    tube(p,'Neck sealed pitch bearing',(sign*.055,.05,0),(sign*.101,.05,0),.050,metal,12)
    tube(p,'Low-profile neck amber witness strip',(sign*.083,.145,.027),(sign*.078,.175,.025),.005,ochre,6)

p='dog_head'
profile(p,'Faceted fawn skull',[(-.153,.077,.081,.014),(-.085,.119,.105,.022),
    (.05,.118,.103,.020),(.113,.091,.074,.002)],fawn,12,.006)
profile(p,'Dark anti-glare optical muzzle',[(.065,.095,.070,.001),(.13,.087,.061,-.013),
    (.25,.065,.048,-.031)],core,12,.004)
box(p,'Recessed optical mask',(0,.251,-.028),(.105,.014,.056),.007,carbon)
box(p,'Short optical anti-glare brow',(0,.242,.006),(.127,.064,.018),.006,core)
for sign in (-1,1):
    side_panel(p,'Layered cheek armor',sign,[(-.107,-.028,.102),(-.071,.064,.124),(.025,.073,.120),
        (.115,.025,.101),(.075,-.047,.104),(-.036,-.067,.106)],fawn,.010,.004)
    side_panel(p,'Dark brow instrumentation shield',sign,[(-.040,.078,.098),(.044,.081,.101),
        (.095,.039,.100),(.037,.019,.119),(-.027,.034,.125)],carbon,.008,.003)
    box(p,'Recessed side optic window',(sign*.125,.010,.046),(.012,.049,.020),.004,glass)
    tube(p,'Optical bearing',(sign*.026,.256,-.025),(sign*.026,.266,-.025),.018,chrome,8)
    tube(p,'Recessed aperture',(sign*.026,.266,-.025),(sign*.026,.270,-.025),.012,glass,8)
    box(p,'Small amber sensor status lens',(sign*.088,.134,-.008),(.008,.025,.012),.002,indicator)
    ear_fin(p,sign)

p='dog_tail'
tail_nodes=[(0,0,0),(0,-.09,-.045),(0,-.17,-.12),(0,-.23,-.215),(0,-.27,-.31),(0,-.30,-.462)]
for i,(a,b) in enumerate(zip(tail_nodes,tail_nodes[1:])):
    radius=.049-i*.006
    v=Vector(b)-Vector(a)
    tube(p,'Protected tail spine '+str(i),a,b,radius*.62,core,8)
    tube(p,'Segmented tail armor '+str(i),Vector(a)+v*.12,Vector(b)-v*.10,radius,fawn if i<4 else shell,8)
    tube(p,'Tail sealed hinge '+str(i),(-radius*.67,a[1],a[2]),(radius*.67,a[1],a[2]),radius*.72,core,6)

p='dog_thigh'
loft(p,'Fore upper armor',[(.045,.040,.042),(.090,.067,.069),(.20,.064,.066),(.315,.043,.040),(.39,.029,.027)],fawn,12,smooth=True)
tube(p,'Fore structural actuator',(0,0,0),(0,.45,0),.028,core,10)
side_panel(p,'Fore mechanical arm relief',1,[(.10,-.020,.061),(.14,.031,.064),(.29,.024,.045),(.34,-.012,.037)],shell,.007,.003)
tube(p,'Fore protected actuator cylinder',(.050,.11,-.02),(.042,.315,-.012),.017,metal,8)
p='dog_rear_thigh'
loft(p,'Bulky rear upper haunch guard',[(.035,.046,.044),(.080,.079,.080),(.18,.078,.073),(.30,.053,.048),(.39,.029,.027)],fawn,12,smooth=True)
tube(p,'Rear structural actuator',(0,0,0),(0,.45,0),.032,core,10)
side_panel(p,'Rear graphite relief shield',1,[(.095,-.03,.074),(.14,.044,.078),(.26,.026,.059),(.31,-.020,.049)],carbon,.008,0)
tube(p,'Rear sealed cylinder',(.054,.09,-.026),(.043,.31,-.019),.018,metal,8)
p='dog_shin'
tube(p,'Fore telescopic lower shaft',(0,0,0),(0,.47,0),.024,metal,10)
loft(p,'Fore tapered shin shell',[(.035,.029,.033),(.075,.044,.047),(.27,.040,.040),(.36,.030,.030),(.40,.022,.022)],fawn,10,smooth=True)
box(p,'Dark lower reinforcing rib',(0,.22,-.038),(.029,.22,.020),.005,core)
tube(p,'Fore lower seal',(0,.37,0),(0,.43,0),.027,core,10)
p='dog_rear_shin'
tube(p,'Rear tibia strut',(0,0,0),(0,.315,.072),.035,core,10)
tube(p,'Rear metatarsal strut',(0,.315,.072),(0,.47,0),.028,metal,10)
tube(p,'Rear hock pin',(-.043,.315,.072),(.043,.315,.072),.046,core,10)
tube(p,'Rear hock bright rim',(.043,.315,.072),(.051,.315,.072),.036,chrome,10)
tube(p,'Rear tibia armor',(.013,.036,.008),(.013,.265,.063),.037,fawn,10)
tube(p,'Rear metatarsal armor',(0,.351,.055),(0,.435,.018),.030,fawn,8)

p='dog_joint'
tube(p,'Sealed joint motor',(-.047,0,0),(.047,0,0),.061,core,12)
tube(p,'Burnished outer bearing ring',(.047,0,0),(.054,0,0),.055,chrome,12)
tube(p,'Sealed amber inner ring',(.054,0,0),(.058,0,0),.047,ochre,12)
tube(p,'Dark integrated hub cover',(.058,0,0),(.073,0,0),.044,carbon,12)
tube(p,'Central cap',(.073,0,0),(.079,0,0),.020,metal,8)

p='dog_foot'
loft(p,'Wide rubber traction paw',[(-.078,.037,.028),(-.049,.056,.045),(.044,.055,.045),(.078,.038,.028)],rubber,12)
tube(p,'Dark ankle isolator',(0,0,.015),(0,0,.067),.033,core,10)
box(p,'Upper paw protective bridge',(0,.005,.033),(.086,.065,.027),.009,metal)
for x in (-.033,0,.033): box(p,'Independent armored toe plate',(x,.052,.008),(.027,.050,.034),.004,fawn)
# Purposeful articulated crawler: elongated cream panels, scalloped bellows,
# exposed mechanical joints, recessed dark side panel and narrow amber seam.
p='snake_link'
loft(p,'Corrugated black bellows along spine',
    [(-.125,.055,.055),(-.116,.073,.070),(-.106,.052,.052),(-.096,.073,.070),(-.085,.054,.054),
     (.085,.054,.054),(.096,.073,.070),(.106,.052,.052),(.116,.073,.070),(.125,.055,.055)],core,8)
loft(p,'Faceted ceramic-coated armor',[(-.085,.075,.063),(-.063,.106,.080),(.063,.106,.080),(.085,.076,.064)],cream,8,(0,0,.009),False)
tube(p,'Narrow amber service collar',(0,-.082,0),(0,-.076,0),.083,ochre,6)
# Compact faceted traction pod, with unchanged -0.157m contact envelope.
loft(p,'Lower traction pod',[(-.048,.054,.050),(.048,.054,.050)],rubber,8,(0,0,-.107),False)
for sign in (-1,1):
    box(p,'Inset dark service panel',(sign*.098,0,.012),(.018,.086,.054),0,carbon)
box(p,'Protected top cable run',(0,0,.091),(.023,.11,.016),0,core)
p='snake_head'
loft(p,'Faceted armored inspection hull',[(-.139,.077,.063),(-.094,.108,.080),(.075,.116,.085),(.139,.083,.064)],cream,8,(0,0,.013),False)
box(p,'Charcoal top protection',(0,-.007,.095),(.139,.22,.040),.016,core)
box(p,'Protective lower skid',(0,-.025,-.058),(.18,.22,.056),.014,core)
box(p,'Flush dark optical face',(0,.143,.020),(.157,.015,.075),.010,core)
tube(p,'Recessed single optical bezel',(0,.150,.021),(0,.171,.021),.032,chrome,12)
tube(p,'Primary inspection lens',(0,.171,.021),(0,.176,.021),.024,glass,12)
for sign in (-1,1):
    box(p,'Small pale identification strip',(sign*.059,.154,.016),(.025,.012,.017),.004,cream)
    box(p,'Amber side witness stripe',(sign*.109,-.045,.030),(.008,.012,.07),0,ochre)
# Independent German Shepherd morphology reuses the canine engineering parts,
# not the Malinois artifact on disk. Breed selection changes the original
# Blender source meshes only in this explicit generation mode.
if shepherd:
    # Broad, lower, more substantial German Shepherd chest/abdomen.
    # The black saddle is an independent shell and lateral plates, not a
    # mere recolor of the lean Malinois silhouette.
    p='dog_body'
    for ob in list(parts[p]):
        if any(key in ob.name for key in ('Dark structural chest and tucked waist','Fawn armored dorsal shell',
                'Tucked midbody armor','Rear haunch armor','Tapered midbody','Reinforced graphite dorsal spine')):
            parts[p].remove(ob);bpy.data.objects.remove(ob,do_unlink=True)
    profile(p,'Shepherd broad structural chest and deep abdomen',[
        (-.56,.152,.093,.008),(-.43,.184,.126,.018),(-.18,.155,.128,.024),
        (.10,.213,.221,-.026),(.37,.218,.244,-.023),(.53,.156,.151,.004)],core,12,.006)
    profile(p,'Long charcoal saddle shell',[(-.56,.141,.052,.069),(-.40,.183,.072,.093),
        (-.12,.173,.067,.121),(.16,.203,.087,.132),(.40,.208,.082,.145),(.52,.127,.046,.092)],carbon,12,.006)
    # A deeper, fuller under-chest and abdomen combine with broad haunch
    # armor; retain a modest rising belly, not a cylindrical enclosure.
    for sign in (-1,1):
        side_panel(p,'Shepherd lower fawn breast and belly',sign,[(.46,-.10,.168),(.33,-.23,.145),
            (.12,-.22,.159),(-.10,-.125,.154),(-.30,-.080,.144),(-.31,-.012,.161),
            (.12,.02,.218),(.39,.02,.222)],fawn,.017,0)
        side_panel(p,'Shepherd broad upper saddle flank',sign,[(-.55,.027,.156),(-.46,.114,.194),(-.22,.157,.182),
            (.16,.206,.186),(.33,.155,.213),(.31,.065,.224),(.08,-.028,.215),(-.28,-.034,.177),(-.49,-.03,.181)],carbon,.018,0)
        side_panel(p,'Shepherd prominent rear haunch shoulder',sign,[(-.55,-.065,.194),(-.48,.116,.201),
            (-.32,.135,.177),(-.245,.052,.176),(-.28,-.063,.196),(-.43,-.146,.187),(-.53,-.118,.193)],fawn,.017,0)
        side_panel(p,'Lower saddle seam plate',sign,[(-.30,-.036,.183),(-.12,-.052,.19),(.07,-.011,.221),
            (.08,.016,.225),(-.12,-.021,.195)],metal,.008,0)
        box(p,'Discrete saddle status lamp',(sign*.227,.065,.022),(.008,.050,.012),.002,indicator)
    # Genuine broad segmented tail blades following an extended low curve.
    p='dog_tail'
    for ob in list(parts[p]):bpy.data.objects.remove(ob,do_unlink=True)
    parts[p]=[]
    nodes=[Vector((0,0,0)),Vector((0,-.095,-.045)),Vector((0,-.19,-.125)),
        Vector((0,-.266,-.225)),Vector((0,-.314,-.337)),Vector((0,-.35,-.449)),Vector((0,-.365,-.53))]
    widths=[.081,.077,.067,.055,.044,.030]
    for i,(a,b) in enumerate(zip(nodes,nodes[1:])):
        width=widths[i];axis=b-a;center=(a+b)/2
        tube(p,'Long tail protected center '+str(i),a,b,width*.48,core,8)
        tube(p,'Tail blade core '+str(i),a+axis*.09,b-axis*.10,width*.72,fawn if i<3 else core,10)
        normal=Vector((0,-axis.z,axis.y)).normalized()
        for sign in (-1,1):
            points=[(v.y,v.z,width*.74) for v in (a+axis*.10+normal*width*.54,center+normal*width*.82,
                b-axis*.10+normal*width*.45,b-axis*.10-normal*width*.45,center-normal*width*.72,a+axis*.10-normal*width*.48)]
            side_panel(p,'Broad mechanical tail blade '+str(i),sign,points,carbon,.008,0)
        tube(p,'Tail hinge '+str(i),(-width*.7,a.y,a.z),(width*.7,a.y,a.z),width*.46,metal,8)
    # Wider/deeper thorax, longer back, modest croup taper; robust mechanical
    # head with compact erect fins, thicker limb guards and longer tail.
    transforms={
        'dog_body':Matrix(((1.27,0,0,0),(0,1.25,0,0),(0,.055,1.09,0),(0,0,0,1))),
        'dog_neck':Matrix.Diagonal((1.26,1.08,1.25,1)),
        'dog_head':Matrix.Diagonal((1.32,1.10,1.12,1)),
        'dog_tail':Matrix.Diagonal((1.32,1.12,1.05,1)),
        'dog_thigh':Matrix.Diagonal((1.25,1,1.24,1)),
        'dog_rear_thigh':Matrix.Diagonal((1.31,1,1.27,1)),
        'dog_shin':Matrix.Diagonal((1.18,1,1.18,1)),
        'dog_rear_shin':Matrix.Diagonal((1.16,1,1.16,1)),
        'dog_joint':Matrix.Diagonal((1.15,1.15,1.15,1)),
        'dog_foot':Matrix.Diagonal((1.23,1.17,1,1)),
    }
    bpy.context.view_layer.update()
    for part,objects in list(parts.items()):
        if part.startswith('snake_'):
            for ob in objects:bpy.data.objects.remove(ob,do_unlink=True)
            del parts[part]
            continue
        for ob in objects:
            transform=transforms[part]
            if part=='dog_head' and 'Upright directional fin' in ob.name:
                # Compact upright ears; keep hinge/base, shorten tip.
                transform=transform@Matrix.Translation((0,0,.084))@Matrix.Diagonal((1,1,.76,1))@Matrix.Translation((0,0,-.084))
            if part=='dog_head' and ('muzzle' in ob.name or 'Optical bearing' in ob.name or 'Recessed aperture' in ob.name or
                    'Recessed optical mask' in ob.name or 'Short optical anti-glare brow' in ob.name):
                transform=Matrix.Diagonal((1.34,1.19,1.10,1))
            if part=='dog_body' and ('Fawn armored dorsal shell' in ob.name or 'Tucked midbody armor' in ob.name):
                ob.data.materials[0]=carbon if 'dorsal' in ob.name else core
            if part=='dog_head' and 'Faceted fawn skull' in ob.name:
                ob.data.materials[0]=shell
            # Work in authored part coordinates while retaining editable meshes.
            world=ob.matrix_world.copy()
            ob.data.transform(transform@world)
            ob.matrix_world=Matrix.Identity(4)
            # Deformation can make former nonplanar tiny bevel corners fragile.
            # Keep the major armor relief and eliminate only problematic microbevels
            # if validation identifies them rather than hiding bad triangles.
# Export exact shader node inputs. Base RGB is additionally the unique palette key
# carried by mesh vertices; no extra vertex attribute is required.
palette=[]
# Surface-finish recipe: mode 0 matte grain, 1 satin longitudinal brush,
# 2 carbon visual weave, 3 polished bearing, 4 optical glazing.
# Parameters are illustrative engineered finishes, not measured lab data.
finishes={
    shell:(1,.045,.045,.065), core:(0,.025,.055,.045), ochre:(0,.025,.050,.055),
    metal:(1,.055,.038,.040), rubber:(0,.02,.04,.075), glass:(4,0,0,0),
    blue:(0,.015,.03,.025), cream:(0,.025,.045,.050), chrome:(3,.015,.015,.012),
    carbon:(2,.10,.075,.035), fawn:(0,.025,.045,.050), indicator:(4,0,0,0)
}
for m,(mode,grain,roughVar,dust) in finishes.items():
    p=m.node_tree.nodes.get('Principled BSDF')
    assert tuple(m.diffuse_color[:3])==tuple(p.inputs['Base Color'].default_value[:3])
    m['finish_mode']=mode; m['grain_contrast']=grain; m['roughness_variation']=roughVar; m['dust_max']=dust
    palette.append(dict(name=m.name,base=list(m.diffuse_color[:3]),
        metallic=p.inputs['Metallic'].default_value,roughness=p.inputs['Roughness'].default_value,
        finish=mode,grain=grain,roughVariation=roughVar,dustMax=dust,emission=p.inputs["Emission Strength"].default_value))
if not shepherd:(root/'material-palette.json').write_text(json.dumps(palette,indent=2)+'\n',encoding='utf-8')
# Bake each part from evaluated Blender objects. Engine X,Y,Z = Blender X,Z,Y,
# a reflection, therefore reverse triangle winding. Material base colors only.
graph=bpy.context.evaluated_depsgraph_get()
with (root/('german-shepherd-parts.bin' if shepherd else 'robot-parts.bin')).open('wb') as f:
    f.write(b'FRB1');f.write(struct.pack('<I',len(parts)))
    for name,objects in parts.items():
        data=[]
        for ob in objects:
            ev=ob.evaluated_get(graph);me=ev.to_mesh();me.calc_loop_triangles()
            bad=0; tiny=0
            for tri in me.loop_triangles:
                coords=[ev.matrix_world@me.vertices[me.loops[li].vertex_index].co for li in tri.loops]
                ns=[(ev.matrix_world.to_3x3().inverted().transposed()@me.corner_normals[li].vector).normalized() for li in tri.loops]
                cross=(coords[1]-coords[0]).cross(coords[2]-coords[0])
                if cross.dot(ns[0]+ns[1]+ns[2])<=0: bad+=1
                if cross.length_squared<1e-14: tiny+=1
                col=me.materials[tri.material_index].diffuse_color[:3]
                for li in (tri.loops[0],tri.loops[2],tri.loops[1]):
                    v=me.vertices[me.loops[li].vertex_index]
                    pos=ev.matrix_world@v.co
                    norm=(ev.matrix_world.to_3x3().inverted().transposed()@me.corner_normals[li].vector).normalized()
                    data.append((pos.x,pos.z,pos.y,norm.x,norm.z,norm.y,*col))
            if bad: raise ValueError(f"Invalid evaluated winding {ob.name}: {bad} triangles")
            ev.to_mesh_clear()
        encoded=name.encode('ascii');f.write(struct.pack('<I',len(encoded)));f.write(encoded);f.write(struct.pack('<I',len(data)))
        for v in data:f.write(struct.pack('<9f',*v))
        print(name,len(data))
# Arrange editable part collections as an exploded engineering sheet, AFTER bake.
for i,(name,objects) in enumerate(parts.items()):
    collection=bpy.data.collections.new(name);bpy.context.scene.collection.children.link(collection)
    for ob in objects:
        for old in list(ob.users_collection):old.objects.unlink(ob)
        collection.objects.link(ob);ob.location.x+=(i%4)*1.4;ob.location.y-=(i//4)*1.5
bpy.ops.wm.save_as_mainfile(filepath=str(root/('german-shepherd.blend' if shepherd else 'fictional-robots.blend')),compress=True)
