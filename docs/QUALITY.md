# Performance and reliability (phase 7)

Measured on 2026-12-18 on the developer's Windows 11 PC, game version 1.1.

## Large colonies

`tests/CatManager.Tests/PerformanceTests.cs` builds a made-up colony of 3,000 cats over many generations. Every
kitten has two parents from the last 150 cats, so the pedigree is deep and full of loops. Measured times:

| Work | Time |
|---|---|
| Build the colony model (generations, depth, overviews) | 41 ms |
| Kinship and inbreeding for all 3,000 cats | 232 ms |
| Relationship analysis of two late cats (shared ancestors, paths) | 381 ms |
| Colony statistics | 166 ms |
| Whole-colony genealogy layout | 165 ms |
| Lifelines of all cats | 12 ms |
| Pair ranking of the 60 living cats | 114 ms |

The tests fail if any of these goes over a generous budget (2–20 s), so a CI machine catches accidental quadratic or
exponential work, not small slowdowns.

In the app, a copy of a real save padded to 3,059 cats loads in about 2 s, like the real 59-cat save. It opens every
page in the same time as the small save. The dashboard listed one line per parser warning: 3,000 lines when cats had
no pedigree entry. That made it the one slow page, so it now groups repeated messages (`ParseIssueGroup`).

## Damaged saves

The parser and everything after it were run on 240 damaged copies of a real save:

- random bytes changed in cat records, in the `files` table (pedigree, house, adventure) or in `properties`;
- records cut short;
- the file itself cut short.

Each copy was parsed, then the colony, kinship, statistics, life cycles and pair ranking were computed and cats were
drawn. Damaged records become parser messages and the rest of the save is still shown; nothing crashed. A file cut
short is not a valid SQLite database. The app then shows *Could not load the save* with SQLite's reason.

## Security fixes

- **Entry names from the game archive** are never trusted as paths. `ArchivePaths.ResolveInside` refuses `..`,
  rooted, drive, UNC and device names, `:` (alternate data streams) and names that resolve outside the target folder.
  The diagnostic tool's `gpak` export is the only place that writes entries, and only text data (GameMediaPolicy).
- **Save copies:** the database, its `-wal` file and any `-journal` file are checked before and after reading: they
  must exist (or not) in the same way, with the same length and write time, and the bytes read must match. Otherwise
  the copy is dropped and retried, up to 5 times.

## Security review of 2026-12-19

- **Saves** are opened with `PRAGMA query_only = ON` and `trusted_schema = OFF`. Rows whose key or data has an
  unexpected type become parser messages instead of stopping the load. A save or `-wal` file over 512 MB is refused
  before it is read into memory. All SQL is constant text; nothing from a save is put into a query.
- **Game data** (`HardeningTests.cs`): zlib data in SWF files, SWF bitmaps and `palette.png` is inflated with a ceiling
  (the SWF's declared size, the bitmap's pixel count, the PNG's rows), so a decompression bomb is refused. PNG chunk
  lengths, image sizes and palette indices and SWF tag lengths are checked without integer overflow. GON nesting is
  limited to 256 levels, so a hostile file cannot overflow the stack (which would end the process). Archive entries
  over 1 GB are refused.
- Checked and found sound: bounds-checked binary reader with size caps before every allocation, the LZ4 size cap,
  parameterised SQL in the notes database, archive entry names never used as paths outside the target folder, and
  Explorer opened only on the app's own folders.

## Errors in the app

- **UI-thread errors:** written to the log and shown in a message; the app keeps running.
- **Errors in background tasks nobody waits for:** logged; the app keeps running.
- **Fatal errors on other threads, or a failure while starting:** written to `crash.log` in the log folder, even when
  the logger is not up yet, and shown before the app closes.
- **A damaged notes database (`userdata.db`):** no longer stops the save from loading. The cats are shown without
  notes, tags and favourites, with a warning banner, and the file is left untouched.
- **A damaged settings file:** set aside as `settings.json.broken`; defaults are used.
- **Logs:** kept for 14 days. **Settings → Your data → Open log folder** opens them.

## Not done

- **Code signing:** it needs a paid certificate. Until then SmartScreen warns on first start (see docs/RELEASING.md).
- **Screen readers:** the main controls and charts have accessible names, but no full screen-reader review has been
  done.
- **Languages:** the interface is in English only. Game texts follow the game's language setting.
- **UI timings:** measured through UI automation, which adds about 2 s to each page switch. They compare the small and
  large saves; they are not absolute page times.
