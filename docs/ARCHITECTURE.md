# Architecture

Current state after Phase 2. The full target layout is in `INITIAL_ANALYSIS.md` §6.

```
src/
  CatManager.Core            Domain models, no dependencies except the BCL
    Models/                  CatId, CatRecord, CatStats/StatBlock, CatAppearance/BodyPart, CatAbilities, enums
    Save/                    SaveSnapshot, PedigreeData, HouseAssignment, AdventureParty, FurniturePlacement,
                             ParseIssue, GameVersionInfo, CatStatusResolver
    Abstractions/            ISaveReader
  CatManager.SaveParser      Microsoft.Data.Sqlite, K4os.Compression.LZ4, Logging.Abstractions
    Binary/                  SaveByteReader (bounds-checked, field-named reads), SaveFormatException
    Records/                 CatBlobDecoder, CatRecordReader, PedigreeReader, House/Adventure/Furniture readers
    Discovery/               SaveLocator (Steam, saves, resources.gpak)
    SaveWorkingCopy          Stable private copy of the save
    SaveFileReader           ISaveReader: copy → SQLite → parse → cross-check → SaveSnapshot
    CatRecordValidator       Consistency checks → warnings
  CatManager.DiagnosticCli   catmanager-diag list | summary | export
tests/
  CatManager.Parser.Tests    xUnit; synthetic records + real-save tests (skipped without saves/)
```

Principles in force:

- **Read-only.** Only the private copy is opened by SQLite.
- **Strict parsing.** Records are read sequentially and must be consumed exactly; unknown versions are rejected, not guessed.
- **No silent defaults.** `-1` references become `null`, the HP sentinel becomes `null`, missing structures become issues.
- **Nothing is dropped.** Unknown fields are kept on the models; every problem is a `ParseIssue` on the snapshot.
- **Game data vs. user data.** `SaveSnapshot` holds only game data; user metadata (Phase 3) will link through `CatId`.
