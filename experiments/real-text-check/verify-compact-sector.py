"""Verify private 1280x720/1x-MSAA Vulkan frames at the deterministic pair camera."""
import argparse
from pathlib import Path
import re
import numpy as np
from PIL import Image

parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument("root",type=Path)
parser.add_argument("--fixed-pair",action="store_true",required=True,
                    help="Confirm all four launches used the identical scene/assets and PLANETARY_ROBOT_VIEW=pair.")
root=parser.parse_args().root

# robot-00.png is made by RobotPilot.View(stage,"pair",0) and a new
# WalkCamera without any time-stepped settling. The first live frame
# (01-applied.png) is NOT a same-pose witness.
def signature(mode):
    folder=root/mode
    assert list(sorted(p.name for p in folder.glob("robot-*.png")))==["robot-00.png"], "not a single fixed robot frame"
    log=(folder/"log.txt").read_text(encoding="utf-8-sig")
    def line(pattern):
        result=re.search(pattern,log,re.M)
        assert result is not None, f"{mode}: missing scene evidence {pattern}"
        return result.group(1)
    expected_paint="Provenance" if mode.startswith("prov-") else "Material"
    assert line(r"^SECTOR source=.* paint=(\w+)")==expected_paint, f"{mode}: wrong paint"
    assert ("COMPACT SECTOR HUD:" in log)==(mode=="on"), f"{mode}: wrong compact flag"
    return tuple(line(pattern) for pattern in (
        r"^(SECTOR source=.*) paint=",
        r"^(ROVER support clearance metres: .*)$",
        r"^(HELICOPTER support clearance metres: .*)$",
        r"^(ROBOTS .* triangles)$",
        r"^RELOAD Applied\(\d+\); showing (sun azimuth [^;]+);",
    ))

modes=("off","on","prov-off","prov-on")
signatures=[signature(mode) for mode in modes]
assert all(s==signatures[0] for s in signatures[1:]), "fixed pair prerequisites differ"
def rgb(mode):
    return np.asarray(Image.open(root/mode/"robot-00.png").convert("RGB"))

off,on=rgb("off"),rgb("on")
assert off.shape==on.shape==(720,1280,3)
# Installed Segoe UI real-text-check measured old geometry at x27..832,
# y185..301 and new opaque panel at x1002..1270, y624..710.
# One pixel conservative border for raster edges.
old=np.zeros((720,1280),bool)
old[184:302,26:833]=True
panel=np.zeros_like(old)
panel[623:711,1001:1271]=True
changed=np.any(off!=on,axis=2)
assert not (changed&~(old|panel)).any(),"non-HUD pixels changed"
assert (changed&old).sum()>0 and (changed&panel).sum()>0,"not both old and new HUDs changed"
assert np.array_equal(rgb("prov-off"),rgb("prov-on")),"diagnostic provenance changed"
print(f"PASS fixed pair robot-00.png: old labels changed {(changed&old).sum()}, new panel {(changed&panel).sum()}, total {changed.sum()}, outside 0; provenance exact")
