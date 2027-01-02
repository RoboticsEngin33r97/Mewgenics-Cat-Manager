# Architecture

Current state after Phase 5. The full target layout is in `INITIAL_ANALYSIS.md` §6.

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
    GameCatalog              IGameCatalog over abilities/passives/items/mutations/furniture_effects/passive_pools/classes GON files and class names
    Swf/                     SWF reader (FWS/CWS): symbols, sprite display lists, DefineShape 1–4 as fill loops +
                             strokes, lossless bitmaps (ported from MewTree catface.py)
    CatArt/                  PalettePng (palette.png rows), CatArtComposer: CatLook → face or whole-cat ArtNode tree
                             + GameIconLibrary (ability/passive/disorder icons of ability_icons.swf, status icons of ui.swf)
                             Audio/GameSoundBank (combat_sfx.gon: sounds tied to animation frames)
                             (CatHeadPlacements + familytree_fla.cat_6 rig, per-cat parts, palette shader, clip masks)
                             + Pose(): the game's house animations of swfs/catanis.swf (CatTest labels, nested clips on their
                             own timelines, CatFace: closed eyes / open mouth); CatBehaviour: idle, activities, blinks, sound cues
    Audio/                   CatVoiceLibrary (audio/voices/<voice>.gon groups + WAV files), WavReader (PCM/float), Resampler (pitch)
  CatManager.Breeding       Genetics/: KinshipCalculator (game COI algorithm + validation), RelationshipAnalyzer
                             (shared ancestors, Wright paths, r), PedigreeCompleteness, InbreedingRiskScale
                             Inheritance/: BreedingRules, ParentGenetics, InheritanceCalculator (exact), KittenSimulator (Monte Carlo)
                             Rooms/: RoomCalculator (room stats as furniture sums + crowding), StimulationEvidence
                             (checks the Stimulation rule against kittens born between two saves)
  CatManager.Analytics       ColonyStatistics (overview, genetics, diversity, history; filterable), CatEvaluator +
                             RoleProfile (configurable role scores), PairRanker (weighted objectives over all pairs, explained),
                             ClassAdvisor + ClassProfile (best cats and pairs for a class, weights from game class data),
                             ColonyHumor (game cat lines and NPC tips, the app's own jokes; presentation only)
  CatManager.Infrastructure  Microsoft.Data.Sqlite, Logging.Abstractions
    AppPaths                 %LOCALAPPDATA%\MewgenicsCatManager (override: CATMANAGER_DATA_DIR), save key
    SqliteUserMetadataStore  userdata.db: notes, tags, favourites per (save key, cat id)
    SettingsStore/AppSettings settings.json: theme, last save, gpak path, text language, hidden columns, filter presets
    FileLoggerProvider       logs\catmanager-yyyyMMdd.log, 14 days
  CatManager.Sync            Sharing with the user's phone; used by both the desktop app and the phone app (PHONE_SYNC.md)
    SyncServer/SyncIdentity  TLS server on the home network, certificate, one-time pairing, paired phones
    SyncClient/PhoneLibrary  The phone's side: pairing, sync, offline copy of saves, notes and game files
    SecurePack               One encrypted file with named entries (AES-256-GCM)
    PhoneGameData            Which game files a phone gets
    NotesMerge               Three-way merge of notes, tags and favourites
  CatManager.Skia            Draws and animates cats with SkiaSharp for the phone app (SkiaArt, CatStage, CatDrawings), its family
                             tree (FamilyTreeScene, PanZoom), and what its pages say
                             (CatList, CatSheet, PairPlanner, ColonySheet with ChartDrawing, TeamSheet, BossSheet). Rankings and class colours are shared with the
                             desktop (RankingGoals in Analytics, ClassColours in GameData)
  CatManager.Android         net10.0-android (MAUI). The phone app, a prototype; not in the solution (PHONE_SYNC.md)
  CatManager.WPF             net10.0-windows, CommunityToolkit.Mvvm, Microsoft.Extensions.DependencyInjection
    App                      DI composition root, Fluent theme (dark default), unhandled-exception logging
    Services/                ColonyService (load + metadata), GameCatalogService, SettingsService,
                             SaveWatcher (FileSystemWatcher, debounced), DialogService
                             CatVoiceService (NAudio mixer: the cat's voice group, random file, its pitch, volume)
    Portraits/               ArtDrawingBuilder (ArtNode → frozen WPF Drawing, off the UI thread, shared geometry cache),
                             PortraitService (loads the art once, caches DrawingImage per appearance and face)
                             GameIconService (game icons, cached per icon)
    Controls/               ZoomPanHost (zoom around cursor, pan, fit, centre on a point), ChartView (column, bar, line
                             and donut charts drawn in OnRender, validated palette, hover tooltips), AnimatedCat (living
                             whole cat in the details, synced with its voice; hold to pet), CatPortrait (blinking face), GameIcon
    ViewModels/              Main (navigation, load, shortcuts), Today (DayAdvisor's plan), Dashboard, Registry, CatRow, CatDetails, FamilyTree,
                             GeneticAnalysis, BreedingPlanner, PairRanking, ClassAdvisor, ColonyStatistics, Settings
    Views/ Themes/ Converters/
  CatManager.DiagnosticCli   catmanager-diag list | summary | export | gamedata | catart | kinship | breed | breedcheck |
                             rooms <save> | stimcheck <saves or folders> | gpak <filter> [outDir] (text data only) | swf <entry> [filter] (local study only)
tests/
  CatManager.Parser.Tests    Parser; synthetic records + real-save tests (skipped without saves/)
  CatManager.Tests           GameData (synthetic gpak/GON/CSV), SWF/palette/composer (synthetic SWF + PNG;
                             one test draws every cat of saves/ from the installed game, skipped without it), PedigreeGraph, CatFilter, metadata store, settings,
                             kinship/COI, Wright paths, pedigree completeness, genealogy layouts, inheritance rules and Monte Carlo,
                             room stats, disorder pool, mutation cap, statistics, role scores, pair ranking, voices, WAV,
                             pitch, cat behaviour, animation poses (one test animates and voices real cats from the game)
```

Principles in force:

- **Read-only.** Only the private copy of a save is opened by SQLite. resources.gpak is opened for reading only.
- **Strict parsing.** Records are read sequentially and must be consumed exactly; unknown versions are rejected, not guessed.
- **No silent defaults.** Unknown generation, unknown parentage and unclassified mutations stay unknown (`null`) and are shown as such.
- **Game data vs. user data.** `SaveSnapshot` holds only game data. User notes, tags and favourites live in the app's own
  database, keyed by a save key (`<SteamID>/<slot>.sav`; backups map to their slot) and `CatId`, so they survive reloads.
  The same database keeps the adventure teams seen so far (`SqliteTeamStore`), which the game itself forgets.
- **No game assets in the repository.** Names and descriptions are read from the user's installation at run time;
  tests use invented data only.
- **UI thread stays free.** Save reading, game-data loading and model building run on background tasks.
