# Architecture

Current state after Phase 4. The full target layout is in `INITIAL_ANALYSIS.md` §6.

```
src/
  CatManager.Core            Domain models and pure logic, no dependencies except the BCL
    Models/                  CatId, CatRecord, CatStats/StatBlock, CatAppearance/BodyPart, CatAbilities, enums
    Save/                    SaveSnapshot, PedigreeData, HouseAssignment, AdventureParty, FurniturePlacement,
                             ParseIssue, GameVersionInfo, CatStatusResolver
    GameData/                IGameCatalog contract + MutationInfo/AbilityInfo/PassiveInfo/ItemInfo, EmptyGameCatalog
    Colony/                  PedigreeGraph (parents/children/generation/ancestors/descendants/siblings/depth),
                             ColonyModel + CatOverview (snapshot + graph + catalog), CatFilterCriteria/CatFilter,
                             Descriptors (inbreeding labels, orientation)
                             GenealogyLayouts (individual tree and colony layout, pure geometry)
    Abstractions/            ISaveReader, IUserMetadataStore (+ CatUserMetadata)
  CatManager.SaveParser      Microsoft.Data.Sqlite, K4os.Compression.LZ4, Logging.Abstractions
    Binary/ Records/ Discovery/ SaveWorkingCopy SaveFileReader CatRecordValidator   (see Phase 2)
  CatManager.GameData        Reads the user's own resources.gpak at run time; nothing is bundled
    GpakArchive              Index + on-demand entry reads
    GonParser                GON tokenizer/parser (ported from MewTree), keeps the comment after "{"
    GameTextTable, Csv       data/text/combined.csv, language column with English fallback, markup cleaning
    GameCatalog              IGameCatalog over abilities/passives/items/mutations GON files and class names
    Swf/                     SWF reader (FWS/CWS): symbols, sprite display lists, DefineShape 1–4 as fill loops +
                             strokes, lossless bitmaps (ported from MewTree catface.py)
    CatArt/                  PalettePng (palette.png rows), CatArtComposer: CatLook → face or whole-cat ArtNode tree
                             (CatHeadPlacements + familytree_fla.cat_6 rig, per-cat parts, palette shader, clip masks)
  CatManager.Breeding       Genetics/: KinshipCalculator (game COI algorithm + validation), RelationshipAnalyzer
                             (shared ancestors, Wright paths, r), PedigreeCompleteness, InbreedingRiskScale
  CatManager.Infrastructure  Microsoft.Data.Sqlite, Logging.Abstractions
    AppPaths                 %LOCALAPPDATA%\MewgenicsCatManager (override: CATMANAGER_DATA_DIR), save key
    SqliteUserMetadataStore  userdata.db: notes, tags, favourites per (save key, cat id)
    SettingsStore/AppSettings settings.json: theme, last save, gpak path, text language, hidden columns, filter presets
    FileLoggerProvider       logs\catmanager-yyyyMMdd.log, 14 days
  CatManager.WPF             net10.0-windows, CommunityToolkit.Mvvm, Microsoft.Extensions.DependencyInjection
    App                      DI composition root, Fluent theme (dark default), unhandled-exception logging
    Services/                ColonyService (load + metadata), GameCatalogService, SettingsService,
                             SaveWatcher (FileSystemWatcher, debounced), DialogService
    Portraits/               ArtDrawingBuilder (ArtNode → frozen WPF Drawing, off the UI thread, shared geometry cache),
                             PortraitService (loads the art once, caches DrawingImage per appearance)
    Controls/               ZoomPanHost (zoom around cursor, pan, fit, centre on a point)
    ViewModels/              Main (navigation, load, shortcuts), Dashboard, Registry, CatRow, CatDetails, FamilyTree,
                             GeneticAnalysis, Settings,
                             Placeholder (sections of later phases)
    Views/ Themes/ Converters/
  CatManager.DiagnosticCli   catmanager-diag list | summary | export | gamedata | catart | kinship <save>
tests/
  CatManager.Parser.Tests    Parser; synthetic records + real-save tests (skipped without saves/)
  CatManager.Tests           GameData (synthetic gpak/GON/CSV), SWF/palette/composer (synthetic SWF + PNG;
                             one test draws every cat of saves/ from the installed game, skipped without it), PedigreeGraph, CatFilter, metadata store, settings,
                             kinship/COI, Wright paths, pedigree completeness, genealogy layouts
```

Principles in force:

- **Read-only.** Only the private copy of a save is opened by SQLite. resources.gpak is opened for reading only.
- **Strict parsing.** Records are read sequentially and must be consumed exactly; unknown versions are rejected, not guessed.
- **No silent defaults.** Unknown generation, unknown parentage and unclassified mutations stay unknown (`null`) and are shown as such.
- **Game data vs. user data.** `SaveSnapshot` holds only game data. User notes, tags and favourites live in the app's own
  database, keyed by a save key (`<SteamID>/<slot>.sav`; backups map to their slot) and `CatId`, so they survive reloads.
- **No game assets in the repository.** Names and descriptions are read from the user's installation at run time;
  tests use invented data only.
- **UI thread stays free.** Save reading, game-data loading and model building run on background tasks.
