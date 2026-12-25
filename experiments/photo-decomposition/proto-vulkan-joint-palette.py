"""Actual Planetary Vulkan offscreen terrain coupon; observed RGB illustrative only."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess

import numpy as np
from PIL import Image,ImageDraw,ImageFont
from scipy.ndimage import label

RECIPE_SHA="53d9146185a3940bcf81783cb4846110885128d78e8e35cffb35747823fa18b9"
FORMATION_SHA="276c65f25413dad7e776ce7dae7de3e5cbeaf8dca6cab2946d435a759025db01"
FAMILY=("Maaz","rock: dark natural surface")


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def geometry(out):
    # Local world coordinates x=East,z=-North. Sixteen identical smooth domes.
    n=321
    coords=np.linspace(-20,20,n)
    z,x=np.meshgrid(coords,coords,indexing="ij")
    height=np.zeros_like(x)
    for row in range(4):
        for col in range(4):
            radius=np.hypot(x-(-3+col*2),z-(-3+row*2))
            mound=np.where(radius<.65,.32*(1+np.cos(np.pi*np.minimum(radius/.65,1)))/2,0)
            height+=mound
    raw=height.astype("<f4").tobytes()
    (out/"terrain.f32").write_bytes(raw)
    desc={"Columns":n,"Rows":n,"NoData":-9999,"Sha256":hashlib.sha256(raw).hexdigest(),
          "Source":{"ProductId":"SYNTHETIC_COLOR_COUPON_NOT_HIRISE","FirstColumn":0,"FirstRow":0},
          "Anchor":{"LatitudeDeg":18.4446,"LongitudeDegEast":77.4509,"ElevationMeters":0},
          "LocalFrame":{"FirstPixelEast":-20,"FirstPixelNorth":20,"EastPerColumn":40/(n-1),"NorthPerRow":-40/(n-1)}}
    (out/"terrain.json").write_text(json.dumps(desc))
    return desc["Sha256"]


def shader(original,colors,mask=False):
    old="outColor = vec4(inColor * (0.05 + 0.10 * sky + 1.1 * sun), 1.0);"
    if original.count(old)!=1 or original.count("void main()")!=1:
        raise ValueError("Unexpected standard terrain shader")
    # The conservative mask does not depend on height or the color table.
    common="""
ivec2 couponCell(vec2 p) { return ivec2(floor((p + vec2(4.0))/2.0)); }
bool couponInside(ivec2 c) { return all(greaterThanEqual(c,ivec2(0))) && all(lessThan(c,ivec2(4))); }
"""
    if mask:
        replacement="""ivec2 c = couponCell(inPos.xz);
    vec2 center = vec2(c)*2.0-3.0;
    bool within = couponInside(c) && distance(inPos.xz,center) < 0.80;
    outColor = within ? vec4(0,1,0,1) : vec4(0,0,0,1);"""
    else:
        entries=", ".join("vec3("+", ".join(format(float(v),".9g") for v in rgb)+")" for rgb in colors)
        common+="const vec3 couponColors[16] = vec3[16]("+entries+");\n"
        replacement="""ivec2 c = couponCell(inPos.xz);
    vec3 couponColor = inColor;
    if(couponInside(c) && inPos.y > 0.006)
        couponColor = couponColors[c.y*4+c.x];
    outColor = vec4(couponColor * (0.05 + 0.10 * sky + 1.1 * sun), 1.0);"""
    label_branch="outColor = vec4(inColor, 1.0);"
    if original.count(label_branch)!=1:raise ValueError("Unexpected label branch")
    # Disable legacy HiRISE labels only in disposable diagnostic copies.
    return original.replace(label_branch,"discard;").replace("void main()",common+"\nvoid main()").replace(old,replacement)


def render(out,exe,variant,source):
    (out/(variant+".frag")).write_text(source,encoding="utf-8")
    (exe.parent/"shaders"/"terrain.frag").write_text(source,encoding="utf-8")
    captures=out/variant
    env={k:v for k,v in os.environ.items() if not k.upper().startswith("PLANETARY_")}
    argv=[str(exe),str(out/"scene.json"),"--terrain",str(out/"terrain.json"),"--view",str(out/"view.json"),
          "--hidden","--seconds","2","--capture-dir",str(captures),"--no-shadows"]
    run=subprocess.run(argv,cwd=exe.parent,env=env,capture_output=True,text=True,timeout=45)
    log=run.stdout+"\n"+run.stderr
    (out/(variant+".log")).write_text(log,encoding="utf-8")
    frames=sorted(captures.glob("*.png"))
    if run.returncode or len(frames)!=1 or "GPU type DiscreteGpu" not in log or "RELOAD Applied(1)" not in log:
        raise RuntimeError(f"Capture refused for {variant}: {run.returncode} {log[-700:]}")
    return np.asarray(Image.open(frames[0]).convert("RGB")),{"shader_sha":sha(out/(variant+".frag")),"png_sha":sha(frames[0]),"image":str(frames[0].relative_to(out))}


def main():
    p=argparse.ArgumentParser(description=__doc__)
    for name in ("recipe","formation","exe","out"):p.add_argument("--"+name,type=Path,required=True)
    a=p.parse_args()
    if sha(a.recipe)!=RECIPE_SHA or sha(a.formation)!=FORMATION_SHA:raise ValueError("Unbound sources")
    refs=json.loads(a.formation.read_text())
    recipe=json.loads(a.recipe.read_text())
    row=next(r for r in refs["regions"] if (r["formation"],r["family"])==FAMILY)
    candidate=next(r for r in recipe["recipes"] if (r["formation"],r["family"])==FAMILY)
    colors=np.array([s["spectrum"][:3] for s in candidate["samples"][:16]])
    baseline=np.repeat(np.array(row["median"][:3])[None,:],16,axis=0)
    if colors.shape!=(16,3) or not np.isfinite(colors).all() or (colors<=0).any():raise ValueError("Invalid palette")
    if np.array_equal(colors,baseline):raise ValueError("No candidate variation")
    out=a.out.resolve();out.mkdir(parents=True,exist_ok=False)
    runtime=out/"runtime"
    shutil.copytree(a.exe.resolve().parent,runtime)
    exe=runtime/a.exe.name
    original_path=a.exe.resolve().parent/"shaders"/"terrain.frag"
    original=original_path.read_text(encoding="utf-8")
    original_hash=sha(original_path)
    terrain_hash=geometry(out)
    (out/"scene.json").write_text(json.dumps({"Schema":1,"Sun":{"Azimuth":85,"Elevation":37},"Marker":{"East":9999,"North":9999}}))
    (out/"view.json").write_text(json.dumps({"activation":"provisional synthetic controlled color coupon","candidate_camera_enu_m":[0,-8,11],
         "candidate_unit_axis_enu":[0,0.5881717,-0.8087361],"approximate_linear_fov_deg":[65,45],"pixel_dimensions":[1200,900]}))
    sources={"median":shader(original,baseline),"empirical":shader(original,colors),"mask":shader(original,colors,mask=True)}
    sources["mutant"]=sources["empirical"].replace("vec3 couponColor = inColor;","vec3 couponColor = inColor * 0.9;")
    captures={};runs={}
    for name,variant in (("median","median"),("empirical","empirical"),("median-repeat","median"),("empirical-repeat","empirical"),("mask","mask"),("mask-repeat","mask"),("mutant","mutant")):
        captures[name],runs[name]=render(out,exe,name,sources[variant])
    if sha(original_path)!=original_hash:raise ValueError("Original shader changed")
    a_img,b_img= captures["median"],captures["empirical"]
    replay=np.array_equal(a_img,captures["median-repeat"]) and np.array_equal(b_img,captures["empirical-repeat"]) and np.array_equal(captures["mask"],captures["mask-repeat"])
    m=captures["mask"]
    coverage=(m[:,:,1]>230)&(m[:,:,0]<5)&(m[:,:,2]<5)
    ids,n=label(coverage)
    sizes=np.bincount(ids.ravel())[1:]
    components=[i+1 for i,size in enumerate(sizes) if size>50]
    changed=(a_img!=b_img).any(axis=2)
    outside=int((changed&~coverage).sum())
    mutant_outside=int(((captures["mutant"]!=a_img).any(axis=2)&~coverage).sum())
    means=lambda image:np.array([image[ids==i].mean(axis=0) for i in components])
    aa,bb=means(a_img),means(b_img)
    spread=lambda data:float(np.sqrt(np.mean(np.var(data,axis=0)))) if len(data) else 0.
    pass_gate=(len(components)==16 and outside==0 and mutant_outside>0 and replay and changed.any() and spread(bb)>spread(aa))
    report={"status":"HOLD","coupon_gate":"PASS" if pass_gate else "FAIL","family":FAMILY,"recipe_sha":RECIPE_SHA,
        "terrain_sha":terrain_hash,"original_shader_sha":original_hash,"executable_sha":sha(exe),"runs":runs,
        "components":len(components),"mask_pixels":int(coverage.sum()),"changed_pixels":int(changed.sum()),"outside_mask":outside,
        "exact_replay":replay,"mutant_outside_mask":mutant_outside,"median_mean_rgb_spread":spread(aa),"empirical_mean_rgb_spread":spread(bb),
        "source_colors":colors.tolist(),"baseline_color":baseline[0].tolist(),
        "limit":"Actual discrete Vulkan terrain; synthetic geometry, direct illustrative broadband R* input is NOT PBR albedo, no colorimetric/realism claim."}
    page=Image.new("RGB",(1640,730),(19,23,31));draw=ImageDraw.Draw(page)
    font=ImageFont.truetype("segoeui.ttf",25);small=ImageFont.truetype("segoeui.ttf",19)
    draw.text((12,8),"Planetary Vulkan | Same synthetic geometry, same Sun, different reference-color recipes",font=font,fill="white")
    draw.text((12,40),"Maaz dark natural rock | Broadband R* values are illustrative shader inputs, NOT certified albedo.",font=small,fill="white")
    yy,xx=np.nonzero(coverage)
    crop=(max(0,int(xx.min())-35),max(0,int(yy.min())-35),min(a_img.shape[1],int(xx.max())+36),min(a_img.shape[0],int(yy.max())+36))
    for i,(title,im) in enumerate((("Constant median",a_img),("Joint empirical reference samples",b_img))):
        x=12+i*814
        frame=Image.fromarray(im).crop(crop)
        scale=min(800/frame.width,600/frame.height)
        frame=frame.resize((round(frame.width*scale),round(frame.height*scale)),Image.Resampling.LANCZOS)
        page.paste(frame,(x+(800-frame.width)//2,95))
        draw.text((x,65),title,font=small,fill="white")
    draw.text((12,704),f"Actual GPU capture. Gate {report['coupon_gate']}; {report['components']} mask components; outside change: {outside}. Not a scene promotion.",font=small,fill="white")
    page.save(out/"vulkan-joint-palette-board.png")
    report["board_sha"]=sha(out/"vulkan-joint-palette-board.png")
    (out/"receipt.json").write_text(json.dumps(report,indent=2))
    print(json.dumps({k:v for k,v in report.items() if k not in ("source_colors","runs")},indent=2))


if __name__=="__main__":
    main()
