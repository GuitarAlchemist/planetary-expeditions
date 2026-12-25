"""Pinned NASA Body mesh's six opaque materials only, native albedo atlas.
Use the wheel bake's color transfer/packing. All six source materials
are dielectric and have no normal or metallic-roughness map."""
import argparse, hashlib, io, json, runpy, struct
from pathlib import Path
import numpy as np
from PIL import Image

maths=runpy.run_path(str(Path(__file__).with_name("bake-perseverance-wheel-textures.py")))
linear,srgb,pack=[maths[k] for k in ("linear","srgb","pack")]
SOURCE_SHA=maths["SOURCE_SHA"]
IDS=(0,1,8,20,21,22)
NAMES=("mars_2020_03","paint_white_base","mars_2020_02","mars_2020_01","mars_2020_04","mars_2020_04_aluminum_r")
COUNTS=[295,40,411,947,336,756]
SIZE=1024

def bake(source,out):
    blob=source.read_bytes()
    assert hashlib.sha256(blob).hexdigest()==SOURCE_SHA
    magic,version,total,n,kind=struct.unpack_from("<4s4I",blob)
    assert magic==b"glTF" and version==2 and total==len(blob) and kind==0x4e4f534a
    meta=json.loads(blob[20:20+n]);raw=blob[28+n:]
    mesh=next(node["mesh"] for node in meta["nodes"] if node.get("name")=="Body")
    primitives=meta["meshes"][mesh]["primitives"]
    counts={p["material"]:meta["accessors"][p["indices"]]["count"]//3 for p in primitives}
    assert [counts[i] for i in IDS]==COUNTS and set(counts)==set(IDS)
    assert all("TEXCOORD_0" in p["attributes"] for p in primitives)
    assert not out.exists(),"fresh body output required"
    out.mkdir(parents=True)
    source_images={}
    base=[];mr=[];norm=[]
    materials=[]
    for i,name in zip(IDS,NAMES):
        m=meta["materials"][i];p=m["pbrMetallicRoughness"]
        assert m["name"]==name and m.get("alphaMode","OPAQUE")=="OPAQUE" and not m.get("extensions")
        assert p.get("metallicFactor")==0 and not p.get("metallicRoughnessTexture") and not m.get("normalTexture")
        factor=np.array(p.get("baseColorFactor",[1,1,1,1])[:3],dtype=np.float32)
        if ref:=p.get("baseColorTexture"):
            assert ref.get("texCoord",0)==0 and "extensions" not in ref
            tex=meta["textures"][ref["index"]]
            sampler=meta["samplers"][tex["sampler"]]
            assert sampler.get("wrapS",10497)==sampler.get("wrapT",10497)==10497
            assert sampler["magFilter"]==9729 and sampler["minFilter"]==9987
            source_id=tex.get("extensions",{}).get("EXT_texture_webp",{}).get("source",tex["source"])
            info=meta["images"][source_id];view=meta["bufferViews"][info["bufferView"]]
            off=view.get("byteOffset",0);encoded=raw[off:off+view["byteLength"]]
            picture=Image.open(io.BytesIO(encoded)).convert("RGB")
            assert picture.size==(SIZE,SIZE)
            base.append(linear(np.asarray(picture,dtype=np.float32)/255)*factor)
            source_images[str(i)]={"texture":ref["index"],"image":source_id,"name":info["name"],"sha256":hashlib.sha256(encoded).hexdigest()}
        else:
            base.append(np.broadcast_to(factor,(SIZE,SIZE,3)).copy())
        # Two-pixel constant data arrays: no invented 1024px roughness or normal maps.
        mr.append(np.broadcast_to([1,p.get("roughnessFactor",1.),0],(2,2,3)).copy())
        norm.append(np.broadcast_to([.5,.5,1],(2,2,3)).copy())
        materials.append({"id":i,"name":name,"pbrMetallicRoughness":p})
    files={}
    for name,column in zip(("base","mr","normal"),(base,mr,norm)):
        a=np.stack(column)
        path=out/f"perseverance-body-{name}.rgba"
        with path.open("wb") as f:
            while True:
                rgb=pack(srgb(a) if name=="base" else a)
                f.write(np.concatenate((rgb,np.full((*rgb.shape[:3],1),255,np.uint8)),axis=3).tobytes())
                if a.shape[1]==1:break
                count,t,_,_=a.shape
                a=a.reshape(count,t//2,2,t//2,2,3).mean(axis=(2,4))
        files[path.name]=hashlib.sha256(path.read_bytes()).hexdigest()
    (out/"perseverance-body-materials.json").write_text(json.dumps({
        "size":SIZE,"dataSize":2,"layers":len(IDS),"names":list(NAMES),"sourceSha256":SOURCE_SHA,
        "sourceMaterials":materials,"sourceImages":source_images,"files":files,"triangleCounts":COUNTS,
        "credit":"NASA/JPL-Caltech, Mars 2020 Perseverance Rover 3D model; https://science.nasa.gov/3d-resources/mars-2020-perseverance-rover/",
    },indent=2),encoding="utf-8")
    print("PASS six exact source Body materials; five native 1024px maps, zero source normal/MR textures.")

if __name__=="__main__":
    cli=argparse.ArgumentParser();cli.add_argument("source",type=Path);cli.add_argument("out",type=Path)
    args=cli.parse_args();bake(args.source,args.out)
