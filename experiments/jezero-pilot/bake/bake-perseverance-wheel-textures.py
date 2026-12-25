"""Offline, pinned source GLB -> four 256px material layers (3 real, one probe).

Adapted from the existing Ingenuity bake. No new assets are downloaded.
The linear factors are from the NASA 3D asset, not calibrated Martian
reflectance. Derived data stays in the separate local output folder.
"""
import argparse
import hashlib
import io
import json
import struct
from pathlib import Path

import numpy as np
from PIL import Image

SOURCE_SHA = "10db7c03a5e63a5a3b3e7baa6243aa4918ba045fa8ff0a731d0217491adc727f"
SIZE = 256
MATERIALS = (3, 12, 26)
NAMES = ("aluminum", "aluminum_black", "hub")


def bake(source, out):
    blob = source.read_bytes()
    assert hashlib.sha256(blob).hexdigest() == SOURCE_SHA, "wrong pinned NASA model"
    magic, version, total, length, kind = struct.unpack_from("<4s4I", blob)
    assert magic == b"glTF" and version == 2 and total == len(blob) and kind == 0x4e4f534a
    meta = json.loads(blob[20:20+length])
    raw = blob[28+length:]
    assert [meta["materials"][i]["name"] for i in MATERIALS] == list(NAMES)
    mesh = next(n["mesh"] for n in meta["nodes"] if n.get("name") == "Wheels_objs")
    primitives = meta["meshes"][mesh]["primitives"]
    assert {p["material"] for p in primitives} == set(MATERIALS)
    assert all("TEXCOORD_0" in p["attributes"] for p in primitives)
    assert sum(meta["accessors"][p["indices"]]["count"]//3 for p in primitives) == 68016
    assert not out.exists(), "fresh local output required"
    out.mkdir(parents=True)
    image_sources = {}

    def image(ref, default, purpose):
        if ref is None:
            return np.broadcast_to(np.array(default, np.float32), (SIZE,SIZE,3)).copy()
        assert ref.get("texCoord", 0) == 0 and "extensions" not in ref
        tex = meta["textures"][ref["index"]]
        sampler = meta["samplers"][tex["sampler"]]
        assert sampler.get("wrapS",10497) == sampler.get("wrapT",10497) == 10497
        assert sampler["magFilter"] == 9729 and sampler["minFilter"] == 9987
        image_id = tex.get("extensions",{}).get("EXT_texture_webp",{}).get("source",tex["source"])
        info = meta["images"][image_id]
        view = meta["bufferViews"][info["bufferView"]]
        off = view.get("byteOffset",0)
        encoded = raw[off:off+view["byteLength"]]
        picture = Image.open(io.BytesIO(encoded)).convert("RGB")
        assert picture.size == (SIZE,SIZE), "the native hub maps are 256 px"
        image_sources[str(ref["index"])] = {"image":image_id,"name":info["name"],"sha256":hashlib.sha256(encoded).hexdigest()}
        sample = np.array(picture,dtype=np.float32)/255
        return linear(sample) if purpose=="base" else sample

    layers = [[],[],[]]
    source_materials = []
    for i in MATERIALS:
        m = meta["materials"][i]
        p = m.get("pbrMetallicRoughness",{})
        assert m.get("alphaMode","OPAQUE")=="OPAQUE" and not m.get("extensions")
        base = image(p.get("baseColorTexture"),[1,1,1],"base") * np.array(p.get("baseColorFactor",[1,1,1,1])[:3])
        mr = image(p.get("metallicRoughnessTexture"),[1,1,1],"data")
        mr[:,:,0] = 1
        mr[:,:,1] *= p.get("roughnessFactor",1.)
        mr[:,:,2] *= p.get("metallicFactor",1.)
        normal = np.zeros((SIZE,SIZE,3),np.float32)
        normal[:,:,2] = 1
        if ref := m.get("normalTexture"):
            normal = image(ref,[.5,.5,1],"data")*2-1
            normal[:,:,:2] *= ref.get("scale",1.)
        for dest, value in zip(layers,(base,mr,normal)):
            dest.append(value)
        source_materials.append({"sourceId":i,"name":m["name"],"pbrMetallicRoughness":p,"normalTexture":m.get("normalTexture")})

    for dest, value in zip(layers,(linear(np.array([128,128,128])/255),[1,64/255,192/255],[0,0,1])):
        dest.append(np.broadcast_to(value,(SIZE,SIZE,3)).copy())
    files = {}
    for name, column in zip(("base","mr","normal"),layers):
        a = np.stack(column)
        path = out/f"perseverance-wheel-{name}.rgba"
        with path.open("wb") as f:
            while True:
                if name=="base":
                    rgb=pack(srgb(a))
                elif name=="normal":
                    rgb=pack(.5+.5*a/np.maximum(np.linalg.norm(a,axis=3,keepdims=True),1e-7))
                else:
                    rgb=pack(a)
                alpha=np.full((*rgb.shape[:3],1),255,np.uint8)
                f.write(np.concatenate((rgb,alpha),axis=3).tobytes())
                if a.shape[1]==1: break
                n,t,_,_=a.shape
                a=a.reshape(n,t//2,2,t//2,2,3).mean(axis=(2,4))
        files[path.name]=hashlib.sha256(path.read_bytes()).hexdigest()
    (out/"perseverance-wheel-materials.json").write_text(json.dumps({
        "size":SIZE,"layers":4,"names":[*NAMES,"test swatch"],"sourceSha256":SOURCE_SHA,
        "sourceMaterials":source_materials,"sourceImages":image_sources,"files":files,
        "credit":"NASA/JPL-Caltech, Mars 2020 Perseverance Rover 3D model; https://science.nasa.gov/3d-resources/mars-2020-perseverance-rover/",
    },indent=2),encoding="utf-8")


def linear(s):
    return np.where(s<=.04045,s/12.92,((s+.055)/1.055)**2.4)


def srgb(l):
    return np.where(l<=.0031308,l*12.92,1.055*np.maximum(l,0)**(1/2.4)-.055)


def pack(x):
    return np.clip(np.rint(x*255),0,255).astype(np.uint8)


if __name__ == "__main__":
    cli=argparse.ArgumentParser()
    cli.add_argument("source",type=Path)
    cli.add_argument("out",type=Path)
    args=cli.parse_args()
    bake(args.source,args.out)
