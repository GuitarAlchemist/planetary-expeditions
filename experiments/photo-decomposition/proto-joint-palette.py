"""Deterministic joint spectral population recipe: reference only, no material."""
import argparse
import csv
import hashlib
import json
import runpy
from collections import defaultdict
from pathlib import Path

import numpy as np

base=runpy.run_path(str(Path(__file__).with_name("proto-spectral-palette.py")))
formation=runpy.run_path(str(Path(__file__).with_name("proto-formation-palette.py")))
FORMATION_SHA="276c65f25413dad7e776ce7dae7de3e5cbeaf8dca6cab2946d435a759025db01"
SEED=43
N=256


def indices(n,key,count=N):
    if n<=0 or count<=0:raise ValueError("empty recipe")
    digest=hashlib.sha256(json.dumps([SEED,*key],separators=(",",":")).encode()).digest()
    seed=int.from_bytes(digest[:8],"little")
    rng=np.random.default_rng(seed)
    cycle=[]
    while len(cycle)<count:
        cycle.extend(rng.permutation(n).tolist())
    return np.array(cycle[:count],dtype=int)


def energy(a,b):
    # Biased V-statistic: both empirical populations are equally weighted.
    def distance(x,y):
        return float(np.linalg.norm(x[:,None,:]-y[None,:,:],axis=2).mean())
    return max(0.,2*distance(a,b)-distance(a,a)-distance(b,b))


def exact_membership(samples,train):
    known={tuple(row) for row in train}
    return all(tuple(row) in known for row in samples)

def metrics(train,test,key):
    if not np.isfinite(train).all() or not np.isfinite(test).all() or (train<=0).any() or (test<=0).any():
        raise ValueError("invalid spectrum")
    idx=indices(len(train),key)
    actual=train[idx]
    median=np.repeat(np.median(train,axis=0)[None,:],N,axis=0)
    logged=np.log(train)
    center=np.median(logged,axis=0)
    mad=np.maximum(np.median(abs(logged-center),axis=0),1e-6)
    standard=lambda a:(np.log(a)-center)/mad
    candidate_distance=energy(standard(actual),standard(test))
    median_distance=energy(standard(median),standard(test))
    def coverage(a):
        lo,hi=np.percentile(a[:,:3],[10,90],axis=0)
        return ((test[:,:3]>=lo)&(test[:,:3]<=hi)).mean(axis=0).tolist()
    return {"empirical_distance":candidate_distance,"median_distance":median_distance,
            "relative_reduction":1-candidate_distance/median_distance if median_distance>0 else None,
            "empirical_rgb_coverage":coverage(actual),"median_rgb_coverage":coverage(median),
            "exact_membership":exact_membership(actual,train)},idx,actual


def self_test():
    train=np.array([[.1,.2],[.1,.2],[.3,.6],[.3,.6]])
    test=train.copy()
    result,i,actual=metrics(train,test,("demo","multimodal"))
    assert result["empirical_distance"]<result["median_distance"] and result["exact_membership"]
    assert np.array_equal(i,indices(len(train),("demo","multimodal")))
    assert np.array_equal(actual[:,1],actual[:,0]*2)
    assert not exact_membership(np.array([[.1,.6]]),train)
    for invalid in (np.zeros_like(train), train*np.nan):
        try:metrics(invalid,test,("demo","bad"))
        except ValueError:pass
        else:raise AssertionError("invalid spectrum accepted")
    print("PASS joint multimodal sampling, exact channel relationships, seed replay, invalid spectrum rejection")


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument("--self-test",action="store_true")
    for arg in ("csv","doc","formation-receipt","out"):p.add_argument("--"+arg,type=Path)
    a=p.parse_args();self_test()
    if a.self_test:return
    if not all((a.csv,a.doc,a.formation_receipt,a.out)):p.error("all sources required")
    if base["sha"](a.csv)!=base["CSV_SHA"] or base["sha"](a.doc)!=base["DOC_SHA"] or base["sha"](a.formation_receipt)!=FORMATION_SHA:
        raise ValueError("unbound source")
    receipt=json.loads(a.formation_receipt.read_text())
    whitelist={(row["formation"],row["family"]):row for row in receipt["regions"] if row["status"]=="OBSERVED_REFERENCE"}
    if len(whitelist)!=16:raise ValueError("unexpected formation support")
    grouped=defaultdict(list)
    with a.csv.open(encoding="utf-8-sig",newline="") as f:
        for row in csv.DictReader(f):
            _,observed=base["observe"](row)
            if observed is not None:
                sol,seq,rsm,label,vec,_,stratum=observed
                key=(stratum,base["LABELS"][label])
                if key in whitelist:grouped[(*key,sol,seq,rsm)].append(vec)
    by_recipe=defaultdict(list)
    for key,samples in sorted(grouped.items()):
        by_recipe[key[:2]].append((key[2:],np.median(samples,axis=0)))
    recipes=[];rows=[]
    for key,expected in sorted(whitelist.items()):
        groups=by_recipe[key]
        a_train=[(k,v) for k,v in groups if not base["split"](k[0])]
        a_test=[(k,v) for k,v in groups if base["split"](k[0])]
        if (len(a_train),len(a_test))!=(expected["calibration_groups"],expected["reserved_groups"]):
            raise ValueError("reference group count mismatch")
        if {k[0] for k,_ in a_train}&{k[0] for k,_ in a_test}:
            raise ValueError("day leakage")
        train=np.stack([v for _,v in a_train]);test=np.stack([v for _,v in a_test])
        result,idx,samples=metrics(train,test,key)
        if not result["exact_membership"]:raise ValueError("candidate invented an observation")
        rows.append({"formation":key[0],"family":key[1],"train_groups":len(train),"reserved_groups":len(test),**result})
        recipes.append({"formation":key[0],"family":key[1],"seed":SEED,"samples":[{"sol":a_train[i][0][0],"sequence":a_train[i][0][1],"rsm":a_train[i][0][2],"spectrum":v.tolist()} for i,v in zip(idx,samples)]})
    a.out.mkdir(exist_ok=False,parents=True)
    recipe_file=a.out/"joint-palette-recipes.json"
    typed={"schema":"planetary-joint-spectral-references/1","status":"HOLD","renderAllowed":False,"materialStatus":"NOT_MEASURED",
           "dataset":base["DOI"],"license":"CC BY 4.0","source_sha":base["CSV_SHA"],"formation_receipt":FORMATION_SHA,
           "filter_order":receipt["filter_order"],"units":receipt["units"],"sample_count":N,"recipes":recipes}
    recipe_file.write_text(json.dumps(typed,separators=(",",":")),encoding="utf-8")
    e=float(np.mean([row["empirical_distance"] for row in rows]))
    m=float(np.mean([row["median_distance"] for row in rows]))
    wins=sum(row["empirical_distance"]<row["median_distance"] for row in rows)
    reduction=1-e/m
    report={"status":"HOLD","distribution_gate":"PASS" if wins>=12 and reduction>=.2 else "FAIL",
            "dataset":base["DOI"],"source_sha256":base["CSV_SHA"],"formation_receipt_sha256":FORMATION_SHA,
            "recipes_sha256":base["sha"](recipe_file),"numpy_version":np.__version__,"sample_count":N,
            "macro_empirical_distance":e,"macro_median_distance":m,"macro_relative_reduction":reduction,"wins":wins,
            "rows":rows,"limit":"Calibration pointing-level R* observations, no channel mixing, no material or render approval."}
    (a.out/"receipt.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps({k:v for k,v in report.items() if k!="rows"},indent=2))
    for row in rows:
        print(row["formation"],row["family"],round(row["empirical_distance"],4),round(row["median_distance"],4),round(row["relative_reduction"],4))


if __name__=="__main__":
    main()
