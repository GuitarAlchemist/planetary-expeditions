"""Independent samples from the pinned GLB and local raw arrays; no Blender/GPU.
Tests actual color-space, channels, scaled tangent normals, mips and geometry.
Mutants are memory-only copies, never modified source/derived files.
"""
import argparse
import hashlib
import io
import json
import math
import random
import struct
from pathlib import Path

import numpy as np
from PIL import Image


def digest(blob):
    return hashlib.sha256(blob).hexdigest()


def verify(source, legacy, out):
    blob=source.read_bytes()
    assert digest(blob)=="10db7c03a5e63a5a3b3e7baa6243aa4918ba045fa8ff0a731d0217491adc727f"
    n=struct.unpack_from("<I",blob,12)[0]
    g=json.loads(blob[20:20+n])
    raw=blob[n+28:]
    receipt=json.loads((out/"perseverance-wheel-materials.json").read_text(encoding="utf-8"))
    assert receipt["sourceSha256"]==digest(blob)
    arrays={kind:(out/f"perseverance-wheel-{kind}.rgba").read_bytes() for kind in ("base","mr","normal")}
    for kind,data in arrays.items():
        assert len(data)==1398096 and digest(data)==receipt["files"][f"perseverance-wheel-{kind}.rgba"]
    # Explicit original extension image IDs, independent of the bake's texture routing.
    images={}
    for image_id in (28,26):
        info=g["images"][image_id]; v=g["bufferViews"][info["bufferView"]]
        offset=v.get("byteOffset",0); encoded=raw[offset:offset+v["byteLength"]]
        images[image_id]=np.array(Image.open(io.BytesIO(encoded)).convert("RGB"),dtype=np.float64)/255.0
    # Scalar reference sRGB transfer, then arithmetic mip average in linear light.
    decode=lambda s:s/12.92 if s<=.04045 else ((s+.055)/1.055)**2.4
    encode=lambda l:12.92*l if l<=.0031308 else 1.055*max(l,0)**(1/2.4)-.055
    byte=lambda v:min(255,max(0,round(v*255)))
    decode_map=np.array([decode(i/255) for i in range(256)])
    hub_linear=decode_map[np.rint(images[28]*255).astype(int)]
    hub_raw_norm=images[26]*2-1
    hub_scaled=hub_raw_norm*np.array([.6,.6,1])
    factors=[g["materials"][i]["pbrMetallicRoughness"] for i in (3,12,26)]
    expected_counts=[23616,43200,1200]
    assert all(p.get("metallicFactor",1)==1 for p in factors)
    def expected(kind,layer,level,x,y,normal_scaled=True):
        scale=1<<level
        if kind=="base":
            if layer<2:
                v=factors[layer]["baseColorFactor"][:3]
            elif layer==2:
                v=hub_linear[y*scale:(y+1)*scale,x*scale:(x+1)*scale].mean((0,1))
            else:
                v=[decode(128/255)]*3
            return [byte(encode(s)) for s in v]+[255]
        if kind=="mr":
            return [255,byte(factors[layer]["roughnessFactor"]),255,255] if layer<3 else [255,64,192,255]
        norm=(hub_scaled if normal_scaled else hub_raw_norm)[y*scale:(y+1)*scale,x*scale:(x+1)*scale].mean((0,1)) if layer==2 else (0,0,1)
        length=math.sqrt(sum(float(c)**2 for c in norm))
        return [byte(.5+.5*c/max(length,1e-7)) for c in norm]+[255]
    def offset(layer,level,x,y):
        edge=256>>level
        return sum(16*(256>>k)**2 for k in range(level))+4*(layer*edge*edge+y*edge+x)
    samples=[]
    rng=random.Random(44)
    for kind in arrays:
        for layer in range(4):
            for level in range(9):
                edge=256>>level
                for x,y in [(0,0),(edge-1,edge-1),(edge//2,edge//2)]+[(rng.randrange(edge),rng.randrange(edge)) for _ in range(5)]:
                    samples.append((kind,layer,level,x,y))
    def first_failure(payload):
        for kind,layer,level,x,y in samples:
            at=offset(layer,level,x,y)
            actual=payload[kind][at:at+4]
            want=expected(kind,layer,level,x,y)
            if max(abs(a-b) for a,b in zip(actual,want))>1:
                return f"{kind} layer {layer} mip {level} ({x},{y}): {list(actual)} != {want}"
        return None
    assert first_failure(arrays) is None,first_failure(arrays)
    print(f"PASS {len(samples)} independent source/mip samples; tolerance one UNORM code")
    def mutant(kind,layer,level,x,y,replacement,label):
        alt=dict(arrays); raw=bytearray(alt[kind]); at=offset(layer,level,x,y); raw[at:at+4]=bytes(replacement); alt[kind]=raw
        error=first_failure(alt)
        assert error is not None,label
        print(f"PASS mutation {label} detected: {error}")
    mutant("mr",0,0,0,0,[255,255,byte(factors[0]["roughnessFactor"]),255],"swapped roughness and metal")
    mutant("base",1,0,0,0,[byte(v) for v in factors[1]["baseColorFactor"][:3]]+[255],"linear color incorrectly sent as sRGB")
    normal_sample=next((x,y) for kind,layer,level,x,y in samples if kind=="normal" and layer==2 and level==0 and
                       max(abs(a-b) for a,b in zip(expected("normal",2,0,x,y),expected("normal",2,0,x,y,False)))>2)
    x,y=normal_sample
    mutant("normal",2,0,x,y,expected("normal",2,0,x,y,False),"missing source tangent normal scale")

    old=legacy.read_bytes(); new=(out/"perseverance-pbr-wheels.f32").read_bytes()
    assert digest(old)==receipt["legacyWheelSha256"] and digest(new)==receipt["geometrySha256"]
    a=np.frombuffer(old,dtype="<u4").reshape(-1,9)
    b=np.frombuffer(new,dtype="<u4").reshape(-1,9)
    assert a.shape==b.shape==(204048,9) and np.array_equal(a[:,:6],b[:,:6])
    values=b.view("<f4")
    ids=values[:,8].reshape(-1,3)
    assert np.isfinite(values).all() and np.all(ids==ids[:,0,None]) and np.bincount(ids[:,0].astype(int)).tolist()==expected_counts
    hub=values.reshape(-1,3,9)[ids[:,0]==2]
    uv=hub[:,:,6:8]
    uv1=uv[:,1]-uv[:,0]; uv2=uv[:,2]-uv[:,0]
    nondegenerate=np.abs(uv1[:,0]*uv2[:,1]-uv1[:,1]*uv2[:,0])>1e-10
    assert nondegenerate.all()
    # Original source triangles by primitive, independent of Blender material indexing.
    wheel=next(n["mesh"] for n in g["nodes"] if n.get("name")=="Wheels_objs")
    counts={p["material"]:g["accessors"][p["indices"]]["count"]//3 for p in g["meshes"][wheel]["primitives"]}
    assert [counts[i] for i in (3,12,26)]==expected_counts
    print(f"PASS all {len(values)} position/normal words/order preserved; flat source IDs {expected_counts}; all {len(hub)} hub UV triangles nondegenerate")
    print("PASS manifest SHA256 "+digest((out/"perseverance-wheel-materials.json").read_bytes()))


if __name__=="__main__":
    cli=argparse.ArgumentParser()
    cli.add_argument("source",type=Path);cli.add_argument("legacy",type=Path);cli.add_argument("out",type=Path)
    args=cli.parse_args();verify(args.source,args.legacy,args.out)
