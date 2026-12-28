"""Checks the form of descriptions. Usage: check_descriptions.py file first last   (numbers in between that are not Pokémon or have no picture are ignored)"""
import json, pathlib, re, sys
sys.stdout.reconfigure(encoding="utf8")
root = pathlib.Path(__file__).resolve().parent.parent
art = root / ".media/sprites/sprites/pokemon/other/official-artwork"
entries = {e["Id"]: e for e in json.loads((root / "Core/dex.json").read_text("utf8"))["Entries"]}
names = {e["Name"]: e["SpeciesId"] for e in entries.values() if e["Id"] < 10000}
first, last = int(sys.argv[2]), int(sys.argv[3])
wanted = {i for i in entries if first <= i <= last and (art / f"{i}.png").exists()}
wanted -= {int(l.split(" = ")[0][1:]) for l in (root / "Core/Descriptions/same.txt").read_text("utf8").splitlines()}
found, problems = [], []
for block in re.split(r"\n(?=#)", pathlib.Path(sys.argv[1]).read_text("utf8").strip()):
    lines = [l.strip() for l in block.split("\n") if l.strip()]
    m = re.match(r"#(\d+) (.+)", lines[0])
    if not m: problems.append(f"Bad first line: {lines[0][:60]}"); continue
    i, short, full = int(m[1]), m[2], " ".join(lines[1:]); found.append(i)
    if i not in wanted: problems.append(f"{i}: not wanted here"); continue
    if not 20 <= len(short) <= 170: problems.append(f"{i}: short is {len(short)} characters")
    if not 120 <= len(full) <= 900: problems.append(f"{i}: full is {len(full)} characters")
    if not (short.endswith(".") and full.endswith(".")): problems.append(f"{i}: must end with a full stop")
    for name, species in names.items():
        if species != entries[i]["SpeciesId"] and re.search(rf"\b{re.escape(name)}\b", short + " " + full): problems.append(f"{i}: names {name}")
problems += [f"{i}: twice" for i in sorted({i for i in found if found.count(i) > 1})]
problems += [f"{i}: missing" for i in sorted(wanted - set(found))]
print("\n".join(problems) or f"Good: {len(found)} descriptions")
