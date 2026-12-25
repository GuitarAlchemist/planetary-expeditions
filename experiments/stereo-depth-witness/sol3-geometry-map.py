"""Sol3 spatial metric geometry candidates; no semantic material assignment."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import runpy

import numpy as np
from PIL import Image, ImageDraw, ImageFont

scale = runpy.run_path(str(Path(__file__).with_name("sol3-scale-recipe.py")))
near, xyr, api, plane = (scale[key] for key in ("near", "xyr", "api", "plane"))
REGIONS = scale["REGIONS"]


def profile(points, support, x, y):
    if not support[y-15:y+16,x-15:x+16].all():
        return None
    stats = np.array([plane(points[y-r:y+r+1,x-r:x+r+1]) for r in (2,5,15)])
    span = np.sqrt(stats[-1,2]*stats[-1,3])
    if not np.isfinite(stats).all() or not np.isfinite(span) or span <= 0:
        return None
    return stats, float(stats[-1,0]/span)


def family(score, midpoint):
    return "smooth" if score < .8*midpoint else "rough" if score > 1.2*midpoint else "unknown"


def self_test():
    rows, cols = np.indices((31,31))
    points = np.stack([rows*.001, cols*.001, (rows+cols)*.0005], axis=-1)
    support = np.ones((31,31), bool)
    assert profile(points,support,15,15)[1] < 1e-10
    points[::2,::2,2] += .002
    a = profile(points,support,15,15)[1]
    b = profile(points*3,support,15,15)[1]
    assert a > .001 and np.isclose(a,b)
    support[0,0] = False
    assert profile(points,support,15,15) is None
    assert [family(s,1) for s in (.5,.9,1.1,1.4)] == ["smooth","unknown","unknown","rough"]
    print("PASS scale invariance, planar slope, geometric perturbation, missing support, abstention")


def observe(points,support,bounds,step):
    x0,y0,x1,y1 = bounds
    results = []
    for y in range(y0+15,y1-15,step):
        for x in range(x0+15,x1-15,step):
            result = profile(points,support,x,y)
            results.append((x,y,result))
    return results


def report_region(samples, expected, midpoint):
    measured = [r for _,_,r in samples if r is not None]
    assignments = [family(r[1],midpoint) for r in measured]
    assigned = [a for a in assignments if a != "unknown"]
    return {"attempted":len(samples),"eligible":len(measured),"assigned":len(assigned),
            "assigned_fraction_of_attempted":len(assigned)/len(samples),
            "assigned_fraction_of_eligible":len(assigned)/len(measured) if measured else None,
            "accuracy_on_assigned":assigned.count(expected)/len(assigned) if assigned else None,
            "expected":expected}


def board(camera, cells, midpoint, out):
    colors = {"smooth":(60,183,211),"rough":(247,175,68),"unknown":(120,120,120)}
    mapped = np.zeros_like(camera.rgb)
    covered = np.zeros(camera.rgb.shape[:2],bool)
    for x,y,r in cells:
        if r is None:
            continue
        mapped[y-15:y+16,x-15:x+16] = colors[family(r[1],midpoint)]
        covered[y-15:y+16,x-15:x+16] = True
    overlay = camera.rgb.copy()
    overlay[covered] = (.5*camera.rgb[covered] + .5*mapped[covered]).astype(np.uint8)
    page = Image.new("RGB",(1684,718),(18,24,32))
    draw = ImageDraw.Draw(page)
    title = ImageFont.truetype("segoeui.ttf",24)
    font = ImageFont.truetype("segoeui.ttf",19)
    draw.text((12,8),"Sol 3 | Geometry-guided recipe map (not rock/soil identity)",font=title,fill="white")
    for i,(label,arr) in enumerate([("NASA near-ground view",camera.rgb),("Measured 31px patch families; overlay",overlay)]):
        x=12+i*836
        draw.text((x,43),label,font=font,fill="white")
        page.paste(Image.fromarray(arr).resize((824,600),Image.Resampling.LANCZOS),(x,68))
    draw.text((12,681),"Cyan: relatively smooth | Amber: relatively rough | Gray: abstain | Uncolored: missing full XYZ support.",font=font,fill="white")
    page.save(out/"geometry-map-board.png")


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("--self-test",action="store_true")
    for name in ("rad-label","browse","xyr-label","xyr-image","out"):
        p.add_argument("--"+name,type=Path)
    args=p.parse_args()
    self_test()
    if args.self_test:
        return
    if not all((args.rad_label,args.browse,args.xyr_label,args.xyr_image,args.out)):
        p.error("Actual source paths required")
    for key,h in near["EXPECTED"].items():
        if api["sha"](getattr(args,key)) != h:
            raise ValueError("Unbound source "+key)
    camera=api["Camera"](args.rad_label,args.browse)
    ops=api["Camera"](args.xyr_label,args.browse)
    if camera.frame!=ops.frame or camera.utc!=ops.utc or any(not np.array_equal(getattr(camera,n),getattr(ops,n)) for n in "cahvor"):
        raise ValueError("Camera mismatch")
    points,valid=xyr["decode"](ops.root,args.xyr_image.read_bytes())
    _,support,_=xyr["audit_map"](points,valid,camera,camera.a)
    regions={name:observe(points,support,bounds,12) for name,bounds in REGIONS.items()}
    def median(name):
        values=[r[1] for _,_,r in regions[name] if r is not None]
        if not values:
            raise ValueError("Calibration region missing")
        return float(np.median(values))
    rock,soil=median("R1-rock-dominant"),median("S1-soil-dominant")
    if rock <= soil:
        raise ValueError("Calibration direction contradicts hypothesis")
    midpoint=(rock+soil)/2
    reserved={name:report_region(regions[name],expected,midpoint) for name,expected in
              [("R2-rock-dominant","rough"),("S2-soil-dominant","smooth")]}
    scores=[r["accuracy_on_assigned"] for r in reserved.values()]
    balanced=float(np.mean(scores)) if all(s is not None for s in scores) else None
    passed=balanced is not None and balanced>=.7 and all(r["assigned_fraction_of_attempted"]>=.3 for r in reserved.values())
    height,width=support.shape
    cells=observe(points,support,(0,0,width,height),31)
    args.out.mkdir(parents=True,exist_ok=False)
    table=args.out/"geometry-candidates.csv"
    totals={"smooth":0,"rough":0,"unknown":0}
    with table.open("w",newline="",encoding="utf-8") as stream:
        writer=csv.writer(stream,lineterminator="\n")
        writer.writerow(["raw_x","raw_y","x","y","z","rms5","rms11","rms31","span_h31","span_v31","shape_score","family"])
        for x,y,result in cells:
            if result is None:
                continue
            stats,score=result
            label=family(score,midpoint)
            totals[label]+=1
            values=[*points[y,x],*stats[:,0],*stats[-1,2:4],score]
            writer.writerow([x,y,*[format(float(v),".9g") for v in values],label])
    board(camera,cells,midpoint,args.out)
    report={"status":"HOLD","diagnostic_gate":"PASS" if passed else "FAIL",
            "calibration_medians":{"rock":rock,"soil":soil},"midpoint":midpoint,"reserved":reserved,
            "balanced_accuracy_on_assigned":balanced,"grid_attempted":len(cells),"grid_measured":sum(totals.values()),
            "grid_family_counts":totals,"source_hashes":near["EXPECTED"],"frame":camera.frame,
            "samples_sha256":hashlib.sha256(table.read_bytes()).hexdigest(),
            "board_sha256":hashlib.sha256((args.out/"geometry-map-board.png").read_bytes()).hexdigest(),
            "limits":"Retrospective photo-selected regions, not independent tests. Geometry metric includes stereo errors; coordinate convention, no verified material labels, no BRDF."}
    (args.out/"receipt.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps(report,indent=2))


if __name__=="__main__":
    main()
