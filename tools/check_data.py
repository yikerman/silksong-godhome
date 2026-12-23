"""Validate Godhome's tables and UI strings without running Unity."""

import json
import re
from collections import Counter
from graphlib import TopologicalSorter
from pathlib import Path
from string import Formatter

ROOT = Path(__file__).resolve().parents[1]
PLUGIN = ROOT / "src" / "Godhome"


def unique(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"Duplicate key: {key}")
        result[key] = value
    return result


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=unique)


def placeholders(text):
    names = Counter(name for _, name, _, _ in Formatter().parse(text) if name is not None)
    if set(names) != {str(i) for i in range(len(names))}:
        raise ValueError(f"Expected consecutive numbered placeholders in {text!r}")
    return names


def check_text(en, zh):
    if en.keys() != zh.keys():
        raise ValueError(f"Unpaired language keys: {sorted(en.keys() ^ zh.keys())}")
    for key, value in en.items():
        if not value.strip() or not zh[key].strip() or placeholders(value) != placeholders(zh[key]):
            raise ValueError(f"{key}: {value!r} / {zh[key]!r}")
    keys = {f"TIER_{prefix}{n}" for n in range(3) for prefix in ("", "DESC_")}
    keys.update({"BIND_NEEDLE", "BIND_MASK", "BIND_SILK"})
    for source in PLUGIN.rglob("*.cs"):
        if not {"obj", "bin"}.intersection(source.relative_to(PLUGIN).parts):
            code = source.read_text(encoding="utf-8")
            keys.update(re.findall(r'L\.(?:Get|F)\("([A-Z_0-9]+)"\s*[,)]', code))
            keys.update(re.findall(r'"((?:PAUSE_|PAN_|BANNER_|BIND_|MUSIC_OPTION|BINDING_OPTION)[A-Z_0-9]*)"', code))
    keys.discard("BIND_")
    missing = keys - en.keys()
    if missing:
        raise ValueError(f"Missing language keys: {sorted(missing)}")


def check_routes(catalog, routes, hk1):
    bosses = unique((b["id"], b) for b in catalog["bosses"])
    statues = unique((s["id"], s) for s in catalog["statues"])
    grouped = set()
    for name, statue in statues.items():
        forms = statue["variants"]
        for boss in forms:
            if boss not in bosses or boss in grouped:
                raise ValueError(f"{name}: unknown or reused variant {boss}")
            grouped.add(boss)
        if not forms or not set(statue.get("black", [])) <= set(forms):
            raise ValueError(f"{name}: invalid statue variants")
    pantheons = unique((p["id"], p) for p in routes["pantheons"])
    for name, p in pantheons.items():
        if not p["bosses"] or set(p["bosses"]) - bosses.keys():
            raise ValueError(f"{name}: empty route or unknown boss")
        if set(p["requires"]) - pantheons.keys():
            raise ValueError(f"{name}: unknown prerequisite")
        if any(type(n) is not int or not 0 < n < len(p["bosses"]) for n in p["rests"]):
            raise ValueError(f"{name}: rest must fall between two fights")
        for prop in ("name", "desc"):
            if not all(p[prop][lang].strip() for lang in ("zh", "en")):
                raise ValueError(f"{name}: missing {prop}")
    TopologicalSorter({key: p["requires"] for key, p in pantheons.items()}).prepare()
    if set(hk1["doors"].values()) != pantheons.keys():
        raise ValueError("Hollow Knight doors do not match the pantheons")
    return len(bosses), len(statues) + len(bosses) - len(grouped), len(pantheons)


if __name__ == "__main__":
    languages = PLUGIN / "languages"
    en = read(languages / "en.json")
    check_text(en, read(languages / "zh.json"))
    counts = check_routes(*(read(ROOT / "data" / f"{file}.json") for file in ("bosses", "pantheons", "hk1")))
    print(f"OK: {len(en)} paired strings, {counts[0]} fights, {counts[1]} statues, {counts[2]} pantheons")
