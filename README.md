# MoM LBX Extractor

A standalone, dependency-free C# extractor for the original 1994 MicroProse
*Master of Magic* `.LBX` archives. It reads a legally-owned Steam or GOG
install and writes one normalized set:

```
extract_output/
  manifest.json              source + output paths + counts
  sheet/mom_sprites.png      4096-wide sprite sheet
  sheet/mom_sprites.json     per-frame sprite index
  sheet/mom_stats.json       decoded game statistics
```

All three JSON files are written as a single line with no BOM, so the
manifest, sprite index and statistics file are consistent.

There is no game-engine dependency and no per-archive output. The tool writes
only to `--out`; `extract_output/` is git-ignored and the extractor source ships
no game data. The screenshots under `docs/screenshots/` are a documentation
exception: they are downscaled, watermarked captures of derived output from a
legally-owned install, and are not asset packs. See
[Attribution and data](#attribution-and-data).

## Screenshots

![Combined sheet overview](docs/screenshots/sheet-overview.png)

The full page, downscaled and watermarked. The sheet is 14,666 frames in
fifteen horizontal bands: unit figures, status icons, monsters, items, city art,
city-view icons, terrain, map features (including the fog-of-war edges), battle
terrain, missiles, battle effects, spell effects, events, wizard/hero portraits
and bitmap fonts.

These images are documentation, not assets. Every screenshot has been
downscaled to 700 px wide and carries a repeating watermark plus a footer
notice, so no sprite is at native resolution and the raw pixels cannot be
recovered from it. The disclaimer at the end explains the terms.

| Unit figures | City + terrain |
| --- | --- |
| ![Unit band](docs/screenshots/units.png) | ![City and terrain bands](docs/screenshots/city-terrain.png) |

| Battle scene | Wizard and hero portraits |
| --- | --- |
| ![Battle bands](docs/screenshots/battle.png) | ![Wizard portraits](docs/screenshots/wizards.png) |

## Build and run

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download). There are no
NuGet package references. Run these commands from this directory (the extractor
repository root):

```bash
dotnet run -c Release -- \
  --game "C:\Program Files (x86)\Steam\steamapps\common\Master of Magic Classic" \
  --out extract_output
```

`--game` auto-detects the usual Steam/GOG install folders when omitted. It
scans recursively for `*.LBX`, picks the directory containing the most archives,
and uses that directory for both the archives and `MAGIC.EXE`. A Steam install
ships two data folders with the same archive count; the ordinal path tie-break
selects `Master of Magic Community Patch` before `Master of Magic Official
Release`. Pass `--game` pointing directly at one of those folders to extract the
other.

Validate the result with the bundled checker (no third-party packages):

```bash
python verify.py extract_output
```

The checker pins the frame counts, requires one representative sprite from every
art family, checks that all fourteen fog-of-war masks are present and labelled,
verifies that the three JSON files are single-line without a BOM, and re-checks
the game-statistics values below.

The extraction was also cross-checked against the historical per-archive atlases
from the `slop-work/mom-reborn` prototype: every archive shared with that
extraction matches frame-for-frame and pixel-for-pixel.

## Sprite sheet

One 4096-wide page in horizontal bands, 2 px padding, animation frames
adjacent. Measured on the retail data:

| Category | Frames | Contents |
| --- | ---: | --- |
| `unit` | 6,912 | `FIGURES*` combat figures: 216 creature/race art sets × 8 orientations × 4 frames |
| `unit_icon` | 198 | `UNITS1`/`UNITS2` status icons |
| `monster` | 48 | `MONSTER` large portraits (5 are 1×1 placeholders; 1 is a text card) |
| `item` | 152 | `ITEMS` inventory icons + `ITEMISC` power/slot/tile overlays |
| `city` | 544 | `CITYSCAP`/`CITYWALL` screen art + `MAPBACK` walled/unwalled city markers |
| `city_icon` | 56 | `BACKGRND` city-view food/production/gold/power/research icons, workers, farmers and rebels |
| `terrain` | 1,751 | `TERRAIN` Arcanus and Myrror tiles |
| `map_feature` | 238 | `MAPBACK` sites, minerals, magic nodes, roads, fog-of-war edges and overlay masks + `RESOURCE`/`CHRIVER` chaos water, rivers and volcano animation |
| `battle_terrain` | 2,447 | `COMBAT`/`DESERT`/`TUNDRA` and eight `CMB*` tile banks, `CMBTCITY`, `CMBTWALL`, `WALLRISE` |
| `projectile` | 486 | `CMBMAGIC` combat missiles (arrows, fireballs, rocks, bolts, …) |
| `battle_effect` | 369 | `CMBTFX` combat spell effects + `RESOURCE` curse and web animations |
| `spell_effect` | 503 | `SPECFX` overland spell effects and global-enchantment animations |
| `event` | 30 | `EVENTS` random-event cards + `RELOAD` lair/dungeon encounter art |
| `wizard` | 180 | `WIZARDS`, `LILWIZ`, `MOODWIZ`, `PORTRAIT`, `WIZLAB` portraits |
| `font` | 752 | `FONTS.LBX` eight bitmap faces, 94 ASCII glyphs each |
| **Total** | **14,666** | 4,096 × 4,956 px; ~2.5 MB PNG |

Each `mom_sprites.json` entry:

```json
{
  "id": "FIGURES2/X/0",
  "name": "Mystic X",
  "category": "unit",
  "subcategory": "combat_figures",
  "archive": "FIGURES2",
  "entry": "X",
  "group": "X",
  "variant": "1",
  "frame": 0,
  "frames": 4,
  "x": 2640, "y": 160, "w": 28, "h": 30,
  "label": "Mystic X",
  "blank": false,
  "empty": false
}
```

`id` is `ARCHIVE/ENTRY/FRAME`. `variant` is the trailing `_N` suffix; it is not
a figure count — the FIGURES art stores eight orientations, not eight stack
sizes. `name` is present only when the sprite is a known hero (for example
`FIGURES2/X` and `PORTRAIT/unknown` are both Mystic X). `blank` marks 1×1
placeholders.

### Sprite identification

Every sprite has a `label`, even when the best available name is an internal
code:

- Description-bearing art is labelled with the description (`fire bolt`,
  `sword1`, `mithril`).
- Terrain tiles get a semantic tile-bank label (`grassland`, `shore tile 42`,
  `mountain mask 5`, `river mouth tile 197`).
- Unit status icons are labelled with the unit name (`Spearmen`, `Nagas`);
  hero icons and figures use the hero name.
- FIGURES use the roster name (`Halflings Swordsmen`, `Fire Elemental`).
- Art with only an internal code keeps it, with its variant number where
  needed (`FIREWALL 13`, `ARROW 2`, `LAIR 4`, `MASK1`). These 3,533 code-like
  labels are the CMB walls/missiles/tiles and lair cards, plus a few FIGURES
  groups outside the roster map (`CATAPULT`, `ORPRIEST`, `BEHOLDE7`).
- `empty` marks a frame that draws no pixels (268 frames: 199 image-art states
  and placeholders, plus 69 blank font glyphs).

### Fonts

`FONTS.LBX` entry 0 holds eight bitmap faces, each 94 ASCII glyphs from code 32
(`' '`) to 125. They are all in the `font` band:

![The eight extracted bitmap font faces](docs/screenshots/fonts.png)

| Index | Name | Height |
| ---: | --- | ---: |
| 0 | `tiny` | 6 |
| 1 | `small` | 6 |
| 2 | `medium` | 9 |
| 3 | `medium_bold` | 9 |
| 4 | `serif` | 10 |
| 5 | `huge` | 16 |
| 6 | `tiny_crypt` | 5 |
| 7 | `serif_crypt` | 10 |

Each glyph is a white-on-transparent mask at its native width and face height;
the original game applies the chosen font palette/stroke when drawing. Font
entries add `font`, `fontIndex`, `character`, `code` and `advance` to the normal
sprite fields (`advance = width + 1`, the game's 1px letter spacing). For
example `FONTS/font0_65/0` is `label: "tiny font 'A'"`, `character: "A"`,
`code: 65`, `advance: 4`. The space and blank glyphs have `"empty": true`.

### Battle scene and map art

The battle scene is built from several archives, all included:

- `battle_terrain` — `COMBAT`, `DESERT` and `TUNDRA` plus the eight `CMB*`
  banks: isometric floors, roads, water, hills, trees and rocks for each
  terrain type. `CMBTCITY`/`CMBTWALL` add the city-combat ground, houses, city
  base and stone/wood/fire walls; `WALLRISE` is the wall-raising animation.
- `projectile` — `CMBMAGIC` missile animations, one eight-frame group each
  (arrow, fireball, rocks, death bolt, ice bolt, …).
- `battle_effect` — `CMBTFX` combat spell effects from Fire Bolt and Disrupt
  through Fireball, Lightning, Summoning and Fire Storm, plus the `RESOURCE`
  curse/web animations.
- `spell_effect` — `SPECFX` overland spell and global-enchantment animations.
- `map_feature` — `MAPBACK` map overlays: towers, temples, keeps, ruins,
  mines, mithril/adamantium/gold/gems and the other minerals, magic nodes,
  roads, fog-of-war edges and overlay masks; `RESOURCE`/`CHRIVER` add the
  chaos water/river tiles and the nine-frame volcano animation. `event` also
  carries the `RELOAD` lair/dungeon encounter illustrations.

### Fog of war

The overland map starts black and is revealed one tile at a time, but the
boundary of what you have explored is not a hard tile edge: it is a fuzzy,
dithered line. That line is the fourteen 20x18 masks at `MAPBACK` entries
0-13, all fourteen included in the `map_feature` band under the `fog_of_war`
subcategory (they are all named `MASK` in the archive, so the extractor
identifies them by entry index):

- eight line pieces: four orthogonal (`fog line N`, `E`, `S`, `W`) and four
  diagonal (`fog line NE`, `SE`, `SW`, `NW`);
- six corner pieces: `fog corner NW`, `fog corner NE`, `fog corner SE`,
  `fog corner SW`, `fog corner NW+SE`, `fog corner SW+NE`.

The engine paints the black interior of a fully unexplored tile itself, so
these masks are the complete fog-of-war art in the archives. For each explored
tile it draws the mask for every neighbour that is still unexplored, and that
is what produces the dithered boundary. The classification was cross-checked
against the fog mapping in the open-source
[openMoM](https://github.com/Jakz/openmom) viewport code.

### Retail data quirks

`MONSTER.LBX` entry 4 (`Fire Elemental`) is a text card, not a portrait, in the
retail archive: the Fire Elemental is a combat-only summon and the game has no
overland portrait for it. The extractor faithfully emits that card as
`MONSTER/Fire_Elemental/0`; the creature's eight-orientation combat figures are
in `FIGURE11` under `FIREELEM`, and the validator pins both entries. The five
`**` monster entries are 1×1 placeholders and are marked `"blank": true`.

## Statistics (`mom_stats.json`)

Separate from the sprite mapping. Every field is a decoded archive value, not a
guess; every record also keeps its full source bytes as a `raw` hex string, so
undecoded fields are preserved rather than lost:

| Section | Records | Contents |
| --- | ---: | --- |
| `units` | 170 | melee/ranged/defense/resistance/movement, cost, upkeep, hits, figures, raw realm byte, status-icon key, hero name, raw 36-byte record |
| `buildings` | 35 | production cost, upkeep, prerequisites, raw category, raw 52-byte record |
| `terrain` | 770 | `TERRSTAT` foot/forester/mountainwalk/swimming/sailing values, raw 6-byte record |
| `spells` | 214 | name, realm, rarity, combat flag, kind/type, casting/research cost, effect family/param, flags, summon unit, raw 36-byte record |
| `vocabulary` | 92 units / 12 races / 5 realms / 18 retorts | the executable's name block |

Pinned examples the validator checks:

- Barracks cost 30; Armory cost 80, upkeep 2, prerequisite Barracks.
- `TERRSTAT` 0x259 (ocean): foot/forester/mountainwalk 255 (impassable), swimming 2 (1 MP).
- `TERRSTAT` 0xA2 (grassland): foot 2 (1 MP), mountainwalk 6 (3 MP).
- Unit 0: Paladin, hero Roland, melee 9, defense 5, cost 500, 8 hits, 1 figure.

Caveats recorded in the JSON itself:

- `TERRSTAT` is indexed by the original terrain-type id; the mapping to the
  remake's terrain names is not decoded.
- Movement values are half movement points; 255 means impassable.
- Per-turn building effects, city food/production yields and spell effects are
  not in these archives; they are manual-sourced overlays and are not emitted.

## Coverage: what is not in the JSON

The extractor deliberately emits normalized art plus decoded rule data, not a
dump of every archive. Measured against the retail data (101 `.LBX` files):

| Group | Emitted | Not emitted |
| --- | ---: | --- |
| Sprite art | 14,666 frames | 3,633 image frames |
| Rule tables | units, buildings, terrain, spells, vocabulary | 14 data tables (items, heroes, names, text) |
| Audio | — | ~4.4 MB: 154 sound entries, 116 music entries, 22 driver entries, 2 intro entries |
| Fonts/palettes | 8 bitmap font faces; main palette used for decoding | 6 other screen palettes |
| UI screens | — | `ARMYLIST`, `BOOK`, `CONQUEST`, `DIPLOMAC`, `HALOFAM`, `HIRE`, `INTRO`, `LOAD`, `LOSE`, `MAIN`, `MAINSCRN`, `NEWGAME`, `SCROLL`, `WIN` |

Unmapped image art is mostly UI, screen and icon art. These are the exact
remaining frames per source archive:

| Archive | Frames | Main content |
| --- | ---: | --- |
| `SPLMASTR` | 940 | wizard spell-mastery animations |
| `WIN` | 454 | ending sequence |
| `DIPLOMAC` | 447 | diplomacy screen |
| `INTRO` | 330 | intro movie |
| `SPELLSCR` | 195 | spell-casting screen |
| `SPELLOSE` | 142 | spell overlay/scene art |
| `SPECIAL` | 107 | ability icons |
| `CONQUEST` | 99 | conquest screen |
| `COMPIX` | 93 | combat UI/icons |
| `MAIN` | 90 | main screen |
| `RESOURCE` | 82 | remaining UI art |
| `MAGIC` | 80 | spellbook gems/books/staves |
| `LOSE` | 80 | defeat sequence |
| `CHRIVER` | 77 | duplicate chaos water/curse art |
| `NEWGAME` | 58 | new-game screen |
| `UNITVIEW` | 52 | unit-view icons |
| `SCROLL` | 46 | scroll/book art |
| `SPECIAL2` | 44 | ability icons |
| `BACKGRND` | 37 | remaining city-screen art |
| `HALOFAM` | 33 | hall of fame |
| `MAINSCRN` | 29 | title screen |
| `WIZLAB` | 27 | remaining wizard-lab art |
| `LOAD` | 21 | load/save screen |
| `RELOAD` | 16 | load/save screen art |
| `ARMYLIST` | 15 | army list UI |
| `VORTEX` | 13 | vortex spell art |
| `SPELLS` | 12 | spellbook art |
| `BOOK` | 8 | spellbook page art |
| `HIRE` | 6 | hire screen |
| **Total** | **3,633** | |

The missing **data tables** are:

| Archive | Records | Contents |
| --- | ---: | --- |
| `BUILDESC` | 36 | building description text |
| `CITYNAME` | 14 | city-name pools |
| `DESC` | 241 | spell/ability description text |
| `DIPLOMSG` | 74 + 1,110 | diplomacy messages |
| `EVENTMSG` | 126 | random-event messages |
| `HELP` | 217 + 1,614 | help pages |
| `HERODATA` | 150 | hero records |
| `HLPENTRY` | 41 entries | help-page index |
| `ITEMDATA` | 250 | item definitions |
| `ITEMPOW` | 67 | item powers |
| `LISTDAT` | 75 | list data |
| `MESSAGE` | 100 | miscellaneous messages |
| `NAMES` | 200 | name pool |
| `TERRTYPE` | 5 | terrain type/join records |

`TERRAIN.LBX` is decoded by its own tile-bank reader (all 1,751 frames), but its
`TERRTYPE` join data is consumed, not emitted.

## Source layout

```
MomExtractor.csproj   .NET 8 console project, no package references
Program.cs            CLI, archive scan, palette load, output flow
SheetBuilder.cs       category-banded sheet packer + sprite JSON
StatsBuilder.cs       units/buildings/terrain/spells JSON
JsonOutput.cs         shared single-line JSON serializer settings
TerrainSheet.cs       TERRAIN.LBX tile bank, both planes
FontSheet.cs          FONTS.LBX eight-face bitmap font decoder
HeroNames.cs          35 heroes in archive order
FigureNames.cs        FIGURES group -> roster display name
FogOfWar.cs           MAPBACK fog-of-war edge identification
UnitTable.cs          170x36 unit table from MAGIC.EXE
UnitIconTable.cs      unit -> UNITS1/UNITS2 status icon
UnitNames.cs          executable name block (units/races/realms/retorts)
SpellTable.cs         SPELLDAT decoder
Lbx.cs                LBX container parser
Image.cs              column-major RLE image decoder + palette
Png.cs                minimal RGBA8 PNG encoder
Converters.cs         fixed-record table parser
verify.py             standalone output validator
```

## Formats

- **LBX container** — entry count, `0xFEAD` signature, content kind, offset
  table, 32-byte-per-entry name table at offset 512.
- **LBX image ("cat")** — 9-word header, frame offsets, column-major RLE
  (`0x00`/`0x80` run modes, `0xFF` empty-column marker). Unpainted pixels are
  transparent; embedded palettes override the screen palette.
- **Data tables** — `u16 count`, `u16 record_size`, fixed records.

The LBX and image formats were cross-checked against the community
[LbxTools](https://github.com/pgrudzien12/LbxTools) project and re-implemented
here as a single-purpose, dependency-free tool.

## Built with

This project was built with **DeepSeek V4.1 Flash** in **DeepSeek Harness**.

## Attribution and data

Master of Magic is a trademark of its respective owners. The extractor source
contains no game code or art. It reads your legally-owned installation and
writes derived files to `--out`; those derived files are not distributed with
the tool.

The one committed exception is `docs/screenshots/`: those six PNGs are
documentation captures of derived output and therefore contain Master of Magic
imagery. They are deliberately downscaled to 700 px wide and overlaid with a
repeating watermark and a footer notice, so no sprite is at native resolution
and the original pixels cannot be recovered cleanly from them. They exist only
to illustrate this README and must not be reused as assets. To obtain the actual
art, run the extractor against your own copy of the game.
