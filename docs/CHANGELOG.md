# Changelog

## Unreleased

### Phase 2 – Save parser (2026-12-16)

Added
- Solution `MewgenicsCatManager.slnx` (.NET 10): `CatManager.Core`, `CatManager.SaveParser`, `CatManager.DiagnosticCli`, `CatManager.Parser.Tests`.
- Core domain models for parsed game data: `CatRecord`, `CatStats` (heritable / levelling / injury layers kept apart), appearance, abilities, passives, disorder slots, equipment, personality, campaign state, injuries; `SaveSnapshot` with pedigree, house, adventure party, furniture, properties and parse issues; `CatStatusResolver`.
- Read-only save reader: private temp copy (stable-copy check, journal detection, retries), SQLite integrity check, strict sequential cat record parser for format 19, pedigree hash maps, `house_state`, `adventure_state`, furniture rows, properties, version detection, consistency checks.
- Steam / save / resources.gpak discovery (ported from MewTree).
- `catmanager-diag` CLI: `list`, `summary`, `export` (JSON).
- 41 unit tests: binary reader, LZ4 framing, record round trip and rejection cases, pedigree maps, state readers, status, validation, working copy, and real-save tests (skipped when `saves/` is absent).
- `docs/SAVE_FORMAT.md`, `THIRD_PARTY_NOTICES.md`.

Verified
- All 18 saves of the supplied campaign (game 1.1, day 1–27) and the empty test slot parse with zero errors; every cat record is consumed exactly and passes all consistency checks.

Known limitations
- Only cat record format 19 is supported; other versions are reported and skipped.
- `adventure_state` is only read up to the member list; most `files/*` entries are not parsed.
- Several record fields are kept but not understood (marked UNKNOWN in SAVE_FORMAT.md).
- MewTree itself could not be run for a side-by-side comparison (no Python on the development machine); the field layout was checked against its source instead.

### Phase 1 – Analysis (2026-12-16)
- `docs/INITIAL_ANALYSIS.md`.
