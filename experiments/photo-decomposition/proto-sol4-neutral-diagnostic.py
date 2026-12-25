"""Diagnose the strict Sol4 mask failure using matched neutral shader code.

No tolerance, no production changes. The old FAIL receipt is an input.
"""
import argparse
import json
from pathlib import Path
import shutil
import numpy as np
from PIL import Image
from importlib import import_module

proto = import_module("proto-sol4-spectral-tint")


def differences(a, b, mask):
    changed = (a != b).any(axis=2)
    outside = changed & ~mask
    ys, xs = np.where(outside)
    return {
        "changed": int(changed.sum()),
        "outside": int(outside.sum()),
        "examples": [
            {"xy": [int(x), int(y)], "a": a[y, x].tolist(), "b": b[y, x].tolist()}
            for y, x in zip(ys[:10], xs[:10])
        ],
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("prior", "exe", "terrain", "assets", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    parser.add_argument("--pose", default="close-rock-patch", choices=("close-rock-patch", "targeted-rock-group", "sol4-foreground"))
    args = parser.parse_args()
    prior = args.prior.resolve()
    receipt = json.loads((prior / "receipt.json").read_text())
    if args.pose == "close-rock-patch" and receipt["diagnostic_gate"] != "FAIL":
        raise ValueError("Expected the original failed receipt")
    out = args.out.resolve()
    out.mkdir(parents=True, exist_ok=False)
    runtime = out / "runtime"
    shutil.copytree(args.exe.resolve().parent, runtime)
    exe = runtime / args.exe.name
    original_path = args.exe.resolve().parent / "shaders/pilot/local-soil.glsl"
    for path, key in ((exe, "exe_sha"), (original_path, "original_shader_sha"),
                      (args.terrain, "terrain_descriptor_sha"),
                      (args.terrain.with_suffix(".f32"), "terrain_payload_sha"),
                      (args.assets / "jezero-soil-albedo.rgba", "asset_albedo_sha"),
                      (args.assets / "jezero-soil-data.rgba", "asset_data_sha")):
        if proto.sha(path) != receipt[key]:
            raise ValueError(f"Changed input: {key}")
    original = original_path.read_text(encoding="utf-8")
    places = np.array(receipt["centers_radius"])
    factors = np.array(receipt["factors"])
    neutral = proto.candidate_shader(original, places, np.ones_like(factors))
    tinted = proto.candidate_shader(original, places, factors)
    view = prior / (args.pose + "-view.json")
    scene = prior / "scene.json"
    shader = runtime / "shaders/pilot/local-soil.glsl"
    images, runs = {}, {}
    for name, source, mode in (
        ("stock", original, "1"), ("neutral", neutral, "1"),
        ("tinted", tinted, "1"), ("neutral-repeat", neutral, "1"),
        ("tinted-repeat", tinted, "1"), ("stock-mask", original, "mask"),
        ("tinted-mask", tinted, "mask")
    ):
        images[name], runs[name] = proto.run(
            out, exe, shader, source, mode, view, scene, args.terrain.resolve(),
            args.assets.resolve(), args.pose, name)
    def load_previous(name):
        return np.asarray(Image.open(prior / args.pose / name / "01-applied.png").convert("RGB"))
    a, n, b = (images[k] for k in ("stock", "neutral", "tinted"))
    magenta = lambda m: (m[:,:,0]>250)&(m[:,:,1]<5)&(m[:,:,2]>250)
    mask = magenta(images["stock-mask"])
    result = {
        "pose": args.pose,
        "prior_receipt_sha": proto.sha(prior / "receipt.json"),
        "prior_reproduced": bool(np.array_equal(a, load_previous("before")) and
                                 np.array_equal(b, load_previous("after"))),
        "neutral_replay": bool(np.array_equal(n, images["neutral-repeat"])),
        "tinted_replay": bool(np.array_equal(b, images["tinted-repeat"])),
        "mask_identical": bool(np.array_equal(mask, magenta(images["tinted-mask"]))),
        "stock_to_tinted": differences(a, b, mask),
        "stock_to_neutral": differences(a, n, mask),
        "neutral_to_tinted": differences(n, b, mask),
        "status": "HOLD",
        "runs": runs,
    }
    if len({r["mesh_log"] for r in runs.values()}) != 1:
        raise ValueError("Rock mesh statistics changed")
    (out / "receipt.json").write_text(json.dumps(result, indent=2))
    print(json.dumps({k:v for k,v in result.items() if k!="runs"}, indent=2))


if __name__ == "__main__":
    main()
