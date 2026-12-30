"""Puts one fault at a time into a copy of the sources and expects the checks to fail.
   python3 faults.py REPO WORK ROBOT_ASSETS TILE.json [--build CMD]   CMD gets the copy's folder and the project."""
import os, shutil, subprocess, sys
from concurrent.futures import ThreadPoolExecutor

repo, work, assets, tile = map(os.path.abspath, sys.argv[1:5])
build = sys.argv[sys.argv.index("--build") + 1] if "--build" in sys.argv else None
only = [int(i) for i in sys.argv[sys.argv.index("--only") + 1].split(",")] if "--only" in sys.argv else None
A = "src/PlanetaryExpeditions/"
R, D, P, T = A + "Terrain/Rocks/SolidRocks.cs", A + "Ingenuity/RoverDrive.cs", A + "Ingenuity/RobotPilot.Rover.cs", A + "Terrain/TerrainTile.cs"
F, G, W, H = A + "Ingenuity/DroneFlight.Rocks.cs", A + "Ingenuity/DroneFlight.cs", A + "Exploration/WalkCamera.cs", A + "Ingenuity/RobotPilot.Drone.cs"
C, S, N = A + "Ingenuity/RoverDrive.Climb.cs", A + "Ingenuity/RoverSuspension.cs", A + "Ingenuity/RoverDrive.Wheels.cs"
faults = [
    ("the list misses the first stones", T, "mesh.Skip(firstRockVertex)", "mesh.Skip(firstRockVertex + 6000)"),
    ("the buried part counts as height", R, "if (ground(p.X, -p.Z) is { } g) height = MathF.Max(height, p.Y - g);\n                }\n\n            if (!float.IsFinite(low.X + low.Y + low.Z + high.X + high.Y + high.Z)) throw new InvalidDataException(\"A stone", "height = high.Y - low.Y;\n                }\n\n            if (!float.IsFinite(low.X + low.Y + low.Z + high.X + high.Y + high.Z)) throw new InvalidDataException(\"A stone"),
    ("only rocks of 25 cm stop the rover", D, "new(.05f, .15f, LargestGap, .05f)", "new(.25f, .15f, .25f, .05f)"),
    ("every pebble stops it", D, "new(.05f, .15f, LargestGap, .05f)", "new(.05f, 0, LargestGap, .05f)"),
    ("only the end of a step is looked at", D, "Math.Max(1, (int)MathF.Ceiling((Vector2.Distance(from, to)", "Math.Min(1, (int)MathF.Ceiling((Vector2.Distance(from, to)"),
    ("a refused turn still turns", D, "            if (block != RoverBlock.None) return block;\n        }\n\n        Roll(", "            if (block != RoverBlock.None) { Heading = heading; return block; }\n        }\n\n        Roll("),
    ("the wheels move on while the body is refused", D, "            if (block != RoverBlock.None) return block;\n        }\n\n        Roll(", "            if (block != RoverBlock.None) { Motion = _fromParked * pose; return block; }\n        }\n\n        Roll("),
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
    ("the drone lands without looking down", F, "|| CanStand(here, out _)) return here;", "|| true) return here;"),
    ("the clear place it goes to is not clear", F, "< Radius * Radius && CanStand(place, out _)", "< Radius * Radius"),
    ("the drone flies through rocks", F, "        rock = _rocks!.Deepest(Underside, stand, Rocky, leaving);", "        rock = Mode is FlightMode.Manual or FlightMode.Survey ? null : _rocks!.Deepest(Underside, stand, Rocky, leaving);"),
    ("it goes down on a rock while it moves on", F, "Y = Math.Max(next.Y, Position.Y) };\n            var upright", "Y = next.Y };\n            var upright"),
    ("a turn into a rock is taken", F, "if (InTheWay(next, Yaw, out _) != MotionLimit.None) Yaw = yawBefore;", ""),
    ("the automatic flight waits at a rock for ever", F, "Mode == FlightMode.Survey ? Math.Max", "Mode == FlightMode.Parked ? Math.Max"),
    ("the drone lands where nobody looked for rocks", F, "return MotionLimit.UnknownRocks;", "break;"),
    ("a drone parked in a rock cannot leave", F, "is { } hit) _leaving.Add(hit.Rock.Id);", "is { } hit && _leaving.Add(hit.Rock.Id) && !_leaving.Remove(hit.Rock.Id)) break;"),
    ("a rock once left stays open to the drone", F, "if (_leaving.Count > 0) _leaving.RemoveWhere", "if (_leaving.Count > 99) _leaving.RemoveWhere"),
    ("the drone's front and rear are swapped for rocks", F, "Matrix4x4.CreateRotationY(MathF.PI - yaw)", "Matrix4x4.CreateRotationY(MathF.PI + yaw)"),
    ("the drone's legs are left out", H, "return new([..heliBody.Select(", "return new([..heliBody.Take(1).Select("),
    ("a planned route ignores rocks", G, "limit=\"ROCKS\";break;", "limit=\"ROCKS\";"),
    ("the walker looks only where a step ends", W, "Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(from, to) / LookEvery))", "1"),
    ("the walker stops at every stone", W, "StepOver = .30f", "StepOver = .10f"),
    ("the walker does not go around", W, "if (_past is { } past) yield return past;", ""),
    ("the walker slides into the next rock", W, "BodyRadius + Skin - near.Distance", "BodyRadius + .1f - near.Distance"),
    ("a walker in a rock is stuck", W, "if (inside.Contains(near.Rock.Id)) continue;", ""),
    ("on ground with its own contact rocks are forgotten", W, "to != from && Clear(to.X, -to.Y) &&", "to != from &&"),
    ("only corners of a rock stop the walker", R, "Math.Clamp(Vector2.Dot(to, ab) / ab.LengthSquared(), 0, 1)", "0"),
    ("the inside of a wide top is open", R, "return count > 0 && !(left && right) ? at : nearest;", "return nearest;"),
    ("it only goes over rocks of 30 cm", S, "Highest = .40f", "Highest = .30f"),
    ("it goes over rocks of 60 cm", S, "Highest = .40f", "Highest = .60f"),
    ("a mission's obstacle is gone over", C, "is { } wall)", "is { Rock.Name: null } wall)"),
    ("a wheel jumps up a rock", C, "ClimbRate = .5f", "ClimbRate = 30f"),
    ("a wheel stays up after the rock", C, "SinkRate = 1f", "SinkRate = 0f"),
    ("it climbs until it tips over", C, "if (!level && Vector3", "if (!level && lifts.Length == 0 && Vector3"),
    ("the body goes through what the wheels do not touch", C, "Rock = Suspension.Struck(shape, pose, _rocks!, _leaving);", "Rock = null;"),
    ("the arms stay with the body", C, "_fromParked * (arm * _pose)", "_fromParked * (_shape.Body * _pose)"),
    ("the two rockers turn the same way", S, "side == 0 ? joints[3] : -joints[3]", "joints[3]"),
    ("a bogie turns around the wrong point", S, "new(0, Bogie.X, Bogie.Y)) * arms", "new(0, 0, 0)) * arms"),
    ("a leap looks only where it ends", C, "if (looks > 1) return Leap(from, to, turn, heading, looks);", ""),
    ("half of a refused leap is taken", C, "            (_pose, Heading, _lifts, _shape, Motion, Arms, _steers, Necks, _rolls) = (pose, start, lifts, shape, motion, arms, steers, necks, rolls);\n", ""),
    ("a wheel hangs in the air when the keys are let go", C, "if (Arms is null || _shape is null || _rocks is null) return;", "return;"),
    ("turning on the spot it jumps up a rock", C, "LargestSideStep = LargestGap", "LargestSideStep = 1f"),
    ("rockers and bogies are mixed up", S, "+ (rocker ? 0 : 1);", "+ (rocker ? 1 : 0);"),
    ("the front wheels go with the bogies", S, "+ (wheel % 3 == 2 ? 0 : 1);", "+ (wheel % 3 == 0 ? 0 : 1);"),
    ("only the middle of the tread feels rocks", S, "_radii[wheel], HalfWidth, Felt, leaving)", "_radii[wheel], .02f, Felt, leaving)"),
    ("unknown counts as free for the arms", C, "return RoverBlock.UnknownRocks;", "break;"),
    ("with the rocks gone it stays up", D, "if (_rocks is null) OnEvenGround();", ""),
    ("a rover put into a rock is lifted by it", D, ": Intruder(_leaving)) is", ": null) is"),
    ("a wheel that sinks forgets the others", C, "needed.Where((lift, i) => lift < least[i]).Any() ? Rest(pose, steers, least).Lifts : needed;", "[.. needed.Select((lift, i) => MathF.Max(lift, least[i]))];"),
    ("the wheels turn the wrong way", N, "MathF.Sign(side) * d", "-MathF.Sign(side) * d"),
    ("the wheels turn too fast", N, "d.Length() / wheels.Radii[i]", "d.Length() / (.9f * wheels.Radii[i])"),
    ("up a rock a wheel turns only as far as it gets ahead", N, "d.Length() / wheels", "new Vector2(d.X, d.Z).Length() / wheels"),
    ("on the spot all wheels turn the same way", N, "side = Vector2.Dot(way[i], new(MathF.Sin(steers[i]), MathF.Cos(steers[i])))", "side = 1"),
    ("a refused wheel spins", C, "        var steers = Steered(to, heading, SteerRate);\n", "        var steers = Steered(to, heading, SteerRate); _rolls = [.. _rolls.Select(r => r + .1f)];\n"),
    ("a wheel slides back down a rock", N, "is { } rock) side", "is { Depth: > 9 } rock) side"),
    ("a wheel rolls up while it goes back down", N, "Vector3.Cross(middle - rock.Place, d)", "Vector3.Cross(d, middle - rock.Place)"),
    ("the corner wheels are steered the wrong way", N, "Math.Clamp(along - _steers[i]", "Math.Clamp(-along - _steers[i]"),
    ("the corner wheels are steered at once", N, "-most, most)", "-9, 9)"),
    ("the corner wheels stay turned after a bend", N, "if (!Steering || Way(to, heading) is not { } way) return _steers;", "if (!Steering || heading == Heading || Way(to, heading) is not { } way) return _steers;"),
    ("the rear wheels are steered like the front ones", N, "return _steers[i] + Math", "if (i % 3 == 0) along = -along;\n            return _steers[i] + Math"),
    ("rocks are felt with straight wheels", S, "var axle = shape.AxleOf(wheel);\n        var up", "var axle = shape.Axle;\n        var up"),
    ("a neck stays behind when its wheel is steered", S, "Arms + 1 + (middle.X < 0 ? 0 : 2) + neck : (middle", "(middle.X < 0 ? 1 : 3) + (neck == 1 ? 0 : 1) : (middle"),
    ("front and rear necks are mixed up", S, "0 => wheel / 3 * 2, 2 => (wheel / 3 * 2) + 1", "2 => wheel / 3 * 2, 0 => (wheel / 3 * 2) + 1"),
    ("a corner wheel is steered beside its middle", S, "CreateRotationY(steers[i], _middles[i])", "CreateRotationY(steers[i], _middles[i] + new Vector3(.05f, 0, 0))"),
    ("a refused leap leaves the wheels turned", C, "necks, rolls);", "necks, _rolls);"),
    ("everything is on unless told otherwise", R, 'null or "" => Environment.GetEnvironmentVariable(All) == "1"', 'null or "" => Environment.GetEnvironmentVariable(All) != "0"'),
    ("the rocks stop the rover by default", R, "ForRover => RobotSwitches.On(Variable)", 'ForRover => Environment.GetEnvironmentVariable(Variable) != "0"'),
    ("the wheels turn by default", S, "Rolls => RobotSwitches.On(RollVariable)", 'Rolls => Environment.GetEnvironmentVariable(RollVariable) != "0"'),
    ("climbing comes with the rocks", S, "Enabled => RobotSwitches.On(Variable)", "Enabled => RobotSwitches.On(SolidRocks.Variable)"),
    ("the walker's switch is the drone's", R, "RobotSwitches.On(RobotSwitches.Walker)", "RobotSwitches.On(RobotSwitches.Drone)"),
    ("one switch out is not kept out", R, '        _ => false,\n    };\n}', '        _ => Environment.GetEnvironmentVariable(All) == "1",\n    };\n}'),
    ("only the high part of a dune is kept", R, "if (height > 0) pieces.Add", "if (height > .25f) pieces.Add"),
    ("a dune stops the rover like a rock", C, "RoverSuspension.Highest, float.PositiveInfinity)", "RoverSuspension.Highest, 0)"),
    ("no wheel feels a dune", R, "rock.Sand ? rock.Height >= Sand : rock.Name", "rock.Sand ? false : rock.Name"),
    ("a dune over 30 cm stops the rover", C, "HighestDune = .6f", "HighestDune = .3f"),
    ("any dune is gone over", C, "HighestDune = .6f", "HighestDune = 6f"),
    ("a rover parked on a stone or a dune stays in it", D, "if (Suspension is not null) StandOnThem();", ""),
    ("only a dune lifts the parked rover", C, "(ReadOnlySpan<bool>)[false, true]", "(ReadOnlySpan<bool>)[true]"),
    ("a stone it can't stand on keeps it in the dune", C, "(ReadOnlySpan<bool>)[false, true]", "(ReadOnlySpan<bool>)[false]"),
    ("a parked rover is put on any stone or wall", C, "(!onlySand && rock.Name is null && rock.Height <= LargestGap)", "!onlySand"),
    ("the walker wades through the dunes", W, "Rocks?.Top(x, z, sand: true) is { } sand ? MathF.Max(ground, sand) : ground", "ground"),
    ("the walker steps onto every stone", R, "if ((sand && !rock.Sand) || x", "if (x"),
    ("a dune is called a rock", R, 'Sand ? "dune" : french', 'Sand && !french ? "rock" : french'),
    ("Ingenuity lands in a dune", F, "new(.05f, 0, .05f, .05f)", "new(.05f, 0, .05f, 9f)"),
    ("the dunes are there by default", A + "Sites/SiteStones.cs", "Dunes => RobotSwitches.On(DunesVariable)", 'Dunes => Environment.GetEnvironmentVariable(DunesVariable) != "0"'),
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
