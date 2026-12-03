#!/usr/bin/env python3
"""Validate the extractor's normalized output.

Checks the sheet JSON/PNG, the stats JSON, and a handful of pinned values that
the MoM data research established. No third-party packages are required.

Usage:
    python verify.py [extract_output]
"""
from __future__ import annotations

import json
import os
import struct
import sys
from collections import defaultdict

# Exact frame counts for the retail 1.31 data. They are intentionally pinned:
# a silent change in which archive or entry is selected should fail the check.
EXPECTED_COUNTS = {
    "unit": 6912,
    "unit_icon": 198,
    "monster": 48,
    "item": 152,
    "city": 544,
    "city_icon": 56,
    "terrain": 1751,
    "map_feature": 238,
    "battle_terrain": 2447,
    "projectile": 486,
    "battle_effect": 369,
    "spell_effect": 503,
    "event": 30,
    "wizard": 180,
    "font": 752,
    "total": 14666,
}

# A representative sprite from every art family the extractor is meant to cover.
REQUIRED_IDS = {
    "MONSTER/Fire_Elemental/0": "monster portrait (retail text card)",
    "FIGURE11/FIREELEM/0": "Fire Elemental combat figure",
    "ITEMS/sword1/0": "item icon",
    "ITEMISC/sword/0": "item slot icon",
    "BACKGRND/food_icon/0": "city-view food icon",
    "BACKGRND/production_icon/0": "city-view production icon",
    "BACKGRND/gold_icon/0": "city-view gold icon",
    "BACKGRND/power_icon/0": "city-view power icon",
    "MAPBACK/mithril/0": "map mineral feature",
    "MAPBACK/unowned_tower/0": "map site feature",
    "MAPBACK/MASK/0": "fog-of-war edge mask",
    "MAPBACK/MASK_14/0": "fog-of-war corner mask",
    "EVENTS/METEOR/0": "random event card",
    "RELOAD/LAIR/0": "lair/dungeon encounter card",
    "COMBAT/grass_1/0": "battle terrain tile",
    "CMBTCITY/CITYBASE/0": "battle city tile",
    "CMBMAGIC/ARROW/0": "combat missile",
    "CMBTFX/Fireball/0": "combat spell effect",
    "SPECFX/Earth_lore/0": "overland spell effect",
    "FONTS/font0_65/0": "bitmap font glyph",
}

# A few labels that must survive the display-name mapping.
LABEL_CHECKS = {
    "MONSTER/Fire_Elemental/0": "Fire Elemental",
    "FIGURE11/FIREELEM/0": "Fire Elemental",
    "COMBAT/grass_1/0": "grass 1",
    "TERRAIN/tile162/0": "grassland",
    "UNITS2/STATFIG2_78": "Nagas",
    "FONTS/font0_65/0": "tiny font 'A'",
    "MAPBACK/MASK/0": "fog line NE",
    "MAPBACK/MASK_14/0": "fog corner SW",
}


def png_size(path: str) -> tuple[int, int]:
    with open(path, "rb") as f:
        if f.read(8) != b"\x89PNG\r\n\x1a\n":
            raise ValueError(f"{path}: not a PNG")
        length = struct.unpack(">I", f.read(4))[0]
        if f.read(4) != b"IHDR" or length < 8:
            raise ValueError(f"{path}: missing IHDR")
        return struct.unpack(">II", f.read(length)[:8])


def check_sheet(out_dir: str, errors: list[str]) -> int:
    path = os.path.join(out_dir, "sheet", "mom_sprites.json")
    with open(path, encoding="utf-8") as f:
        doc = json.load(f)

    sheet = doc.get("sheet") or {}
    png = os.path.join(out_dir, "sheet", sheet.get("file", ""))
    if not os.path.isfile(png):
        errors.append(f"missing sheet PNG: {png}")
        width = height = 0
    else:
        width, height = png_size(png)
        if (width, height) != (sheet.get("width"), sheet.get("height")):
            errors.append(f"PNG {width}x{height}, JSON {sheet.get('width')}x{sheet.get('height')}")

    sprites = doc.get("sprites") or []
    if not sprites:
        errors.append("sheet has no sprites")

    counts = doc.get("counts") or {}
    by_category: dict[str, int] = defaultdict(int)
    ids: set[str] = set()
    buckets: dict[int, list[int]] = defaultdict(list)

    for i, s in enumerate(sprites):
        for key in ("id", "category", "archive", "entry", "frame", "frames",
                    "x", "y", "w", "h", "label", "empty"):
            if key not in s:
                errors.append(f"sprite {i}: missing {key}")
        if not s.get("label"):
            errors.append(f"sprite {i}: empty label")
        sid = s.get("id", f"#{i}")
        if sid in ids:
            errors.append(f"duplicate id: {sid}")
        ids.add(sid)
        by_category[s.get("category", "")] += 1
        x, y, w, h = s.get("x", 0), s.get("y", 0), s.get("w", 0), s.get("h", 0)
        if w <= 0 or h <= 0:
            errors.append(f"{sid}: bad size {w}x{h}")
        if x < 0 or y < 0 or x + w > width or y + h > height:
            errors.append(f"{sid}: out of bounds ({x},{y},{w},{h})")
        if bool(s.get("blank")) != (w == 1 and h == 1):
            errors.append(f"{sid}: blank flag does not match {w}x{h}")
        if s.get("frames", 0) <= 0 or not 0 <= s.get("frame", 0) < s["frames"]:
            errors.append(f"{sid}: frame {s.get('frame')} of {s.get('frames')}")
        for by in range(y // 256, (y + h - 1) // 256 + 1):
            buckets[by].append(i)

    for ids_in_bucket in buckets.values():
        for a in range(len(ids_in_bucket)):
            p = sprites[ids_in_bucket[a]]
            for b in range(a + 1, len(ids_in_bucket)):
                q = sprites[ids_in_bucket[b]]
                if (p["x"] < q["x"] + q["w"] and q["x"] < p["x"] + p["w"]
                        and p["y"] < q["y"] + q["h"] and q["y"] < p["y"] + p["h"]):
                    errors.append(f"overlap: {p['id']} / {q['id']}")

    for category, count in by_category.items():
        if counts.get(category) != count:
            errors.append(f"count[{category}]={counts.get(category)}, JSON has {count}")
    if counts.get("total") != len(sprites):
        errors.append(f"count[total]={counts.get('total')}, JSON has {len(sprites)}")

    for category, expected in EXPECTED_COUNTS.items():
        if counts.get(category) != expected:
            errors.append(f"count[{category}]={counts.get(category)}, expected {expected}")

    for sid, description in REQUIRED_IDS.items():
        if sid not in ids:
            errors.append(f"missing {description}: {sid}")

    by_id = {s.get("id"): s for s in sprites}
    for sid, expected in LABEL_CHECKS.items():
        found = by_id.get(sid)
        if found is not None and found.get("label") != expected:
            errors.append(f"{sid}: label {found.get('label')!r}, expected {expected!r}")

    # The fog of war is fourteen edge masks in MAPBACK, not fill tiles: the
    # engine paints the black interior of unexplored tiles itself.
    fog = [s for s in sprites if s.get("subcategory") == "fog_of_war"]
    if len(fog) != 14:
        errors.append(f"fog_of_war sprites: {len(fog)}, expected 14")
    for s in fog:
        if s.get("category") != "map_feature" or s.get("archive") != "MAPBACK":
            errors.append(f"{s.get('id')}: fog sprite outside MAPBACK/map_feature")

    # Fonts are 8 faces x 94 ASCII glyphs, each with its own metrics.
    fonts = [s for s in sprites if s.get("category") == "font"]
    if len(fonts) != 752:
        errors.append(f"font glyphs: {len(fonts)}, expected 752")
    face_counts: dict[int, int] = defaultdict(int)
    for s in fonts:
        for key in ("font", "fontIndex", "character", "code", "advance"):
            if key not in s:
                errors.append(f"{s.get('id')}: missing {key}")
                break
        if s.get("advance") != s.get("w", 0) + 1:
            errors.append(f"{s.get('id')}: advance {s.get('advance')} != width+1")
        if s.get("character") != chr(s.get("code", 0)):
            errors.append(f"{s.get('id')}: character/code mismatch")
        face_counts[s.get("fontIndex")] += 1
    for face, count in face_counts.items():
        if count != 94:
            errors.append(f"font {face}: {count} glyphs, expected 94")

    return len(sprites)


def check_stats(out_dir: str, errors: list[str]) -> tuple[int, int, int, int]:
    path = os.path.join(out_dir, "sheet", "mom_stats.json")
    with open(path, encoding="utf-8") as f:
        doc = json.load(f)

    counts = doc.get("counts") or {}
    units = (doc.get("units") or {}).get("records") or []
    buildings = (doc.get("buildings") or {}).get("records") or []
    terrain = (doc.get("terrain") or {}).get("records") or []
    spells = (doc.get("spells") or {}).get("records") or []
    vocab = doc.get("vocabulary") or {}

    for name, declared, actual, pinned in (
            ("units", counts.get("units"), len(units), 170),
            ("buildings", counts.get("buildings"), len(buildings), 35),
            ("terrainTypes", counts.get("terrainTypes"), len(terrain), 770),
            ("spells", counts.get("spells"), len(spells), 214)):
        if declared != actual:
            errors.append(f"counts.{name}={declared}, records={actual}")
        if actual != pinned:
            errors.append(f"{name}: {actual} records, expected {pinned}")

    if units:
        first = units[0]
        if first.get("name") != "Paladin" or first.get("melee") != 9:
            errors.append(f"unit 0 is {first!r}, expected Paladin/melee 9")

    by_name = {b.get("name"): b for b in buildings}
    barracks = by_name.get("Barracks")
    if not barracks or barracks.get("cost") != 30:
        errors.append(f"Barracks: {barracks!r}, expected cost 30")
    armory = by_name.get("Armory")
    if not armory or armory.get("cost") != 80 or armory.get("upkeep") != 2 \
            or armory.get("prerequisites") != ["Barracks"]:
        errors.append(f"Armory: {armory!r}, expected 80/upkeep 2/prereq Barracks")

    # Every mapped record keeps its undecoded bytes as hex.
    for name, records, size in (("units", units, 36), ("buildings", buildings, 52),
                                ("terrain", terrain, 6), ("spells", spells, 36)):
        for i, record in enumerate(records):
            raw = record.get("raw") or ""
            if len(raw) != size * 2:
                errors.append(f"{name}[{i}].raw has {len(raw)} hex chars, expected {size * 2}")
                break

    if spells:
        first = spells[0]
        for key in ("effectFamily", "effectParam", "flags"):
            if key not in first:
                errors.append(f"spell 0: missing {key}")

    def terrain_at(i: int, field: str, expected: int) -> None:
        if i < len(terrain) and terrain[i].get(field) != expected:
            errors.append(f"terrain[{i}].{field}={terrain[i].get(field)}, expected {expected}")

    terrain_at(0x259, "foot", 255)
    terrain_at(0x259, "swimming", 2)
    terrain_at(0xA2, "foot", 2)
    terrain_at(0xA2, "mountainwalk", 6)

    for key in ("units", "races", "realms", "retorts"):
        if not vocab.get(key):
            errors.append(f"vocabulary.{key} is empty")

    return len(units), len(buildings), len(terrain), len(spells)


def check_json_layout(out_dir: str, errors: list[str]) -> None:
    """Every JSON file is written as one line with no BOM."""
    for rel in ("manifest.json", os.path.join("sheet", "mom_sprites.json"),
                os.path.join("sheet", "mom_stats.json")):
        path = os.path.join(out_dir, rel)
        with open(path, "rb") as f:
            raw = f.read()
        if raw.startswith(b"\xef\xbb\xbf"):
            errors.append(f"{rel}: JSON has a UTF-8 BOM")
        if b"\n" in raw or b"\r" in raw:
            errors.append(f"{rel}: JSON is not single-line")


def main() -> int:
    out_dir = sys.argv[1] if len(sys.argv) > 1 else "extract_output"
    errors: list[str] = []
    try:
        check_json_layout(out_dir, errors)
        sprites = check_sheet(out_dir, errors)
        units, buildings, terrain, spells = check_stats(out_dir, errors)
    except (OSError, ValueError, KeyError, json.JSONDecodeError) as exc:
        print(f"FAIL: {exc}")
        return 1

    if errors:
        print(f"FAIL: {len(errors)} problem(s)")
        for error in errors[:20]:
            print("  " + error)
        return 1

    print(f"OK: {sprites} sprites; {units} units, {buildings} buildings, "
          f"{terrain} terrain records, {spells} spells")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
