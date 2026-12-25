"""Export unmarked gray rectification and validity from pinned stereo witness.

This is an adapter to the existing CAHVOR implementation, not another matcher.
Alpha records geometric sampling validity, not material membership.
"""
import argparse
import hashlib
import importlib.util
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image

WITNESS_SHA = "da4bcc5e8bc3859e7be4e428d5eb7d8d98566e0f3ea9a7eb5732509023708b25"
RECEIPT_SHA = "919d2037746d53a4e0fffc216b49af9b1fa9067284b7ac11c1d02e722bdbcfe7"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    p = argparse.ArgumentParser()
    for name in ("witness", "receipt", "left-label", "left-image",
                 "right-label", "right-image", "out"):
        p.add_argument("--" + name, type=Path, required=True)
    a = p.parse_args()
    if sha(a.witness) != WITNESS_SHA or sha(a.receipt) != RECEIPT_SHA:
        raise ValueError("unrecognized witness or receipt")
    sys.dont_write_bytecode = True
    spec = importlib.util.spec_from_file_location("stereo_witness", a.witness)
    m = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(m)
    receipt = json.loads(a.receipt.read_text())
    left = m.Camera(a.left_label, a.left_image)
    right = m.Camera(a.right_label, a.right_image)
    if m.metadata(left, right)["image_sha"] != receipt["metadata"]["image_sha"]:
        raise ValueError("source mismatch")
    w, h = receipt["rectified_size"]
    f = receipt["rectified_f_px"]
    # Same rectified axes and pixel centers as the pinned witness.
    ex = m.norm(right.c - left.c)
    ez = m.norm(left.a + right.a - ((left.a + right.a) @ ex) * ex)
    ey = np.cross(ez, ex)
    x, y = np.meshgrid(np.arange(w), np.arange(h))
    dirs = ez + (x - (w - 1)/2)[..., None]/f*ex + (y - (h - 1)/2)[..., None]/f*ey
    planes = [m.sample(c.gray, c.project(dirs)) for c in (left, right)]
    if int((np.isfinite(planes[0]) & np.isfinite(planes[1])).sum()) != receipt["overlap_pixels"]:
        raise ValueError("rectification overlap mismatch")
    a.out.mkdir()
    manifest = {"receipt_sha256": RECEIPT_SHA, "witness_sha256": WITNESS_SHA,
                "method": "Pinned CAHVOR bilinear sampling, BT.601 gray, truncate to uint8, alpha=255 only where sample is valid",
                "images": {}}
    for name, plane in zip(("left", "right"), planes):
        valid = np.isfinite(plane)
        gray = np.where(valid, plane, 0).clip(0,255).astype(np.uint8)
        rgba = np.stack((gray,gray,gray,valid.astype(np.uint8)*255), axis=-1)
        path = a.out / (name + "-unmarked.png")
        Image.fromarray(rgba).save(path)
        manifest["images"][name] = sha(path)
    (a.out / "export.json").write_text(json.dumps(manifest, indent=2))


if __name__ == "__main__":
    main()
