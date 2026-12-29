"""Puts one fault at a time into a copy of the sources and expects the checks to fail.
   python3 faults.py REPO WORK ROBOT_ASSETS TILE.json [--build CMD]   CMD gets the copy's folder and the project."""
import os, shutil, subprocess, sys
from concurrent.futures import ThreadPoolExecutor

repo, work, assets, tile = map(os.path.abspath, sys.argv[1:5])
build = sys.argv[sys.argv.index("--build") + 1] if "--build" in sys.argv else None
only = [int(i) for i in sys.argv[sys.argv.index("--only") + 1].split(",")] if "--only" in sys.argv else None
A = "src/PlanetaryExpeditions/"
R, D, P, T = A + "Terrain/Rocks/SolidRocks.cs", A + "Ingenuity/RoverDrive.cs", A + "Ingenuity/RobotPilot.Rover.cs", A + "Terrain/TerrainTile.cs"
faults = [
    ("the list misses the first stones", T, "mesh.Skip(firstRockVertex)", "mesh.Skip(firstRockVertex + 6000)"),
    ("the buried part counts as height", R, "if (ground(p.X, -p.Z) is { } g) height = MathF.Max(height, p.Y - g);", "height = high.Y - low.Y;"),
    ("only rocks of 25 cm stop the rover", D, "new(.05f, .15f, LargestGap)", "new(.25f, .15f, .25f)"),
    ("every pebble stops it", D, "new(.05f, .15f, LargestGap)", "new(.05f, 0, LargestGap)"),
    ("only the end of a step is looked at", D, "Math.Max(1, (int)MathF.Ceiling((Vector2.Distance(from, to)", "Math.Min(1, (int)MathF.Ceiling((Vector2.Distance(from, to)"),
    ("a refused turn still turns", D, "            if (block != RoverBlock.None) return block;\n        }\n\n        (_pose", "            if (block != RoverBlock.None) { Heading = heading; return block; }\n        }\n\n        (_pose"),
    ("the wheels move on while the body is refused", D, "            if (block != RoverBlock.None) return block;\n        }\n\n        (_pose", "            if (block != RoverBlock.None) { Motion = _fromParked * pose; return block; }\n        }\n\n        (_pose"),
    ("turning is not looked at", D, "if (_rocks is null || _underside is null) return RoverBlock.None;\n        foreach", "if (_rocks is null || _underside is null || pose.M31 != _pose.M31) return RoverBlock.None;\n        foreach"),
    ("unknown counts as free", D, "return RoverBlock.UnknownRocks;", "break;"),
    ("the rover's left and right are swapped for rocks", R, "Vector3 right = new(stand.M11, stand.M12, stand.M13)", "Vector3 right = -new Vector3(stand.M11, stand.M12, stand.M13)"),
    ("the wheels' names are swapped", P, "middle.X < 0 ? 0 : 3", "middle.X < 0 ? 3 : 0"),
    ("a rover in a rock is stuck", D, "is { } hit) _leaving.Add(hit.Rock.Id);", "is { } hit && _leaving.Add(hit.Rock.Id) && !_leaving.Remove(hit.Rock.Id)) break;"),
    ("a rock once left stays open", D, "if (_leaving.Count > 0) _leaving.RemoveWhere(id => !StandsIn(id));", ""),
    ("a wheel may sink in 5 cm", R, "Touch = .005f", "Touch = .05f"),
    ("a large rock is filed under its first square metre only", R, "x <= ToBin(rock.High.X); x++", "x <= ToBin(rock.Low.X); x++"),
    ("the old place is looked at instead of the new one", D, "Rock = _rocks.Deepest(_underside, pose, Rocky, _leaving);", "Rock = _rocks.Deepest(_underside, _pose, Rocky, _leaving);"),
    ("a mission's obstacle is lost with the mesh", D, "_rocks = _obstacles.Count == 0 ? value", "_rocks = value is not null && _meshRocks == value ? value"),
    ("the reason is lost when the rover slides on", D, "        Rock = rock; // of", "        // of"),
    ("the belly is left out", P, "parts[0].AddRange(roverBody.Select(v => v.Position));", "parts[0].AddRange(wheels.Select(v => v.Position + Vector3.UnitY));"),
    ("a tilt is ignored", R, "up = new(stand.M21, stand.M22, stand.M23)", "up = Vector3.UnitY"),
]

def run(slot, jobs):
    out = []
    copy = os.path.join(work, f"copy{slot}")
    if not os.path.exists(copy): shutil.copytree(repo, copy, ignore=shutil.ignore_patterns(".git", "assets", "data"))
    for number in jobs:
        name, file, old, new = faults[number]
        path = os.path.join(copy, file)
        good = open(path, encoding="utf-8", newline="").read()
        crlf = "\r\n" in good
        text = good.replace("\r\n", "\n")
        if text.count(old) != 1: out.append((number, name, f"NOT APPLIED ({text.count(old)} places)")); continue
        text = text.replace(old, new)
        open(path, "w", encoding="utf-8", newline="").write(text.replace("\n", "\r\n") if crlf else text)
        project = "experiments/solid-rocks"
        command = [build, copy, project] if build else ["dotnet", "build", os.path.join(copy, project), "-c", "Release"]
        made = subprocess.run(command, capture_output=True, text=True)
        if "Build succeeded" not in made.stdout: verdict = "DOES NOT BUILD " + made.stdout[-300:]
        else:
            seen = subprocess.run([os.environ.get("DOTNET", "dotnet"), os.path.join(copy, project, "bin/Release/net11.0/SolidRocksCheck.dll"), assets, tile], capture_output=True, text=True)
            failed = [l[5:].split(":")[0] for l in seen.stdout.splitlines() if l.startswith("FAIL ") and "solid-rock checks" not in l]
            verdict = "MISSED" if seen.returncode == 0 else f"caught by {len(failed)}: {failed[0]}" if failed else "caught: it stops with an error"
        out.append((number, name, verdict))
        open(path, "w", encoding="utf-8", newline="").write(good)
    return out

jobs = only or list(range(len(faults)))
slots = 4
with ThreadPoolExecutor(slots) as pool: results = sorted(sum(pool.map(run, range(slots), [jobs[i::slots] for i in range(slots)]), []))
for number, name, verdict in results: print(f"{number:2} {name}: {verdict}")
caught = sum(v.startswith("caught") for _, _, v in results)
print(f"{'PASS' if caught == len(results) else 'FAIL'} {caught} of {len(results)} faults caught.")
sys.exit(caught != len(results))
