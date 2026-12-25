"""Same Sol4 XYZ support: calibrated IOF versus RAD. No material promotion."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import runpy

import numpy as np
from PIL import Image, ImageDraw, ImageFont

cross=runpy.run_path(str(Path(__file__).with_name("cross-view-radiance.py")))
families=runpy.run_path(str(Path(__file__).with_name("material-candidates.py")))
cam,xyr=cross["cam"],cross["xyr"]
EXPECTED={
    "left.xml":("ca3e5414b463606fe9765bbca2678df45708f35aac871fc3f226117eb77debaf","1c80cb563d6a8cd91912e16410a992c4"),
    "left.IMG":("2dc2e08ad1940cda5fe0e9e5f36831f1d1fc316c51788271921fc73153b67cf4","d62f50cf7ee3c7f53e7c32403126210d"),
    "right.xml":("94ccf076e5227c4c926613e1bb6dc2bb3eca551ca2f1b1330b11e7b4ea68dab4","b4f5c9e0ec21b2dc0514cc37da373589"),
    "right.IMG":("cc7d375795f681fa8597ff9109950cb4bdf574f60bf4433cfc446494edb82dac","d976ef934b544e709b896aa7dde103a5")
}


def affine(header):
    """Parse only the IMAGE object, not the RAD conversion or VICAR fields."""
    blocks=re.findall(r"(?ms)^[ \t]*OBJECT[ \t]*=[ \t]*IMAGE[ \t]*\r?\n(.*?)^[ \t]*END_OBJECT[ \t]*=[ \t]*IMAGE[ \t]*\r?$",header)
    if len(blocks)!=1:
        raise ValueError("Expected one ODL IMAGE object")
    def field(name):
        hits=re.findall(r"(?m)^[ \t]*"+name+r"[ \t]*=[ \t]*([-+0-9.eE]+)[ \t]*\r?$",blocks[0])
        if len(hits)!=1:
            raise ValueError("Missing or duplicate IMAGE field "+name)
        val=float(hits[0])
        if not np.isfinite(val):
            raise ValueError("Invalid IMAGE field "+name)
        return val
    scale,offset=field("SCALING_FACTOR"),field("OFFSET")
    if scale<=0 or field("MISSING_CONSTANT")!=0 or field("INVALID_CONSTANT")!=0:
        raise ValueError("Unexpected scaling or sentinels")
    return scale,offset


def unscale(raw,scale,shift):
    values=raw.astype(np.float64)*scale+shift
    values[(raw==0)|(raw==32767)|(raw==-32768)]=np.nan
    return values


def decode(root,content):
    fields,value=cam["fields"],cam["value"]
    arrays=fields(root,"Array_3D_Image")
    if len(arrays)!=1 or value(root,"product_type_name")!="IOF":
        raise ValueError("Expected IOF array")
    a=arrays[0]
    if value(a,"axis_index_order")!="Last Index Fastest" or value(a,"data_type")!="SignedMSB2" or value(a,"unit")!="DN":
        raise ValueError("Unexpected IOF storage")
    axes=sorted(fields(a,"Axis_Array"),key=lambda e:int(value(e,"sequence_number")))
    if [value(e,"axis_name") for e in axes]!=["Band","Line","Sample"]:
        raise ValueError("Not BSQ")
    shape=tuple(int(value(e,"elements")) for e in axes)
    offset=int(value(a,"offset"))
    if shape!=(3,1200,1648) or len(content)!=offset+int(np.prod(shape))*2:
        raise ValueError("IOF array shape/length mismatch")
    h=[v for v in fields(root,"Header") if value(v,"local_identifier")=="ODL3_Header"]
    if len(h)!=1 or int(value(h[0],"offset"))!=0:
        raise ValueError("ODL header missing")
    length=int(value(h[0],"object_length"))
    if not 0<length<offset:
        raise ValueError("Invalid ODL size")
    if any(float(value(a,k))!=0 for k in ("missing_constant","invalid_constant")):
        raise ValueError("XML missing constants disagree")
    factor,bias=affine(content[:length].decode("ascii"))
    raw=np.frombuffer(content,dtype=">i2",offset=offset).reshape(shape)
    return unscale(raw,factor,bias).transpose(1,2,0),{"scale":factor,"offset":bias,"array_offset":offset,"odl_length":length}


def self_test():
    body="OBJECT = IMAGE\nSCALING_FACTOR = 0.01\nOFFSET = 0.2\nMISSING_CONSTANT = 0\nINVALID_CONSTANT = 0\nEND_OBJECT = IMAGE\n"
    assert affine("RADIANCE_SCALING_FACTOR = 100\n"+body)==(.01,.2)
    for bad in (body.replace("OFFSET = 0.2","OFFSET = 0.2\nOFFSET = 0.3"),body.replace("SCALING_FACTOR = 0.01","")):
        try:
            affine(bad)
        except ValueError:
            pass
        else:
            raise AssertionError("Bad affine accepted")
    v=unscale(np.array([1,0,10,-32768,32767]),.01,.2)
    assert np.allclose(v[[0,2]],[.21,.3]) and np.isnan(v[[1,3,4]]).all()
    print("PASS ODL IMAGE affine, ignores RAD field, rejects duplicate/missing and masks sentinels")


def summarize(left,right,train):
    d=(np.log(left)-np.log(right))[~train]
    model=families["fit"](left[train])
    a,b,_,_,residual,stable=families["assess"](left,right,model)
    test=~train
    counts=[int((test&stable&(a==k)).sum()) for k in range(3)]
    agreement=float((a[test]==b[test]).mean())
    coverage=float(stable[test].mean())
    return {"median_abs_log_rgb":float(np.median(abs(d))),"p95_abs_log_rgb":float(np.percentile(abs(d),95)),
            "median_abs_log_rg":float(np.median(abs(d[:,0]-d[:,1]))),
            "median_abs_log_bg":float(np.median(abs(d[:,2]-d[:,1]))),
            "held_out_agreement":agreement,"held_out_stable_coverage":coverage,
            "held_out_stable_counts":counts,"family_gate":"PASS" if agreement>=.8 and coverage>=.25 and min(counts)>=100 else "FAIL"},residual


def draw_board(camera,xs,ys,train,rad_res,iof_res,out):
    # All display marks are from the reserved same-surface centers.
    palette=lambda r:np.stack([np.clip(r/.15,0,1)*255,(1-np.clip(r/.15,0,1))*230,np.full(len(r),40)],axis=-1).astype(np.uint8)
    h,w=camera.rgb.shape[:2];rad=np.zeros((h,w,3),np.uint8);iof=rad.copy()
    for image,error in ((rad,rad_res),(iof,iof_res)):
        for dy in range(-1,2):
            for dx in range(-1,2):
                image[ys[~train]+dy,xs[~train]+dx]=palette(error[~train])
    crop=(max(0,xs.min()-25),max(0,ys.min()-25),min(w,xs.max()+26),min(h,ys.max()+26))
    pw=480;ph=round(pw*(crop[3]-crop[1])/(crop[2]-crop[0]))
    page=Image.new("RGB",(3*pw+48,ph+116),(18,24,32))
    draw=ImageDraw.Draw(page);font=ImageFont.truetype("segoeui.ttf",20);small=ImageFont.truetype("segoeui.ttf",17)
    draw.text((12,8),"Sol 4 | Exact same surface points: radiance vs calibrated radiance factor",font=font,fill="white")
    for i,(label,img) in enumerate((("NASA left context",camera.rgb),("RAD residual",rad),("IOF residual",iof))):
        x=12+i*(pw+12)
        draw.text((x,42),label,font=small,fill="white")
        page.paste(Image.fromarray(img).crop(crop).resize((pw,ph),Image.Resampling.NEAREST),(x,64))
    draw.text((12,ph+78),"Green: low max log-RGB residual | Red: >=0.15 | Black: no held-out eligible center. IOF is not intrinsic albedo.",font=small,fill="white")
    page.save(out/"iof-rad-board.png")


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--self-test",action="store_true")
    for name in ("pair","right-reference","geometry","context","iof","out"):
        p.add_argument("--"+name,type=Path)
    a=p.parse_args()
    self_test()
    if a.self_test:
        return
    if not all((a.pair,a.right_reference,a.geometry,a.context,a.iof,a.out)):
        p.error("All sources required")
    for eye in ("left","right"):
        reg=json.loads((a.iof/(eye+"-registry.json")).read_text())
        if not reg["id"].endswith("::3.0") or "000iof_" not in reg["id"]:
            raise ValueError("Wrong IOF registry product")
        for ext,kind in (("xml","Label"),("IMG","Data")):
            name=eye+"."+ext
            data=(a.iof/name).read_bytes()
            actual=(hashlib.sha256(data).hexdigest(),hashlib.md5(data).hexdigest())
            if actual!=EXPECTED[name] or actual[1]!=reg["properties"][f"ops:{kind}_File_Info.ops:md5_checksum"][0]:
                raise ValueError("Unbound IOF input "+name)
    l,xs,ys,_,rad_l,rad_r,train,counts,metadata,lids=cross["sample_observations"](a.pair,a.right_reference,a.geometry,a.context)
    r=cam["Camera"](a.right_reference/"Sol4-RAD.xml",a.right_reference/"Sol4-RAD.png")
    iof_l=cam["Camera"](a.iof/"left.xml",a.context/"left.png")
    iof_r=cam["Camera"](a.iof/"right.xml",a.right_reference/"Sol4-RAD.png")
    for rad,iof in ((l,iof_l),(r,iof_r)):
        for product in (rad,iof):
            if [int(cam["value"](product.root,k+"_channel_band")) for k in ("red","green","blue")]!=[1,2,3]:
                raise ValueError("Unexpected channel ordering")
        if (iof.id.replace("000iof_","000rad_")!=rad.id or iof.utc!=rad.utc or iof.frame!=rad.frame or
            iof.sequence!=rad.sequence or iof.command!=rad.command or
            any(not np.array_equal(getattr(iof,k),getattr(rad,k)) for k in "cahvor")):
            raise ValueError("IOF does not match RAD acquisition")
    li,linfo=decode(iof_l.root,(a.iof/"left.IMG").read_bytes())
    ri,rinfo=decode(iof_r.root,(a.iof/"right.IMG").read_bytes())
    ops=cam["Camera"](a.geometry/"left-ops-xyr-J02.xml",a.context/"left.png")
    points,_=xyr["decode"](ops.root,(a.geometry/"left-ops-xyr-J02.IMG").read_bytes())
    oy,ox=np.mgrid[-1:2,-1:2];iy=ys[:,None]+oy.ravel();ix=xs[:,None]+ox.ravel()
    uv,_=cross["project"](iof_r,points[iy,ix])
    left=li[iy,ix]
    right,valid=cross["bilinear"](ri,uv)
    good=(np.isfinite(left)&(left>0)).all(axis=(1,2))&valid.all(axis=1)
    x,y=xs[good],ys[good];tr=train[good]
    il,ir=left[good].mean(axis=1),right[good].mean(axis=1)
    rl,rr=rad_l[good],rad_r[good]
    if min(tr.sum(),(~tr).sum())<100:
        raise ValueError("Insufficient common support")
    rad_metrics,rad_error=summarize(rl,rr,tr)
    iof_metrics,iof_error=summarize(il,ir,tr)
    a.out.mkdir(exist_ok=False,parents=True)
    draw_board(l,x,y,tr,rad_error,iof_error,a.out)
    report={"status":"HOLD","source_hashes":EXPECTED,"rad_source_hashes":cross["EXPECTED"],"camera_metadata":metadata,
            "source_lids":lids,"left_iof_affine":linfo,"right_iof_affine":rinfo,"rad_eligible":counts["valid_radiance"],
            "common_eligible":len(x),"common_calibration":int(tr.sum()),"common_reserved":int((~tr).sum()),
            "rad":rad_metrics,"iof":iof_metrics,"left_iof_quantiles":np.percentile(il,[5,50,95],axis=0).tolist(),
            "right_iof_quantiles":np.percentile(ir,[5,50,95],axis=0).tolist(),
            "right_iof_rad_ratio_median":np.median(ir/rr,axis=0).tolist(),"left_iof_rad_ratio_median":np.median(il/rl,axis=0).tolist(),
            "board_sha256":hashlib.sha256((a.out/"iof-rad-board.png").read_bytes()).hexdigest(),
            "limits":"IOF approximate radiance factor, not intrinsic albedo or material. No independently measured right occlusion or different acquisition."}
    (a.out/"receipt.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps(report,indent=2))


if __name__=="__main__":
    main()
