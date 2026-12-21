"""Lossless-topology conversion of two pinned NAIF Wavefront meshes to indexed floats."""
import array, collections, hashlib, json, math, pathlib, sys

base='https://naif.jpl.nasa.gov/pub/naif/MEX/kernels/dsk/'
entries=[
 ('phobos',401,'PHOBOS_K275_DLR_V02.OBJ','64386cfd6bec67348ce1e597332bbb9295a9607805fdaa377e174c471e9bd1ec','Willner et al. (DLR), Mars Express HRSC stereo-derived shape'),
 ('deimos',402,'DEIMOS_K005_THO_V02.OBJ','6a6159393c27be5b9b7d39c8ce9966cc949cd2a4184f867ea49313e0484f95fd','Peter Thomas, Viking Orbiter image-derived shape (ESA SPICE/NAIF archive)')]
def little(values,kind):
    a=array.array(kind,values)
    assert a.itemsize==4
    if sys.byteorder!='little':a.byteswap()
    return a.tobytes()
def cross(a,b):
    x,y,z=a; i,j,k=b
    return y*k-z*j,z*i-x*k,x*j-y*i
def sub(a,b):return tuple(x-y for x,y in zip(a,b))
def dot(a,b):return sum(x*y for x,y in zip(a,b))
def file(p,b):
    pathlib.Path(p).write_bytes(b)
    return {'path':p,'bytes':len(b),'sha256':hashlib.sha256(b).hexdigest()}
manifest={'schema':'jezero.measured-moon-shapes.v1','vertices':'float32 little endian xyz, source origin and source axis order; divide kilometres by equivalent volume radius','faces':'uint32 little endian zero-based indices, xyz triangle vertex order; outward winding','bodies':{}}
for label,body,name,want,credit in entries:
    raw=pathlib.Path(name).read_bytes()
    assert hashlib.sha256(raw).hexdigest()==want
    vertices=[]; facets=[]
    for line in raw.decode('ascii').splitlines():
        row=line.split()
        if not row or row[0].startswith('#'):continue
        assert len(row)==4,row
        if row[0]=='v':vertices.append(tuple(map(float,row[1:])))
        elif row[0]=='f':facets.append(tuple(int(x)-1 for x in row[1:]))
        else:raise ValueError(row[0])
    assert vertices and facets and all(math.isfinite(x) for p in vertices for x in p)
    edges=collections.Counter()
    directed=collections.Counter()
    terms=[]
    for i,j,k in facets:
        assert len({i,j,k})==3 and all(0<=n<len(vertices) for n in (i,j,k))
        a,b,c=vertices[i],vertices[j],vertices[k]
        normal=cross(sub(b,a),sub(c,a))
        assert dot(normal,normal)>0
        terms.append(dot(a,cross(b,c))/6)
        for n,m in ((i,j),(j,k),(k,i)):
            edges[tuple(sorted((n,m)))]+=1
            directed[(n,m)]+=1
    assert set(edges.values())=={2},collections.Counter(edges.values())
    assert all(directed[(i,j)]==directed[(j,i)]==1 for i,j in edges)
    assert len(vertices)-len(edges)+len(facets)==2 # sphere topology, not sphere geometry
    volume=math.fsum(terms)
    assert volume>0
    radius=(3*volume/(4*math.pi))**(1/3)
    extents=[max(a[n] for a in vertices)-min(a[n] for a in vertices) for n in range(3)]
    radial=[math.sqrt(dot(v,v)) for v in vertices]
    assert max(extents)/min(extents)>1.15
    output=manifest['bodies'][label]=dict(naifBody=body,source=base+name,sourceSha256=want,credit=credit,
        sourcePhysicalUnits='km',axisOrientation='NAIF OBJ axes as supplied; no epoch/view rotation solved by converter',
        vertexCount=len(vertices),triangleCount=len(facets),edgeCount=len(edges),volumeKm3=volume,
        volumeEquivalentRadiusKm=radius,axisAlignedDimensionsKm=extents,
        radialMinMaxKm=[min(radial),max(radial)])
    kernel=name.replace('.OBJ','.BDS')
    output['referenceFrame']='IAU_'+label.upper()
    output['companionDsk']=base+kernel
    output['axisOrientation']='IAU body-fixed axes of the pinned source. No epoch/view rotation solved by converter.'
    output['sourceUnit']='kilometre'
    output['positions']=file(label+'.xyz.f32',little((x/radius for p in vertices for x in p),'f'))
    output['triangles']=file(label+'.tri.u32',little((i for f in facets for i in f),'I'))
    print(label,output['vertexCount'],output['triangleCount'],'dims km',extents,'r',radius)
pathlib.Path('measured-moon-shapes.json').write_text(json.dumps(manifest,indent=2)+'\n',encoding='utf-8')
