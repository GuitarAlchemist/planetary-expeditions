from PIL import Image
from pathlib import Path
import argparse, hashlib, json
import numpy as np

# Native posts, no resampling or height adjustment. The patch remains the sole ground.
p = argparse.ArgumentParser()
p.add_argument("native")
p.add_argument("patch")
p.add_argument("out")
args = p.parse_args()
native = Path(args.native)
patch = Path(args.patch)
m = json.loads(patch.read_text())
sha = hashlib.sha256(native.read_bytes()).hexdigest()
assert sha == m["source"]["sha256"] == "16a1aa66c3f48c1bca252795827db7b417876217aff0f5e1aff18027fab2327b"
im = Image.open(native)
a = np.asarray(im)
assert a.dtype == np.float32
r, c = m["source"]["firstRow"], m["source"]["firstColumn"]
# 140 native posts on each side, yielding 321x321 around the measured stop.
margin = 140
rows, cols = m["rows"], m["columns"]
ring = a[r-margin:r+rows+margin, c-margin:c+cols+margin]
assert ring.shape == (rows+2*margin, cols+2*margin)
assert ring[margin:margin+rows, margin:margin+cols].astype("<f4").tobytes() == patch.with_suffix(".f32").read_bytes()
data = ring.astype("<f4").tobytes()
m["source"]["firstRow"] -= margin
m["source"]["firstColumn"] -= margin
m["localFrame"]["firstPixelEast"] -= margin*m["localFrame"]["eastPerColumn"]
m["localFrame"]["firstPixelNorth"] -= margin*m["localFrame"]["northPerRow"]
m["rows"], m["columns"] = ring.shape
m["sha256"] = hashlib.sha256(data).hexdigest()
m["visualOnly"] = {"use": "native CTX ridge context; never collision"}
valid = np.isfinite(ring) & (ring != np.float32(m["noData"]))
cells = valid[:-1,:-1]&valid[1:,:-1]&valid[:-1,1:]&valid[1:,1:]
cells[margin:margin+rows-1,margin:margin+cols-1] = False
out = Path(args.out)
out.mkdir(parents=True, exist_ok=False)
(out/"context.f32").write_bytes(data)
(out/"context.json").write_text(json.dumps(m,indent=2))
receipt = {"source_sha256": sha, "context_sha256": m["sha256"], "posts": int(ring.size), "valid": int(valid.sum()),
           "visual_cells": int(cells.sum()), "visual_triangles": int(cells.sum()*2), "walkable_cells": (rows-1)*(cols-1),
           "native_margin_posts": margin}
(out/"context-receipt.json").write_text(json.dumps(receipt,indent=2))
print(json.dumps(receipt,indent=2))
