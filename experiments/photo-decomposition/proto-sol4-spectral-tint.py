"""Real Vulkan Jezero terrain + existing procedural rocks: bounded spectral tint."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess

import numpy as np
from PIL import Image,ImageDraw,ImageFont

RECIPE_SHA="53d9146185a3940bcf81783cb4846110885128d78e8e35cffb35747823fa18b9"
FORMATION_SHA="276c65f25413dad7e776ce7dae7de3e5cbeaf8dca6cab2946d435a759025db01"
FAMILY=("Maaz","rock: dark natural surface")


def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()


def centers(source):
    text=source.read_text()
    values=[]
    for group,count in (("Slabs",6),("Cobbles",24)):
        block=re.search(r"private static readonly Piece\[\] "+group+r"\s*=\s*\[(.*?)\];",text,re.S)
        if not block:raise ValueError("Missing rock placements")
        rows=re.findall(r"new\(([^)]*)\)",block[1])
        if len(rows)!=count:raise ValueError("Placement count changed")
        for row in rows:
            terms=row.split(",")
            if len(terms)!=7:raise ValueError("Bad placement")
            values.append([float(t.strip().removesuffix("f")) for t in terms[:5]])
    origin=np.array([4.990911,-5.155246],dtype=np.float32)
    forward=np.array([-.7453494,-.6664091],dtype=np.float32)
    forward/=np.linalg.norm(forward)
    across=np.array([forward[1],-forward[0]],dtype=np.float32)
    output=[]
    for ahead,side,width,depth,_ in values:
        en=origin+np.float32(ahead)*forward+np.float32(side)*across
        output.append((float(en[0]),float(-en[1]),.625*float(np.hypot(width,depth))))
    return np.array(output)


def candidate_shader(original,places,factors):
    anchor="vec3 localSurface(vec3 previous, vec3 n, vec3 toSun, float visibility, float sky)"
    use="vec4 look = rockLook(worn, n, footprint3);"
    if original.count(anchor)!=1 or original.count(use)!=1:raise ValueError("Unexpected rock shader")
    format_vec=lambda arr: "vec3("+",".join(format(float(x),".9g") for x in arr)+")"
    code="const vec3 spectralPlaces[30] = vec3[30]("+",".join(map(format_vec,places))+");\n"
    code+="const vec3 spectralFactors[30] = vec3[30]("+",".join(map(format_vec,factors))+");\n"
    code+="""
vec3 referenceTint(vec3 color, vec2 p)
{
    float best = 1.0;
    int index = -1;
    for(int i=0;i<30;++i)
    {
        float d=distance(p,spectralPlaces[i].xy)/spectralPlaces[i].z;
        if(d<best) { best=d; index=i; }
    }
    if(index<0) return color;
    float w=1.0-smoothstep(0.65,1.0,best);
    const vec3 lum=vec3(0.2126,0.7152,0.0722);
    vec3 tinted=color*mix(vec3(1.0),spectralFactors[index],w);
    float before=dot(color,lum), after=dot(tinted,lum);
    return before>0.0 && after>0.0 ? tinted*(before/after) : color;
}
"""
    return original.replace(anchor,code+"\n"+anchor).replace(use,use+"\n        look.rgb=referenceTint(look.rgb,p);")


def run(out,exe,shader_file,source,mode,view,scene,terrain,assets,pose,name):
    folder=out/pose/name;folder.mkdir(parents=True)
    shader_file.write_text(source,encoding="utf-8")
    (folder/"local-soil.glsl").write_text(source,encoding="utf-8")
    env={k:v for k,v in os.environ.items() if not k.upper().startswith("PLANETARY_")}
    env.update(PLANETARY_ROBOT_ASSETS=str(assets),PLANETARY_ROBOT_VIEW="pair",PLANETARY_ROBOT_HUD="0",
               PLANETARY_LOCAL_SOIL="1",PLANETARY_FOREGROUND_ROCKS="1",PLANETARY_ROCK_PATCH="sol4",
               PLANETARY_RELIEF_PEBBLES="1",PLANETARY_PEBBLE_SHAPES="families",PLANETARY_ROCK_LOOK=mode)
    argv=[str(exe),str(scene),"--terrain",str(terrain),"--view",str(view),"--hidden","--seconds","2","--capture-dir",str(folder)]
    execution=subprocess.run(argv,cwd=exe.parent,env=env,text=True,capture_output=True,timeout=60)
    log=execution.stdout+"\n"+execution.stderr
    (folder/"run.log").write_text(log,encoding="utf-8")
    png=folder/"01-applied.png"
    if execution.returncode or not png.exists() or "GPU type DiscreteGpu" not in log or "ROCK PATCH SOL4" not in log or "LOCAL SOIL" not in log:
        raise ValueError(f"{pose}/{name} failed: {execution.returncode} {log[-1500:]}")
    arr=np.asarray(Image.open(png).convert("RGB"))
    return arr,{"png_sha":sha(png),"shader_sha":sha(folder/"local-soil.glsl"),"log_sha":sha(folder/"run.log"),
                "mesh_log":next(l for l in log.splitlines() if "ROCK PATCH SOL4" in l)}


def compare(images):
    a,b,m=images["before"],images["after"],images["mask"]
    mask=(m[:,:,0]>250)&(m[:,:,1]<5)&(m[:,:,2]>250)
    delta=np.abs(a.astype(np.int16)-b.astype(np.int16))
    changed=(delta>0).any(axis=2)
    mutant=(images["mutant"]!=a).any(axis=2)
    outside=int((changed&~mask).sum())
    negative=int((mutant&~mask).sum())
    replay=np.array_equal(a,images["before-repeat"]) and np.array_equal(b,images["after-repeat"])
    return {"mask_pixels":int(mask.sum()),"changed_pixels":int(changed.sum()),"outside_mask":outside,"mutant_outside_mask":negative,"exact_replay":replay,
            "changed_rock_fraction":float((changed&mask).sum()/max(1,mask.sum())),
            "mean_abs_rgb_on_changed":float(delta[changed].mean()) if changed.any() else 0.0,
            "max_abs_rgb":int(delta.max()),
            "gate":"PASS" if mask.any() and changed.any() and outside==0 and negative>0 and replay else "FAIL"}


def target_view(terrain):
    meta=json.loads(terrain.read_text())
    raw=np.frombuffer(terrain.with_suffix(".f32").read_bytes(),dtype="<f4").reshape(meta["rows"],meta["columns"])
    frame=meta["localFrame"]
    def height(en):
        c=(float(en[0])-frame["firstPixelEast"])/frame["eastPerColumn"]
        r=(float(en[1])-frame["firstPixelNorth"])/frame["northPerRow"]
        i,j=int(np.floor(c)),int(np.floor(r))
        if not 0<=i<raw.shape[1]-1 or not 0<=j<raw.shape[0]-1:raise ValueError("Unsupported camera")
        x,y=c-i,r-j
        v=raw[j:j+2,i:i+2].astype(np.float64)-meta["anchor"]["elevationMeters"]
        if not np.isfinite(v).all():raise ValueError("Unsupported terrain")
        return float((1-y)*((1-x)*v[0,0]+x*v[0,1])+y*((1-x)*v[1,0]+x*v[1,1]))
    origin=np.array([4.990911,-5.155246])
    forward=np.array([-.7453494,-.6664091]);forward/=np.linalg.norm(forward)
    across=np.array([forward[1],-forward[0]])
    eye=origin+4.5*forward-.5*across
    aim=origin+7.65*forward-.72*across
    eye=np.array([*eye,height(eye)+1.2]);aim=np.array([*aim,height(aim)+.1])
    direction=aim-eye;direction/=np.linalg.norm(direction)
    return {"activation":"provisional independent Sol4 first slab group closeup",
            "candidate_camera_enu_m":eye.tolist(),"candidate_unit_axis_enu":direction.tolist(),
            "approximate_linear_fov_deg":[55,40],"pixel_dimensions":[1600,1200]}

def board(out,poses):
    page=Image.new("RGB",(1640,100+560*len(poses)),(19,23,31))
    draw=ImageDraw.Draw(page);f=ImageFont.truetype("segoeui.ttf",25);s=ImageFont.truetype("segoeui.ttf",18)
    draw.text((12,8),"Jezero Vulkan | same terrain, real mesh relief, relative spectral tint",font=f,fill="white")
    draw.text((12,42),"Photographically inspired rocks; NASA joint spectra guide subtle hue only. Not intrinsic albedo or surveyed rock positions.",font=s,fill="white")
    for i,(pose,images,result) in enumerate(poses):
        y=80+i*560
        for j,(title,key) in enumerate((("Existing RockLook","before"),("Spectral tint candidate","after"))):
            x=12+j*814
            frame=Image.fromarray(images[key]);frame.thumbnail((800,510))
            page.paste(frame,(x+(800-frame.width)//2,y+32))
            draw.text((x,y),pose+" | "+title,font=s,fill="white")
        draw.text((12,y+545),f'{result["changed_pixels"]:,} changed | outside mask {result["outside_mask"]} | exact replay {result["exact_replay"]}',font=s,fill="white")
    page.save(out/"sol4-spectral-tint-board.png")


def main():
    p=argparse.ArgumentParser(description=__doc__)
    for arg in ("recipe","formation","exe","terrain","assets","rock-source","foreground-view","close-view","out"):
        p.add_argument("--"+arg,type=Path,required=True)
    p.add_argument("--targeted-view",action="store_true")
    a=p.parse_args()
    if sha(a.recipe)!=RECIPE_SHA or sha(a.formation)!=FORMATION_SHA:raise ValueError("Unbound reference")
    recipe=json.loads(a.recipe.read_text());ref=json.loads(a.formation.read_text())
    empirical=next(r for r in recipe["recipes"] if (r["formation"],r["family"])==FAMILY)
    median=np.array(next(r["median"] for r in ref["regions"] if (r["formation"],r["family"])==FAMILY)[:3])
    data=np.array([s["spectrum"][:3] for s in empirical["samples"][:30]])
    if data.shape!=(30,3) or not np.isfinite(data).all() or (data<=0).any():raise ValueError("Invalid reference")
    factors=np.clip(np.sqrt(data/median),.85,1.15);places=centers(a.rock_source)
    out=a.out.resolve();out.mkdir(parents=True,exist_ok=False)
    runtime=out/"runtime";shutil.copytree(a.exe.resolve().parent,runtime)
    exe=runtime/a.exe.name
    orig_path=a.exe.resolve().parent/"shaders"/"pilot"/"local-soil.glsl"
    original=orig_path.read_text(encoding="utf-8");original_sha=sha(orig_path)
    shader_file=runtime/"shaders"/"pilot"/"local-soil.glsl"
    candidate=candidate_shader(original,places,factors)
    mutation="vec3 material = mix(dustColor, sandColor, 0.85 * gravel);"
    if candidate.count(mutation)!=1:raise ValueError("Unexpected ground shader")
    mutant=candidate.replace(mutation,mutation+"\n    material *= 0.90;")
    scene=out/"scene.json";scene.write_text(json.dumps({"Schema":1,"Sun":{"Azimuth":280,"Elevation":20},"Marker":{"East":9999,"North":9999}}))
    results={};all_images=[]
    view_specs=(("Sol4 foreground",a.foreground_view),("Close rock patch",a.close_view))
    if a.targeted_view:
        targeted_path=out/"target-source.json";targeted_path.write_text(json.dumps(target_view(a.terrain)))
        view_specs=(("Targeted rock group",targeted_path),)
    for pose,view_src in view_specs:
        slug=pose.lower().replace(" ","-")
        view=out/(slug+"-view.json")
        view.write_bytes(view_src.read_bytes())
        images={};runs={}
        for name,source,mode in (("before",original,"1"),("after",candidate,"1"),
            ("before-repeat",original,"1"),("after-repeat",candidate,"1"),("mask",original,"mask"),
            ("mutant",mutant,"1")):
            images[name],runs[name]=run(out,exe,shader_file,source,mode,view,scene,a.terrain.resolve(),a.assets.resolve(),slug,name)
        result=compare(images)
        if len({r["mesh_log"] for r in runs.values()})!=1:raise ValueError("Rock mesh statistics changed")
        results[slug]={**result,"runs":runs,"view_sha":sha(view)}
        all_images.append((pose,images,result))
    if sha(orig_path)!=original_sha:raise ValueError("Original shader modified")
    board(out,all_images)
    report={"status":"HOLD","diagnostic_gate":"PASS" if all(r["gate"]=="PASS" for r in results.values()) else "FAIL",
            "recipe_sha":RECIPE_SHA,"formation_sha":FORMATION_SHA,"rock_source_sha":sha(a.rock_source),
            "original_shader_sha":original_sha,"terrain_descriptor_sha":sha(a.terrain),
            "terrain_payload_sha":sha(a.terrain.with_suffix(".f32")),"asset_albedo_sha":sha(a.assets/"jezero-soil-albedo.rgba"),
            "asset_data_sha":sha(a.assets/"jezero-soil-data.rgba"),"exe_sha":sha(exe),"family":FAMILY,
            "factors":factors.tolist(),"centers_radius":places.tolist(),"poses":results,
            "board_sha":sha(out/"sol4-spectral-tint-board.png"),
            "limits":"Existing photo-inspired procedural rock placements, not measured individuals. Tint only, no albedo, grain, motion, or production promotion."}
    (out/"receipt.json").write_text(json.dumps(report,indent=2))
    print(json.dumps({k:{n:v for n,v in row.items() if n!="runs"} for k,row in results.items()},indent=2))


if __name__=="__main__":main()
