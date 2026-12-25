#!/usr/bin/env bash
set -euo pipefail
# No Bazel installation or external dependencies. Build the exact local
# logic hash list from the official rules, in a fresh scratch folder.
repo=/root/source/repos/rattle/rattle
source_dir="$1"
scratch="$2"
mode="${3:-correct}"
crate="${4:-shadow}"
mkdir "$scratch"
cd "$repo"
compiler="$repo/build/rattle"
# A different compiler revision is a new experiment, not this receipt.
test "$(git -C "$repo" rev-parse HEAD)" = 3237c1496bb7566637d2bacf51c67d8c984d4e56
test "$(sha256sum "$compiler" | cut -d' ' -f1)" = f33002fbf311d44a0c1d4df229dbcbed5bdb06e401a992fb12f615fdc35747e0
mapfile -t mappings < <(sed -nE 's/^[[:space:]]*"\/\/([^"]+)": "([^"]+)",/\2 \1/p' bazel/BUILD.bazel)
args=()
: > "$scratch/logic.hashes"
for mapping in "${mappings[@]}"; do
  read -r name path <<< "$mapping"
  case "$path" in
    antt:std) folder=antt/lib/src;;
    antt:native) folder=antt/lib/native/src;;
    antt:collections) folder=antt/port/collections/src;;
    antt:seplogic) folder=antt/port/seplogic/src;;
    antt:reals) folder=antt/lib/reals/src;;
    antt:text) folder=antt/lib/native-text/src;;
    logic/linux/table) folder=build/call-table/src;;
    *) folder="$path/src";;
  esac
  mapfile -t files < <(cd "$folder" && find -L . -type f -name '*.antt' -printf '%P\n' | LC_ALL=C sort)
  bash bazel/hash_library.sh "$name" "$folder" "${files[@]}" >> "$scratch/logic.hashes"
  args+=(--logic "$name=$repo/$folder")
done
printf '%s\n' "logic mappings: ${#mappings[@]}"
case "$mode" in
  correct) cp "$source_dir/src/lib.rt" "$scratch/lib.rt";;
  mutant|mutant-*)
    [[ "$mode" =~ ^mutant(-[a-z0-9]+)*$ ]] || { echo "Invalid mutant name" >&2; exit 2; }
    if [ -f "$source_dir/$mode.sed" ]; then
      sed -f "$source_dir/$mode.sed" "$source_dir/src/lib.rt" > "$scratch/lib.rt"
    elif [ "$crate" = shadow ] && [ "$mode" = mutant ]; then
      sed 's/if raster < fade { raster } else { fade }/if raster < fade { fade } else { raster }/' "$source_dir/src/lib.rt" > "$scratch/lib.rt"
    else
      echo "Missing required mutation $mode.sed" >&2; exit 2
    fi
    if cmp -s "$source_dir/src/lib.rt" "$scratch/lib.rt"; then
      echo 'Mutation did not change the source' >&2; exit 2
    fi;;
  *) echo 'Expected correct or a named mutant' >&2; exit 2;;
esac
cp "$source_dir/proofs/Lib.antt" "$scratch/Lib.antt"
"$compiler" interface --crate-name "$crate" --output "$scratch/$crate.interface" "$scratch/lib.rt"
"$compiler" theorem --crate-name "$crate" --output "$scratch/$crate.theorem" --threads 2 \
  --logic-hashes "$scratch/logic.hashes" "${args[@]}" --antt "Lib.antt=$scratch/Lib.antt" "$scratch/lib.rt"

"$compiler" typing --crate-name "$crate" --output "$scratch/$crate.typing" --threads 2 \
  --logic-hashes "$scratch/logic.hashes" "${args[@]}" "$scratch/$crate.theorem"
sha256sum "$scratch/$crate.theorem" "$scratch/$crate.typing"