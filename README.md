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

There is no game-engine dependency and no per-archive output. No game data is
committed; the tool must be run against your own copy of the game. The
screenshots below are derived output from a legally-owned install.

## Screenshots

![Combined sheet overview](docs/screenshots/sheet-overview.png)

The full 4096×2508 page, downscaled. The sheet is 9,633 frames in six bands:
unit figures, status icons, monsters, city art, terrain, wizard/hero portraits.

| Unit figures | City + terrain |
| --- | --- |
| ![Unit band](docs/screenshots/units.png) | ![City and terrain bands](docs/screenshots/city-terrain.png) |

| Wizard and hero portraits |
| --- |
| ![Wizard portraits](docs/screenshots/wizards.png) |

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
scans recursively for `*.LBX` and uses the directory containing the most
archives, so both the Steam "Official Release" folder and a GOG install work.

Validate the result with the bundled checker (no third-party packages):

```bash
python verify.py extract_output
```

## Sprite sheet

One 4096-wide page in six horizontal bands, 2 px padding, animation frames
adjacent. Measured on the retail data:

| Category | Frames | Contents |
| --- | ---: | --- |
| `unit` | 6,912 | `FIGURES*` combat figures: 216 creature/race art sets × 8 orientations × 4 frames |
| `unit_icon` | 198 | `UNITS1`/`UNITS2` status icons |
| `monster` | 48 | `MONSTER` large portraits (5 are 1×1 placeholders) |
| `city` | 544 | `CITYSCAP`/`CITYWALL` screen art + `MAPBACK` walled/unwalled map markers |
| `terrain` | 1,751 | `TERRAIN` Arcanus and Myrror tiles |
| `wizard` | 180 | `WIZARDS`, `LILWIZ`, `MOODWIZ`, `PORTRAIT`, `WIZLAB` portraits |
| **Total** | **9,633** | 4,096 × 2,508 px; ~1.6 MB PNG |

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
  "blank": false
}
```

`id` is `ARCHIVE/ENTRY/FRAME`. `variant` is the trailing `_N` suffix; it is not
a figure count — the FIGURES art stores eight orientations, not eight stack
sizes. `name` is present only when the sprite is a known hero (for example
`FIGURES2/X` and `PORTRAIT/unknown` are both Mystic X). `blank` marks 1×1
placeholders.

## Statistics (`mom_stats.json`)

Separate from the sprite mapping. Every field is a decoded archive value, not a
guess:

| Section | Records | Contents |
| --- | ---: | --- |
| `units` | 170 | melee/ranged/defense/resistance/movement, cost, upkeep, hits, figures, raw realm byte, status-icon key, hero name |
| `buildings` | 35 | production cost, upkeep, prerequisites, raw category |
| `terrain` | 770 | `TERRSTAT` foot/forester/mountainwalk/swimming/sailing values |
| `spells` | 214 | name, realm, rarity, combat flag, kind/type, casting/research cost, effect family, summon unit |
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

## Source layout

```
MomExtractor.csproj   .NET 8 console project, no package references
Program.cs            CLI, archive scan, palette load, output flow
SheetBuilder.cs       category-banded sheet packer + sprite JSON
StatsBuilder.cs       units/buildings/terrain/spells JSON
TerrainSheet.cs       TERRAIN.LBX tile bank, both planes
HeroNames.cs          35 heroes in archive order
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

## Attribution and data

Master of Magic is a trademark of its respective owners. This tool contains no
game code or art. It reads your legally-owned installation and writes derived
files; those derived files are not distributed with the tool.
