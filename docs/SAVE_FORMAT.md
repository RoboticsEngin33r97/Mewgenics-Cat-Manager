# Mewgenics save format

What `CatManager.SaveParser` reads, field by field, with sources and verification status.

Verified against: game **1.1** (`properties.version_string = "1.1"`), cat record format **19**, 18 saves of one campaign
(day 1 to day 27, 3 to 59 cats) plus one empty test slot. Every cat record in those saves decodes completely
(no leftover bytes) and passes the consistency checks listed at the end.

Status labels:

| Label | Meaning |
|---|---|
| VERIFIED | Layout from tracing the game's serializer (p0lymeric) **and** decodes every record of our test saves exactly, with cross-checks passing |
| TESTED | Worked out or confirmed on our saves; no game-code source |
| DOCUMENTED | From another tool's notes, not independently confirmed |
| UNKNOWN | Read and kept, meaning not known |

Sources:

- [p0lymeric/mewgenics_analysis](https://github.com/p0lymeric/mewgenics_analysis) (MIT): `imhex_patterns/cat.hexpat`, `files_pedigree.hexpat`, `python/common/dumped_save.py`, traced from `glaiel::SerializeCatData` in Mewgenics 1.0.20695.
- [TotSamiyMorzh/mewgenics-mewtree](https://github.com/TotSamiyMorzh/mewgenics-mewtree) (MIT): `src/mewsave.py`, `src/locate.py`, game 1.1.
- This project: `adventure_state`, `furniture`, the HP sentinel and the status classification were worked out on the saves above.

All integers are little-endian. `String` = `u64 byte length` + UTF-8 bytes (no terminator).
`WString` = `u64 character count` + UTF-16LE. Cat references use the SQLite key of the `cats` table; `-1` means "none".

---

## 1. File and location

| Item | Value | Status |
|---|---|---|
| Location | `%APPDATA%\Glaiel Games\Mewgenics\<SteamID64>\saves\*.sav` | TESTED |
| Backups written by the game | `...\saves\backups\<slot>_<date>_<time>.savbackup` (same format) | TESTED |
| Container | SQLite 3 database | VERIFIED |
| Test slots | `test*.sav`; may be empty (no `pedigree`, `house_state`, `version_string`) | TESTED |

Safety: the reader never opens the original for writing. It reads the bytes with full sharing,
refuses the copy if a `-journal` file exists before or after the read, or if the database or its `-wal` file changed
during the read (existence, length and write time before and after, and the number of bytes read; retry up to 5 times), writes a private
copy (plus `-wal` if present) to `%TEMP%\CatManager\save-<guid>\`, runs `PRAGMA quick_check` on the copy and deletes the
copy afterwards. The SHA-256 of the original bytes identifies the snapshot.

## 2. Tables

```sql
CREATE TABLE cats          (key INTEGER PRIMARY KEY, data BLOB) STRICT
CREATE TABLE furniture     (key INTEGER PRIMARY KEY, data BLOB) STRICT
CREATE TABLE files         (key TEXT PRIMARY KEY,    data BLOB) STRICT
CREATE TABLE properties    (key TEXT PRIMARY KEY,    data ANY)  STRICT
CREATE TABLE winning_teams (key INTEGER PRIMARY KEY, data BLOB) STRICT   -- empty in our saves, not read
```

`files` keys seen: `save_file_cat, unlocks, house_unlocks, house_state, name_gen_history_w, pedigree,
inventory_backpack, inventory_storage, inventory_trash, npc_progress, chapter_map, adventure_state,
trollengine_state, tutorial_tokens`. Only `pedigree`, `house_state` and `adventure_state` are parsed so far.

Selected `properties` (all are exported as-is):

| Key | Type | Meaning |
|---|---|---|
| `version_string` | text | Game version, `"1.1"` |
| `version_compatability_index` | int | 0 on 1.1 (sic, game's spelling) |
| `current_day` | int | Current in-game day |
| `house_gold`, `house_food` | int | Resources |
| `on_adventure`, `adventure_started` | int | 1 while a party is out |
| `save_file_percent` | int | Completion percentage |
| `next_house_boss` | text | The coming house boss fight, an id of data/house_boss_info.gon (e.g. `guillotina_1`); empty while none is announced. TESTED: empty on days 0–33 of one campaign, `guillotina_1` from day 34, empty again after the fight on day 41 |
| `house_boss_countdown` | int | Days until it arrives. TESTED: 0 while none is announced, 7 (the fight's `lead_time`) on the day it is announced. It drops by one a day: 3 on day 38, 1 on day 40, and back to 0 after the fight on day 41 (TESTED) |
| `house_boss_times_fought` | int | 0 before any fight; still 0 after winning the first fight (TESTED); meaning UNKNOWN |
| `house_boss_difficulty` | int | -1 before any fight; meaning UNKNOWN |
| `departed_first_real_adventure`, `mapflag_<Area>Unlocked` (e.g. `mapflag_SewersUnlocked`, `mapflag_DesertUnlocked`, `mapflag_MeatWorldUnlockedFull`) | int | Which map areas are unlocked: the flags the game lists in `data/chapter_id_enum.gon` (`pause_menu_completion_hints.map_areas`). A row is missing until the area is unlocked. TESTED on a day-41 save against the game's map: Alley, Sewers, Junkyard, Caves, Boneyard, Desert, Crater, Bunker and Moon set, the rest missing. Read by Path Guide (BREEDING_FORMULAS.md §26) |

## 3. Cat record (`cats.data`)

### Blob framing — VERIFIED

`u32 uncompressed_size` followed by one raw LZ4 **block** (not frame). Decoded with K4os.Compression.LZ4.
A second framing (`u32 size, u32 compressed_size, block`) has been reported by other tools; it is tried only if the
first fails and the framing used is stored on the record (`BlobFraming`). All our records use the first framing.

### Fields (format 19) — VERIFIED unless marked

| # | Field | Type | Notes |
|---|---|---|---|
| 1 | `version` | u32 | 19. Any other value: record rejected with "unsupported version" |
| 2 | `entropy` | u64 | Random bits rolled at creation (picks the family-tree pose) |
| 3 | `name` | WString | Not unique |
| 4 | `nameplate_symbol` | String | Usually empty |
| 5 | `sex`, `sex_dup` | u32 × 2 | 0 male, 1 female, 2 neutral. Always equal in our saves (checked) |
| 6 | `status_flags` | u64 | See bit table below |
| 7 | `unknown_2` | String | Always `"None"` (checked) — UNKNOWN |
| 8 | `unknown_3` | u32 | Always 1 (checked) — UNKNOWN |
| 9 | `libido`, `sexuality` | f64 × 2 | Sexuality: < 0.1 straight, > 0.9 gay, else bi (game thresholds per MewTree) |
| 10 | `lover_sql_key`, `lover_affinity` | i64, f64 | -1 = no lover |
| 11 | `aggression` | f64 | |
| 12 | `hater_sql_key`, `hater_affinity` | i64, f64 | Rival; -1 = none |
| 13 | `fertility` | f64 | Multiplied with the partner's to decide twins |
| 14 | `texture`, `heritable_palette`, `collar_palette` | s32 × 3 | |
| 15 | body parts | 14 × (5 × s32) | Order: body, head, tail, leg1, leg2, arm1, arm2, left eye, right eye, left eyebrow, right eyebrow, left ear, right ear, mouth. Per part: part index, texture index, scar index, 2 × UNKNOWN. Part index ≥ 300 = mutation, -2 = missing part (birth defect) (MewTree; DOCUMENTED). One cat has every part = 900 — meaning not yet known |
| 16 | `unknown_0`, `unknown_1` | s32 × 2 | UNKNOWN |
| 17 | `voice` | String | Voice set: `audio/voices/<voice>.gon` in resources.gpak (e.g. female5, male1, spidercat) |
| 18 | `pitch` | f64 | Voice pitch modifier (0.70–1.64 in our save); played as a playback-rate factor — ESTIMATED, see GAME_MEDIA.md |
| 19 | `stats_heritable` | 7 × s32 | **Base stats passed to kittens.** Order: Str, Dex, Con, Int, Spd, Cha, Lck. 3..7 in all our cats |
| 20 | `stats_delta_levelling` | 7 × s32 | Level-ups and events (can be negative) |
| 21 | `stats_delta_injuries` | 7 × s32 | ≤ 0; equals the injury counters × debuff table (checked) |
| 22 | `last_injury_debuffed_stat` | String | |
| 23 | `hp` | s32 | `0x3FFFFFFF` = not set (TESTED; exposed as `Hp = null`) |
| 24 | `dead` | bool | Equals status bit 5 (checked) |
| 25 | `unknown_0` | bool | UNKNOWN |
| 26 | `unknown_1` | s32 | UNKNOWN |
| 27 | `event_stat_modifiers` | u32 count + count × (String expression, u32 battles_remaining) | Next-battle modifiers from events |
| 28 | `actives_basic` | 2 × String | Movement, basic attack |
| 29 | `actives_accessible` | 4 × String | Usable actives, `"None"` = empty |
| 30 | `actives_inherited` | 4 × String | Copy of actives inherited from parents |
| 31 | `passives` | 2 × (String, s32 level) | Level 1 base, 2 upgraded "+" |
| 32 | `disorder slots` | 2 × (String, s32 level) | Called "mutations" in cat.hexpat ("disorder and mutation passives"). Contains disorders such as `Paranoia`, `OCD`, `Anxiety` in our saves |
| 33 | equipment × 5 | per slot: u32 version (5), bool has_item, then if has_item: String id, String aux, s32 uses_left, s32 × 3 UNKNOWN, u8 UNKNOWN, u8 times_taken_on_adventure | Slots: head, face, neck, weapon, trinket. Other equipment versions: record rejected |
| 34 | `collar` | String | Class id (`Colorless`, `Fighter`, `Mage`, …) |
| 35 | `level` | s32 | |
| 36 | `coi` | f64 | Coefficient of inbreeding; equals `files/pedigree` for every cat (checked) |
| 37 | `birthday` | i64 | Day; -2 and -1 are real days (starter cats: -2) |
| 38 | `deathday_house` | i64 | -1 = none (only house deaths are logged) |
| 39 | `house_boss_kills` | u64 count + count × u8 | Boss ids. TESTED: empty for every cat before the first house boss; after winning the Guillotina fight on day 41 the four cats in it hold `[0]`. Such a cat is Super Retired (Butch: it cannot defend the house again) |
| 40 | `lifestage` | u32 | 0 young, 1 mid-age, 2 old |
| 41 | `cleared_zones` | u64 bit field | |
| 42 | `completed_act`, `completed_chapter`, `completed_difficulty` | u8 × 3 | Seen: act 0–2, chapter 1–3 in one campaign. The crown a retired cat wears (swfs/catparts.swf `housecrown`, 16 crowns then the same 16 burning for Super Retired) follows act and chapter per the wiki; the app's frame choice (act 0 → frame 0, else 4 × act + chapter − 1) is ESTIMATED. |
| 43 | `injuries` | 16 × s32 | Counters per injury type (broken paw … radiated, last 4 unused) |

The record must end exactly after field 43; leftover bytes reject the record ("layout changed").

### Status flag bits

| Bit | Meaning | Status |
|---|---|---|
| 0 | Owned (stayed a night, or sent to an NPC) | DOCUMENTED |
| 1 | Retired | VERIFIED (MewTree + p0lymeric) |
| 2 | Starving | DOCUMENTED |
| 4 | Trashed | DOCUMENTED |
| 5 | Dead | VERIFIED (equals campaign dead byte in all cats) |
| 10 | Died of old age | DOCUMENTED |
| 11–17 | Given to Dr. Beanies, Butch, Tink, Tracy, Organ Grinder, Frank, Baby Jack | DOCUMENTED (both sources agree) |
| 18 | Died in battle (not event deaths) | DOCUMENTED |
| 19 | On adventure | TESTED (set on the party members in `adventure_state`; not on the day-1 tutorial party) |
| other | — | Kept in the raw value; a warning is raised if any is set |

### Derived status (`CatStatusResolver`)

1. Dead flag or campaign dead → **Dead** (cause: old age / battle / not recorded).
2. Any donation bit → **Departed** (recipient named).
3. Listed in `house_state` → **InHouse** (room).
4. In the adventure party or bit 19 → **OnAdventure**.
5. Otherwise → **Unknown**. Example: a starter cat with no flags, not in the house and not in the pedigree's accessible set.
   The save does not say where it is, so nothing is guessed.

## 4. `files/pedigree` — VERIFIED

Three [parallel-hashmap](https://github.com/greg7mdp/parallel-hashmap) `raw_hash_set` dumps back to back:

```
u64 version = 0xFFFFFFFFFFFFFFF5
u64 size
u64 capacity              (2^n − 1)
u8  control[capacity]     0x00–0x7F occupied, 0x80 empty, 0xFE deleted
u8  end_marker = 0xFF
u8  cloned_control[16]
T   slots[capacity]       only read where control ≤ 0x7F; other slots hold stale memory
u64 growth_left
```

| Map | Slot `T` | Use |
|---|---|---|
| 1 | `i64 child, i64 parent_a, i64 parent_b, f64 coi` (32 B) | Parentage and COI of every cat (also cats no longer in `cats`) |
| 2 | `i64 parent_a, i64 parent_b, f64 coi` (24 B) | The game's memo of pair COIs |
| 3 | `i64 cat` (8 B) | "Accessible" cats |

Parents of `-1` are founders/strays (COI 0). In the day-27 save: 60 entries, 36 founders, one entry (id 58) without a cat record.
The occupied-slot count is checked against `size`.

The game's COI algorithm (`score_coefficient_of_inbreeding`, reconstructed in p0lymeric `1_verify_coi_calculation.py`) is documented
for Phase 4 in `BREEDING_FORMULAS.md`; the stored COI values are the oracle for our own implementation.

## 5. `files/house_state` — VERIFIED (MewTree) / TESTED

```
u32 version = 0
u32 count
count × { i64 cat, String room, f64 unknown_0, f64 unknown_1, f64 unknown_2 }
```

Rooms seen: `Floor1_Large`, `Floor1_Small`, `Attic` (MewTree also lists `Floor2_Small`, `Floor2_Large`, `Basement`, and `""` = at the door). The two rooms on floor 1 are equally big: `Floor1_Large` is the left one and `Floor1_Small` the right one, and the app names them so. That floor 2 is the same way round is an assumption.
The three doubles look like position data — UNKNOWN.

## 6. `files/adventure_state` — TESTED (partly interpreted)

```
u32 version = 5
u64 member_count
member_count × i64 cat
... not interpreted (statuses, weather and more; varies in length)
u64 class_count, class_count × String      not interpreted; filled in as the collars are chosen
WString team_name                          empty until the party has set out
u64 lineup_count, lineup_count × i64 cat   the team as it was formed; the record ends here
```

The name and line-up are read from the end of the record. In one backup a cat had died on the way: it was gone from the
members and still in the line-up. Checked on 27 records from game 1.1 (days 0–82), all of which have this end.

Only the team that is out is stored. The table `winning_teams` exists but was empty in the day-82 save. Earlier teams
are found in the game's backups (`saves\backups`), of which the game removes older ones; a team counts only when its
cats have the same id and entropy as in the open save.

Absent when no adventure is running. The members match the cats with bit 19 set (except the day-1 tutorial party, which is reported as a warning).

## 7. `furniture` rows — TESTED

```
u32 version = 1
String furniture_id     e.g. "object_box", "set_robo_desk"
String aux              empty in our saves
String room
s32 x, s32 y
s32 × 3                 UNKNOWN (first looks like a sequence number, then 1, 1)
```

Room stats (Comfort, Stimulation, …) are **not** stored here. Since Phase 6 they are computed from the furniture
definitions in the user's own `resources.gpak` (`data/furniture_effects.gon`): see BREEDING_FORMULAS.md §15. An empty
`room` means the piece is in storage. The three trailing integers are `(n, 1, 1)` for every piece in our saves; whether
one of them marks a rare piece is UNKNOWN.

## 7a. `files/npc_progress` — TESTED

Favor progress of the characters that take cats. Worked out from our save; the counts match the cats' departure flags
for every character.

```
u32 header              38 in our saves
per character, in the order beanies, butch, tink, frank, jack, tracy, organ grinder, steven:
  u64 reached           reward steps reached
  reached × { String step_id; u32 UNKNOWN (1) }
  String next_step_id   the step worked towards (an id in data/npc_favor_unlocks.gon)
  u32 UNKNOWN
  u32 progress          favor (cats) counted towards next_step
  u32 UNKNOWN
  u8  UNKNOWN
  u32 UNKNOWN
  bool accepting        takes cats now
  bool unlocked
  36 bytes UNKNOWN
```

Strings are `u64 length + ASCII`. Reading stops at the first block that does not fit (an id outside `[a-z0-9_]` or
longer than 64 characters). Cats sent = Σ favor of the reached steps + progress.

## 7b. `files/unlocks` — TESTED

What the game has unlocked. Worked out from our saves (day 27 and day 41 of one campaign) and checked against
`data/adventure_progression_unlocks.gon` and the `sfunlockcounter_*` properties.

```
u32 version             3 in our saves
lists to the end of the record (7 in our saves), each:
  u64 count
  count × String id     (u64 length + ASCII)
```

| List | Holds |
|---|---|
| 0 | Classes (collar ids: Colorless, Fighter, Medic, …). TESTED |
| 4 | Bosses and minibosses unlocked by an `unlock_boss` (queenhippo, gambit, ratking, infestedduo on day 41; the same ids whose `sfunlockcounter_boss_unlock_<id>` reached the block's `repeat`). TESTED. Used by Path Guide |
| 1, 2, 3, 5, 6 | Abilities, passives, items, events and level groups, judging by the ids (e.g. Suplex, ThrillOfTheHunt, eatin_rats, bigsharklevels). Kept, not interpreted |

The properties `sfunlockcounter_<unlock id>` count how often an unlock's condition has been met (e.g.
`sfunlockcounter_boss_unlock_queenhippo = 3`: the Alley completed three times). TESTED.

## 8. Consistency checks run on every read

Reported as warnings, never "fixed":

- `sex == sex_dup`, sex and lifestage within known values, no unknown status bits.
- Dead flag equals campaign dead byte.
- `unknown_2 == "None"`, `unknown_3 == 1`.
- Heritable stats within 3..7 (the range seen so far).
- Injury stat deltas equal Σ injury counters × debuff table.
- Cat COI equals its `files/pedigree` COI; every cat has a pedigree entry.
- House and party members exist in `cats`; party members carry bit 19.
- Pedigree map sizes match their occupied slots.

Errors (record or structure skipped, rest of the save still read): unsupported versions, truncated or overlong records,
bad LZ4 data, invalid booleans, implausible lengths, missing tables.

## 9. Not yet parsed

`save_file_cat`, `unlocks`, `house_unlocks`, `name_gen_history_w`, `inventory_*`, `chapter_map`,
`trollengine_state`, `tutorial_tokens`, `winning_teams`. p0lymeric has patterns for several of these; they are not needed
for the current phases.
