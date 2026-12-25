"""Sparse cross-view appearance families; not semantic materials or albedo."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import runpy

import numpy as np
from PIL import Image, ImageDraw, ImageFont

cross = runpy.run_path(str(Path(__file__).with_name("cross-view-radiance.py")))
PALETTE = np.array([[58, 183, 210], [239, 177, 71], [176, 127, 232]], np.uint8)
UNKNOWN = np.array([112, 112, 112], np.uint8)


def chromaticity(rgb):
    if not np.isfinite(rgb).all() or (rgb <= 0).any():
        raise ValueError("Nonpositive or nonfinite radiance")
    log = np.log(rgb)
    return log[:, [0, 2]] - log[:, [1, 1]]


def classify(samples, centers):
    distance = ((samples[:, None] - centers[None, :]) ** 2).sum(axis=2)
    ranked = np.argsort(distance, axis=1, kind="stable")
    first, second = ranked[:, 0], ranked[:, 1]
    rows = np.arange(len(samples))
    return first, distance[rows, second] - distance[rows, first]


def fit(left_train):
    features = chromaticity(left_train)
    origin = np.median(features, axis=0)
    scale = np.median(abs(features - origin), axis=0)
    if (scale <= 1e-9).any():
        raise ValueError("Cannot distinguish appearance families")
    samples = (features - origin) / scale
    order = np.argsort(samples[:, 0] - samples[:, 1], kind="stable")
    centers = samples[order[[len(order)//6, len(order)//2, 5*len(order)//6]]].copy()
    for _ in range(25):
        label, _ = classify(samples, centers)
        if any(not (label == k).any() for k in range(3)):
            raise ValueError("Empty appearance family")
        updated = np.stack([samples[label == k].mean(axis=0) for k in range(3)])
        if np.array_equal(updated, centers):
            break
        centers = updated
    return origin, scale, centers


def assess(left, right, model):
    origin, scale, centers = model
    a, am = classify((chromaticity(left) - origin) / scale, centers)
    b, bm = classify((chromaticity(right) - origin) / scale, centers)
    residual = np.max(abs(np.log(left) - np.log(right)), axis=1)
    stable = (a == b) & (residual <= .15) & (am >= .25) & (bm >= .25)
    return a, b, am, bm, residual, stable


def self_test():
    rgb = np.array([[2., 1., 1.], [1., 1., 1.], [1., 1., 2.]])
    assert np.allclose(chromaticity(rgb), chromaticity(rgb * 3.))
    model = np.zeros(2), np.ones(2), chromaticity(rgb)
    left = np.array([[2., 1., 1.], [2., 1., 1.], [2., 1., 1.], [np.sqrt(2), 1., 1.]])
    right = np.array([[2., 1., 1.], [1., 1., 2.], [4., 2., 2.], [np.sqrt(2), 1., 1.]])
    *_, stable = assess(left, right, model)
    assert stable.tolist() == [True, False, False, False]
    # Explicit test of the train-only fitting contract: held-out input is absent.
    train = np.array([[1., 1., 2.], [1.02, 1., 2.01], [1., 1., 1.],
                      [.99, 1., 1.01], [2., 1., 1.], [2.01, 1., .99]])
    first = fit(train)
    assert all(np.array_equal(a, b) for a, b in zip(first, fit(train)))
    print("PASS gain-invariant chromaticity, label disagreement, radiance residual, margin, deterministic fit")


def draw_map(camera, xs, ys, a, b, train, stable, out):
    shape = camera.rgb.shape[:2] + (3,)
    left = np.zeros(shape, np.uint8)
    right = left.copy()
    agreed = left.copy()
    # Only held-out centers are in the acceptance panel. No interpolation.
    for target, values, mask in [(left, PALETTE[a], ~train), (right, PALETTE[b], ~train),
                                 (agreed, np.where(stable[:, None], PALETTE[a], UNKNOWN), ~train)]:
        for dy in range(-1, 2):
            for dx in range(-1, 2):
                target[ys[mask]+dy, xs[mask]+dx] = values[mask]
    crop = (max(0, xs.min()-25), max(0, ys.min()-25),
            min(shape[1], xs.max()+26), min(shape[0], ys.max()+26))
    w = 570
    h = round(w * (crop[3]-crop[1]) / (crop[2]-crop[0]))
    page = Image.new("RGB", (2*w+36, 2*h+162), (18,24,32))
    draw = ImageDraw.Draw(page)
    title = ImageFont.truetype("segoeui.ttf", 24)
    font = ImageFont.truetype("segoeui.ttf", 18)
    draw.text((12,8), "Sol 4 | Candidate material map (observed appearance)", font=title, fill="white")
    for i, (label, image) in enumerate([("NASA left context", camera.rgb), ("Reserved: left families", left),
                                        ("Reserved: right families", right), ("Reserved: stable agreement / unknown", agreed)]):
        x, y = 12+(i%2)*(w+12), 50+(i//2)*(h+30)
        draw.text((x,y), label, font=font, fill="white")
        page.paste(Image.fromarray(image).crop(crop).resize((w,h), Image.Resampling.NEAREST), (x,y+25))
    y = 2*h+117
    for i, name in enumerate(("A", "B", "C")):
        x = 12+80*i
        draw.rectangle((x,y,x+18,y+18), fill=tuple(PALETTE[i]))
        draw.text((x+25,y),name,font=font,fill="white")
    draw.text((260,y),"Gray: uncertain | Black: no evaluated sample",font=font,fill="white")
    draw.text((12,y+24),"Anonymous chromaticity families; no rock/dust label, albedo, or continuous coverage implied.",font=font,fill="white")
    page.save(out / "material-map-board.png")


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--self-test", action="store_true")
    for name in ("pair", "right-reference", "geometry", "context", "out"):
        p.add_argument("--"+name, type=Path)
    args = p.parse_args()
    self_test()
    if args.self_test:
        return
    if not all((args.pair, args.right_reference, args.out)):
        p.error("pair, right-reference and out required")
    camera,xs,ys,xyz,left,right,train,counts,metadata,lids = cross["sample_observations"](
        args.pair, args.right_reference, args.geometry, args.context)
    if min(counts["calibration"], counts["reserved"]) < 100:
        raise ValueError("Insufficient observations")
    model = fit(left[train])
    a,b,am,bm,residual,stable = assess(left,right,model)
    test = ~train
    per_class = [int((test & stable & (a==k)).sum()) for k in range(3)]
    agreement = float((a[test] == b[test]).mean())
    coverage = float(stable[test].mean())
    consistency_pass = agreement >= .8 and coverage >= .25 and min(per_class) >= 100
    args.out.mkdir(parents=True, exist_ok=False)
    table = args.out / "material-candidates.csv"
    with table.open("w", newline="", encoding="utf-8") as file:
        writer = csv.writer(file, lineterminator="\n")
        writer.writerow(["raw_x","raw_y","x_m","y_m","z_m","split","left_family","right_family",
                         "left_margin","right_margin","max_log_rgb_residual","disposition"])
        for i in range(len(xs)):
            writer.writerow([int(xs[i]),int(ys[i]),*(format(float(v),".9g") for v in xyz[i]),
                             "calibration" if train[i] else "reserved",int(a[i]),int(b[i]),
                             *(format(float(v),".9g") for v in (am[i],bm[i],residual[i])),
                             "stable_appearance" if stable[i] else "unknown"])
    draw_map(camera,xs,ys,a,b,train,stable,args.out)
    report = {"status":"HOLD", "appearance_consistency_gate":"PASS" if consistency_pass else "FAIL",
              "counts":counts,"held_out_agreement":agreement,"held_out_stable_coverage":coverage,
              "held_out_stable_counts":per_class,"calibration_model":[v.tolist() for v in model],
              "source_hashes":cross["EXPECTED"],"camera_metadata":metadata,"source_lids":lids,
              "samples_sha256":hashlib.sha256(table.read_bytes()).hexdigest(),
              "board_sha256":hashlib.sha256((args.out/"material-map-board.png").read_bytes()).hexdigest(),
              "limits":"Anonymous appearance classes only, no semantic material/albedo. Right-only occlusion unknown. Reserved tiles are not independent acquisitions."}
    (args.out/"receipt.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
    print(json.dumps({k:report[k] for k in ("status","appearance_consistency_gate","held_out_agreement","held_out_stable_coverage","held_out_stable_counts")},indent=2))


if __name__ == "__main__":
    main()
