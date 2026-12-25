"""Independent source/texture/geometry check. Negative data witnesses are
in-memory copies; no source or local derived file is mutated."""
import argparse, hashlib, io, json, random, struct
from pathlib import Path
import numpy as np
from PIL import Image

def digest(b):return hashlib.sha256(b).hexdigest()
def verify(source,legacy,out):
    blob=source.read_bytes()
    assert digest(blob)=="10db7c03a5e63a5a3b3e7baa6243aa4918ba045fa8ff0a731d0217491adc727f"
    n=struct.unpack_from("<I",blob,12)[0];g=json.loads(blob[20:20+n]);raw=blob[n+28:]
    manifest=json.loads((out/"perseverance-body-materials.json").read_text(encoding="utf-8"))
    assert manifest["sourceSha256"]==digest(blob)
    ids=[0,1,8,20,21,22];expected_counts=[295,40,411,947,336,756]
    source_images=[0,None,8,4,22,22] # explicit original WebP image IDs, independent of bake routing
    decode=lambda s:s/12.92 if s<=.04045 else ((s+.055)/1.055)**2.4
    encode=lambda l:12.92*l if l<=.0031308 else 1.055*max(l,0)**(1/2.4)-.055
    byte=lambda v:min(255,max(0,round(v*255)))
    decode_map=np.array([decode(i/255) for i in range(256)])
    bases=[];roughness=[]
    for i,image_id in zip(ids,source_images):
        m=g["materials"][i];p=m["pbrMetallicRoughness"]
        assert p["metallicFactor"]==0 and "metallicRoughnessTexture" not in p and "normalTexture" not in m
        roughness.append(p.get("roughnessFactor",1))
        factor=p.get("baseColorFactor",[1,1,1,1])[:3]
        if image_id is None:bases.append(factor);continue
        tex=g["textures"][p["baseColorTexture"]["index"]]
        assert tex["extensions"]["EXT_texture_webp"]["source"]==image_id
        info=g["images"][image_id];v=g["bufferViews"][info["bufferView"]]
        off=v.get("byteOffset",0);encoded=raw[off:off+v["byteLength"]]
        assert digest(encoded)==manifest["sourceImages"][str(i)]["sha256"]
        pixels=np.asarray(Image.open(io.BytesIO(encoded)).convert("RGB"))
        bases.append(decode_map[pixels]*factor)
    payload={channel:(out/f"perseverance-body-{channel}.rgba").read_bytes() for channel in ("base","mr","normal")}
    for channel,size in (("base",33554424),("mr",120),("normal",120)):
        assert len(payload[channel])==size and digest(payload[channel])==manifest["files"][f"perseverance-body-{channel}.rgba"]
    def expected(kind,layer,level,x,y):
        if kind=="mr":return [255,byte(roughness[layer]),0,255]
        if kind=="normal":return [128,128,255,255]
        block=1<<level;src=bases[layer]
        v=src if isinstance(src,list) else src[y*block:(y+1)*block,x*block:(x+1)*block].mean((0,1))
        return [byte(encode(a)) for a in v]+[255]
    def offset(kind,layer,level,x,y):
        size=1024 if kind=="base" else 2
        e=size>>level
        return sum(24*(size>>k)**2 for k in range(level))+4*(layer*e*e+y*e+x)
    samples=[];rng=random.Random(51)
    for layer in range(6):
        for kind in payload:
            for level in range(11 if kind=="base" else 2):
                e=(1024 if kind=="base" else 2)>>level
                xy=[(0,0),(e-1,e-1),(e//2,e//2),(rng.randrange(e),rng.randrange(e))] if kind=="base" else [(x,y) for x in range(e) for y in range(e)]
                samples.extend((kind,layer,level,x,y) for x,y in xy)
    # Cache independent expectations once to avoid re-reading huge atlas blocks for every mutant.
    reference=[(kind,offset(kind,layer,level,x,y),expected(kind,layer,level,x,y),layer,level,x,y) for kind,layer,level,x,y in samples]
    def first_failure(arrays):
        for kind,at,want,layer,level,x,y in reference:
            actual=arrays[kind][at:at+4]
            if max(abs(a-b) for a,b in zip(actual,want))>1:return f"{kind} layer {layer} mip {level} ({x},{y}): {list(actual)} != {want}"
        return None
    assert first_failure(payload) is None,first_failure(payload)
    print(f"PASS {len(samples)} independent source/mip/channel samples including every MR and neutral texel")
    def mutate(kind,layer,replacement,reason):
        a=dict(payload);copy=bytearray(a[kind]);at=offset(kind,layer,0,0,0);copy[at:at+4]=bytes(replacement);a[kind]=copy
        failure=first_failure(a);assert failure,reason;print(f"PASS {reason} mutation caught: {failure}")
    mutate("base",1,[byte(x) for x in bases[1]]+[255],"linear factor encoded as sRGB bytes")
    mutate("mr",5,[255,byte(.5),0,255],"missing glTF default roughness=1")
    mutate("mr",0,[255,byte(roughness[0]),255,255],"invented metallic Body")
    # Base atlas identity: choose a source texel where a wrong original layer differs.
    candidate=next((r for r in reference if r[0]=="base" and r[3]==0 and r[4]==0 and max(abs(a-b) for a,b in zip(r[2],expected("base",3,0,r[5],r[6])))>2))
    _,at,want,layer,level,x,y=candidate
    a=dict(payload);copy=bytearray(a["base"]);copy[at:at+4]=bytes(expected("base",3,level,x,y));a["base"]=copy
    assert first_failure(a);print("PASS wrong original atlas mutation caught:",first_failure(a))
    old=legacy.read_bytes();new=(out/"perseverance-pbr-body.f32").read_bytes()
    assert digest(old)==manifest["legacyBodySha256"] and digest(new)==manifest["geometrySha256"]
    a=np.frombuffer(old,dtype="<u4").reshape(-1,9);b=np.frombuffer(new,dtype="<u4").reshape(-1,9)
    start=manifest["firstVertex"]
    assert start==39945 and len(b)==8355 and np.array_equal(a[start:start+len(b),:6],b[:,:6])
    values=b.view("<f4");layers=values[:,8].reshape(-1,3)
    assert np.isfinite(values).all() and np.all(layers==layers[:,0,None]) and np.bincount(layers[:,0].astype(int)).tolist()==expected_counts
    mesh=next(node["mesh"] for node in g["nodes"] if node.get("name")=="Body")
    counts={p["material"]:g["accessors"][p["indices"]]["count"]//3 for p in g["meshes"][mesh]["primitives"]}
    assert [counts[i] for i in ids]==expected_counts
    print("PASS exact Body vertex span",start,len(b),"source triangle counts",expected_counts)
    print("PASS manifest SHA256",digest((out/"perseverance-body-materials.json").read_bytes()))

if __name__=="__main__":
    cli=argparse.ArgumentParser();cli.add_argument("source",type=Path);cli.add_argument("legacy",type=Path);cli.add_argument("out",type=Path)
    args=cli.parse_args();verify(args.source,args.legacy,args.out)
