# Changelog

## Unreleased

### Phase 4 – Genealogy (2026-12-16)

Added
- `CatManager.Breeding`: `KinshipCalculator` (the game's own kinship/COI algorithm, ported from mewgenics_analysis; topological pre-computation, iterative and memoised, pedigree cycles reported instead of looping), `Validate` against every value the game stored, `RelationshipAnalyzer` (shared ancestors, the lines to each and their share of φ, relatedness r), `PedigreeCompleteness` (depth, complete depth, founder and unrecorded lines, confidence), the descriptive risk scale.
- Core: `GenealogyLayouts.Individual` (ancestors above, descendants below, siblings beside; per-branch expand/collapse; repeated cats marked) and `GenealogyLayouts.Colony` (every family laid out by generation with barycentre ordering, families packed in shelves, cats without any recorded family in a grid).
- WPF: Family Tree page with "One cat" and "Whole colony" modes, zoom (wheel, +/−), pan (drag, arrows), fit, focus by click, compare by Ctrl+click or the combo box, highlighting of ancestors/descendants, the compared cat, shared ancestors and the lines to them, status stripe (in house, adventure, dead, given away), side panel with inbreeding, pedigree confidence, relationship in words, φ, the expected kitten COI, r and the shared ancestors with their paths. Genetic Analysis page: COI of every cat next to the game's value, pedigree depth and confidence, and the check against the game. Cat details: recomputed inbreeding, pedigree confidence and a "Family tree" button.
- `catmanager-diag kinship <save>`.
- `docs/BREEDING_FORMULAS.md`.
- 36 new tests (kinship, paths, completeness, layouts). 124 tests in total (41 parser, 83 app).

Verified
- Recomputed COI equals the game's stored values for all 15 saves and backups: 0 mismatches over cat records, pedigree entries and memoised parent pairs (main save 391 values).
- Both tree modes checked by screenshots on the supplied save (Sirka #57, Krimbalina #32 compared with Seger #39: φ 37.5 %, three shared ancestors, path list summing to φ). The colony view fits all 60 cats in one 3970 × 1320 px drawing (was 11 120 px wide).

Known limitations
- Unrecorded ancestors count as unrelated, as in the game; the confidence column shows where that applies.
- The colony view of a very large colony is drawn in full (no virtualisation yet); 60 cats render instantly.
- Risk bands are descriptive; birth-defect and disorder effects of inbreeding come in Phase 5.

### Cat pictures (2026-12-16)

Added
- Pictures of your own cats, drawn from the game's Flash art in your installation at run time (`swfs/catparts.swf`, `swfs/familytree.swf`, `textures/palette.png` inside `resources.gpak`). Nothing is extracted, bundled or written to disk.
- `CatManager.GameData`: SWF reader (shapes, sprites, bitmaps, symbols) and `CatArtComposer`, which builds the head (ears, eyes, eyebrows, mouth, fur texture) and the whole cat (body, tail, legs, arms on the family-tree pose) from the parts, fur texture and palette stored for each cat. Mutated parts, birth defects and special sets use the same part frames, so they are drawn as the game draws them.
- WPF: the registry shows each cat's face in the Name column; the details view shows the whole cat (240 × 240, vector, scales without blur). Pictures load in the background; the neutral icon stays until a picture is ready or when the game is not installed (the details view then says why).
- `catmanager-diag catart <save>`: checks that every cat can be composed.
- 10 tests (synthetic SWF and PNG; one draws all cats of the supplied save from the installed game). 88 tests in total.

Verified
- All 59 cats of the supplied save are drawn (face and whole body), checked visually on a contact sheet and in the app (registry and Lady Oscar's details). Composing all 59 takes about 0.2 s after the art has loaded (about 30 ms).

Known limitations
- The pose is the static family-tree pose; no animation, equipment, scars or collar colour.
- Colours follow MewTree's palette shader (grey → palette entry); small differences from the game's own shader are possible.

### Phase 3 – Core application (2026-12-16)

Added
- `CatManager.GameData`: reads names and descriptions from the user's `resources.gpak` at run time (gpak index, GON parser ported from MewTree, localisation CSV with language choice and markup/placeholder cleaning). Catalog of 3076 abilities, 511 passives, 1134 items and 760 mutation entries on game 1.1, loaded in about 0.3 s. Variants are named "<base>+"; mutation names come from the GON comments; birth defects from the `birth_defect` tag and missing parts (-2).
- Core: `PedigreeGraph` (recorded parentage only, including ancestors without a cat record; generation, ancestors, descendants, siblings, pedigree depth; cycle-safe), `ColonyModel`/`CatOverview`, `CatFilterCriteria` + `CatFilter` (name, class, sex, status, generation, per-stat and total minimums, inbreeding range, mutations, disorders, abilities, passives, parent/child/ancestor/descendant, favourites, tags), inbreeding labels.
- `CatManager.Infrastructure`: SQLite store for notes, tags and favourites per campaign; JSON settings (theme, last save, gpak path, text language, hidden columns, filter presets); file logging.
- `CatManager.WPF`: main window with the nine sections (Family Tree, Breeding Planner, Pair Ranking, Genetic Analysis and Colony Statistics are placeholders that say which phase brings them), dark Fluent theme by default with a light option, automatic save discovery and reopening, open dialog, reload, a banner when the save changes on disk, dashboard with counts and parser messages, cat registry (virtualised, sortable, filterable, saved presets, show/hide columns, colour-coded stats and status, neutral portrait icon), cat details (stats split into base / level-up / injury, abilities, passives, disorders, mutations and equipment with game descriptions, family links, lover/rival, notes, tags, favourite). Shortcuts: Ctrl+O, F5, Ctrl+F, Ctrl+1–9, Enter, Space.
- `catmanager-diag gamedata`.
- 37 new tests (`CatManager.Tests`); 78 in total.

Changed
- `BodyPart.IsMutation` renamed to `IsMutationTableEntry`: an index of 300 or more also covers birth defects (700+) and special sets (900), which only game data can tell apart.

Verified
- The app loads the supplied campaign (59 cats, 0 issues) and shows registry, search and details correctly (checked by screenshots). Values shown for cat 23 match the parser tests.

Known limitations
- The reload banner was not exercised against a live game save (it needs the game to write the file).
- Without game data (no installation found), mutation entries that are not missing parts cannot be classified and the Defects column shows "?".
- Generation is computed from recorded parents (founders = 0); the game does not store a generation number.
- Inbreeding shown is the coefficient the game stored for each cat; our own Wright calculation arrives in Phase 4.
- UI text is English, like the game data shown next to it.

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
