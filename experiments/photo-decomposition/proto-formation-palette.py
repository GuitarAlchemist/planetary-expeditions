"""Formation-conditioned R* reference distributions, not PBR material recipes."""
import argparse
import csv
import json
from collections import defaultdict
from pathlib import Path
import runpy

import numpy as np

base=runpy.run_path(str(Path(__file__).with_name("proto-spectral-palette.py")))


def make_recipes(observations):
    grouped=defaultdict(list)
    for sol,seq,rsm,label,vec,_,formation in observations:
        grouped[(formation or "unclassified",label,sol,seq,rsm)].append(vec)
    by_family=defaultdict(list)
    for (formation,label,sol,seq,rsm),rows in sorted(grouped.items()):
        by_family[(formation,label)].append((sol,np.median(rows,axis=0)))
    out=[]
    for (formation,label),groups in sorted(by_family.items()):
        train=[v for sol,v in groups if not base["split"](sol)]
        test=[v for sol,v in groups if base["split"](sol)]
        row={"formation":formation,"family":base["LABELS"][label],"calibration_groups":len(train),
             "reserved_groups":len(test),"source_sha256":base["CSV_SHA"],"status":"NOT_MEASURED"}
        if formation!="unclassified" and len(train)>=10 and len(test)>=5:
            lo,med,hi=np.percentile(train,[10,50,90],axis=0)
            observed=np.array(test)
            row.update(status="OBSERVED_REFERENCE",p10=lo.tolist(),median=med.tolist(),p90=hi.tolist(),
                       held_out_median=np.median(test,axis=0).tolist(),
                       held_out_rgb_coverage=((observed[:,:3]>=lo[:3])&(observed[:,:3]<=hi[:3])).mean(axis=0).tolist())
        out.append(row)
    return out


def self_test():
    # Missing formation support stays NOT_MEASURED even with enough samples.
    obs=[(i,"a","1",0,np.ones(15),.1,"") for i in range(31)]
    obs.extend((i,"a","1",0,np.ones(15),.1,"Maaz") for i in range(31))
    rows=make_recipes(obs)
    assert rows[0]["status"]=="OBSERVED_REFERENCE" and rows[1]["status"]=="NOT_MEASURED"
    assert rows[0]["median"]==[1.]*15 and "median" not in rows[1]
    print("PASS reference support gate, unclassified provenance refuses location recipe")


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument("--self-test",action="store_true")
    for name in ("csv","doc","out"):p.add_argument("--"+name,type=Path)
    a=p.parse_args();self_test()
    if a.self_test:return
    if not all((a.csv,a.doc,a.out)):p.error("Sources required")
    if base["sha"](a.csv)!=base["CSV_SHA"] or base["sha"](a.doc)!=base["DOC_SHA"]:raise ValueError("Unbound sources")
    with a.csv.open(encoding="utf-8-sig",newline="") as f:
        observations=[result for row in csv.DictReader(f) for reason,result in [base["observe"](row)] if result is not None]
    rows=make_recipes(observations)
    report={"schema":"planetary-spectral-reference-library/1","status":"HOLD","renderAllowed":False,
            "dataset":base["DOI"],"license":"CC BY 4.0","source_sha256":base["CSV_SHA"],"documentation_sha256":base["DOC_SHA"],
            "filter_order":["R0/L0_R","R0/L0_G","R0/L0_B",*base["NARROW"]],"units":"R* approximate incidence-corrected radiance factor",
            "regions":rows,"materialStatus":"NOT_MEASURED"}
    a.out.mkdir(parents=True,exist_ok=False)
    (a.out/"receipt.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    for row in rows:
        print(row["status"],row["formation"],row["family"],row["calibration_groups"],row["reserved_groups"],
              [round(v,4) for v in row.get("median",[])[:3]])
    print("Observed references",sum(r["status"]=="OBSERVED_REFERENCE" for r in rows),"of",len(rows))


if __name__=="__main__":
    main()
