"""One deterministic science-input diagnostic, using label-calibrated radiance.
No threshold tuning; no material or independent XYZ validation.
"""
import argparse,collections,hashlib,json,runpy
from pathlib import Path
import xml.etree.ElementTree as ET

import numpy as np

base=runpy.run_path(str(Path(__file__).with_name("actual-cahvor-witness.py")))
matcher=runpy.run_path(str(Path(__file__).with_name("compare-matcher.py")))
value,fields,tag=base["value"],base["fields"],base["tag"]

def decode(root,contents):
    array=fields(root,"Array_3D_Image")
    if len(array)!=1:raise ValueError("expected one image array")
    array=array[0]
    if value(array,"axis_index_order")!="Last Index Fastest" or value(array,"data_type")!="SignedMSB2":
        raise ValueError("unsupported axis/storage")
    axes=sorted(fields(array,"Axis_Array"),key=lambda e:int(value(e,"sequence_number")))
    if [value(e,"axis_name") for e in axes]!=["Band","Line","Sample"]:
        raise ValueError("not BSQ axis order")
    shape=tuple(int(value(e,"elements")) for e in axes)
    offset=int(value(array,"offset")); count=int(np.prod(shape))
    if shape[0]!=3 or offset<0 or len(contents)!=offset+count*2:
        raise ValueError("image byte size or band count disagreement")
    scale,shift=float(value(array,"scaling_factor")),float(value(array,"value_offset"))
    if not np.isfinite(scale) or not np.isfinite(shift) or scale<=0:
        raise ValueError("invalid radiance calibration")
    special=fields(array,"Special_Constants")
    invalid=[float(e.text) for s in special for e in s]
    raw=np.frombuffer(contents,dtype=">i2",count=count,offset=offset).reshape(shape)
    missing=np.isin(raw,invalid)
    ceiling=(raw==32767)|(raw==-32768)
    valid=~(missing|ceiling)
    radiance=raw.astype(np.float64)*scale+shift
    radiance[~valid]=np.nan
    info=dict(shape=list(shape),offset=offset,dtype=">i2",scale=scale,value_offset=shift,
              special_constants=invalid,invalid_samples=int(missing.sum()),extreme_samples=int(ceiling.sum()),
              valid_all_band_pixels=int(np.all(valid,axis=0).sum()))
    return radiance,info

def proxy(rad):
    # This feature proxy is NOT photometric luminance or a material estimate.
    return (.299*rad[0]+.587*rad[1]+.114*rad[2])

def normalize_pair(a,b):
    finite=np.concatenate((a[np.isfinite(a)],b[np.isfinite(b)]))
    lo,hi=np.percentile(finite,[1,99])
    if not hi>lo:raise ValueError("science intensity range degenerate")
    gain=255/(hi-lo)
    return (a-lo)*gain,(b-lo)*gain,float(lo),float(hi)

def read_science(path,root,expected):
    contents=path.read_bytes()
    digest=hashlib.sha256(contents).hexdigest()
    if digest!=expected:raise ValueError("science source hash mismatch")
    rad,info=decode(root,contents)
    info["sha256"]=digest
    return proxy(rad),info

def synthetic():
    # Small signed big-endian fixture with offset, band/line/sample ordering,
    # raw 0 missing, representable ceiling, and known affine physical values.
    root=ET.fromstring("""<Product><Array_3D_Image><offset>4</offset><axis_index_order>Last Index Fastest</axis_index_order><Element_Array><data_type>SignedMSB2</data_type><scaling_factor>2</scaling_factor><value_offset>3</value_offset></Element_Array><Axis_Array><axis_name>Band</axis_name><elements>3</elements><sequence_number>1</sequence_number></Axis_Array><Axis_Array><axis_name>Line</axis_name><elements>2</elements><sequence_number>2</sequence_number></Axis_Array><Axis_Array><axis_name>Sample</axis_name><elements>2</elements><sequence_number>3</sequence_number></Axis_Array><Special_Constants><missing_constant>0</missing_constant><invalid_constant>0</invalid_constant></Special_Constants></Array_3D_Image></Product>""")
    raw=np.array([-3,0,3,4,5,6,32767,8,9,10,11,12],dtype=">i2")
    data=b"ABCD"+raw.tobytes()
    rad,meta=decode(root,data)
    parser_ok=rad.shape==(3,2,2) and rad[0,0,0]==-3 and np.isnan(rad[0,0,1]) and np.isnan(rad[1,1,0]) and rad[2,1,1]==27
    order=fields(root,"axis_index_order")[0];order.text="First Index Fastest"
    try:decode(root,data);order_refused=False
    except ValueError:order_refused=True
    rng=np.random.default_rng(812)
    left=rng.uniform(.005,.05,(31,128));right=np.full_like(left,np.nan)
    right[:,:-8]=1.3*left[:,8:]+.002
    cases=[("known-affine-radiance",left,right,True)]
    occ=right.copy();occ[10:21,51:62]=rng.uniform(.005,.05,(11,11))
    cases.append(("occlusion",left,occ,False))
    cases.append(("unrelated",left,rng.uniform(.005,.05,left.shape),False))
    controls=[dict(case="signed-BSQ-scale-missing",pass_=bool(parser_ok)),dict(case="axis-order-refused",pass_=order_refused)]
    for name,l,r,want in cases:
        l,r,_,_=normalize_pair(l,r)
        got,why=matcher["reciprocal"](l,r,64,15,"ncc",40)
        correct=(got is not None and got["rx"]==56) if want else got is None
        controls.append(dict(case=name,pass_=bool(correct),reason=why,result=got))
    return controls

def stats(a,b,physical,points):
    common=np.isfinite(a)&np.isfinite(b)&np.isfinite(physical)
    aa=a[common];bb=b[common]
    s=[]
    for x,y in points:
        pa=a[y-5:y+6,x-5:x+6]
        pb=b[y-5:y+6,x-5:x+6]
        pr=physical[y-5:y+6,x-5:x+6]
        if all(np.all(np.isfinite(p)) for p in (pa,pb,pr)):
            s.append([float(np.std(pa)),float(np.std(pb)),float(np.std(pr))])
    z=np.array(s)
    return dict(common_rectified_pixels=int(common.sum()),pearson_browse_vs_science_proxy=float(np.corrcoef(aa,bb)[0,1]),
                patch_count=len(s),median_patch_std=[float(v) for v in np.median(z,axis=0)],
                browse_patches_above4=int((z[:,0]>=4).sum()),normalized_science_patches_above4=int((z[:,1]>=4).sum()),
                std_units=["browse codes","common relative science codes","physical band-weighted radiance proxy"])

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for n in ["left-label","left-image","left-science","right-label","right-image","right-science","prior","out"]:
        p.add_argument("--"+n,required=True,type=Path)
    a=p.parse_args()
    if a.out.exists():raise ValueError("output exists")
    a.out.mkdir(parents=True)
    controls=synthetic()
    if not all(c["pass_"] for c in controls):
        (a.out/"receipt.json").write_text(json.dumps(dict(status="NOT_MEASURED_SYNTHETIC",controls=controls),indent=2))
        print("NOT_MEASURED_SYNTHETIC",controls);raise SystemExit(2)
    l=base["Camera"](a.left_label,a.left_image);r=base["Camera"](a.right_label,a.right_image)
    m=base["metadata"](l,r)
    lp,linfo=read_science(a.left_science,l.root,"126d0d164f9e5ad7649bda8a6546af68a14cbb01757f974e99171424032d3009")
    rp,rinfo=read_science(a.right_science,r.root,"270c80e53507b7ed132fe781cb5b30ffdd411695e85f5f58521adc6016d95290")
    ln,rn,lo,hi=normalize_pair(lp,rp)
    norm=base["norm"]
    ex=norm(r.c-l.c);ez=norm(l.a+r.a-((l.a+r.a)@ex)*ex);ey=np.cross(ez,ex)
    w,h,f=820,600,7500.;cx,cy=(w-1)/2,(h-1)/2
    x,y=np.meshgrid(np.arange(w),np.arange(h))
    dirs=ez+(x-cx)[...,None]/f*ex+(y-cy)[...,None]/f*ey
    ul,ur=l.project(dirs),r.project(dirs)
    sample=base["sample"]
    bl,br=sample(l.gray,ul),sample(r.gray,ur)
    sl,sr=sample(ln,ul),sample(rn,ur)
    pl,pr=sample(lp,ul),sample(rp,ur)
    points=[(x,y) for y in range(30,h-30,25) for x in range(60,w-30,25) if np.isfinite(bl[y,x])]
    prior=json.loads(a.prior.read_text())
    if len(points)!=prior["attempted"] or len(points)!=525:raise ValueError("candidate grid changed")
    counts=collections.Counter();rows=[]
    for x,y in points:
        result,why=matcher["reciprocal"](sl,sr,x,y,"ncc")
        if not result:counts[why]+=1;continue
        rx=result["rx"];d=x-rx;rawleft,rawright=ul[y,x],ur[y,rx]
        point,t,u,gap=base["triangulate"](l,r,rawleft,rawright)
        if min(t,u)<=0 or gap>.005:counts["ray-gap"]+=1;continue
        reproj=max(np.linalg.norm(l.project(point-l.c)-rawleft),np.linalg.norm(r.project(point-r.c)-rawright))
        z=float((point-l.c)@ez)
        if reproj>.1 or abs(z-f*m["baseline_m"]/d)>0.005:counts["reprojection"]+=1;continue
        counts["accepted"]+=1
        rows.append(dict(left=[x,y],right=[rx,y],disparity=d,depth_m=z,raw_left=rawleft.tolist(),raw_right=rawright.tolist(),
                        point_rover_nav_m=point.tolist(),quantization_range_m=[f*m["baseline_m"]/(d+1),f*m["baseline_m"]/(d-1)],**result))
    byleft={tuple(row["left"]):row for row in rows}
    agreement=[]
    for row in prior["matches"]:
        x,y=row["rectified_left"];new=byleft.get((x,y))
        agreement.append(dict(left=[x,y],browse_disparity=row["disparity_px"],science_disparity=new["disparity"] if new else None,
                          agreement_within1=abs(new["disparity"]-row["disparity_px"])<=1 if new else None))
    report=dict(status="SCIENCE_SPARSE_HYPOTHESES" if rows else "NOT_MEASURED_NO_MATCHES",controls=controls,metadata=m,
                science_left=linfo,science_right=rinfo,normalization=dict(pooled_p01=lo,pooled_p99=hi,gain=255/(hi-lo),clipped=False),
                source_comparison_left=stats(bl,sl,pl,points),source_comparison_right=stats(br,sr,pr,points),
                attempted=len(points),counts=dict(counts),old_witness_agreement=agreement,matches=rows,
                limit="Physical radiance input not independent stereo XYZ or validated photometry; patch threshold relative contrast, no noise/uncertainty model.")
    (a.out/"receipt.json").write_text(json.dumps(report,indent=2))
    print({k:v for k,v in report.items() if k not in ("controls","metadata","matches")})

if __name__=="__main__": main()
