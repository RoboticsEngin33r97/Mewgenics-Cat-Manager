# Mewgenics Cat Manager

Unofficial Windows companion for Mewgenics: read your save, browse every cat, family trees and breeding analysis.
It never modifies the game's save.

Status: **Phase 3 (core application: registry and cat details) done.** Family tree, breeding and statistics follow in later phases. See `docs/CHANGELOG.md`.

## Run

```
dotnet run --project src/CatManager.WPF
```

The app finds your Steam saves and opens the most recent one (or use Ctrl+O). Names and descriptions come from
`resources.gpak` in your Mewgenics installation. Your notes, tags, favourites and settings are stored in
`%LOCALAPPDATA%\MewgenicsCatManager`.

## Build and test

Requires the .NET 10 SDK (or newer SDK with the .NET 10 runtime).

```
dotnet build MewgenicsCatManager.slnx
dotnet test MewgenicsCatManager.slnx
```

Tests in `RealSaveTests` use save files in `saves/` (not committed) and are skipped when it is absent.

## Diagnostic tool

```
dotnet run --project src/CatManager.DiagnosticCli -- list
dotnet run --project src/CatManager.DiagnosticCli -- summary <path-to.sav>
dotnet run --project src/CatManager.DiagnosticCli -- export <path-to.sav> --out out/cats.json
dotnet run --project src/CatManager.DiagnosticCli -- gamedata [path-to-resources.gpak]
```

## Documentation

- `docs/INITIAL_ANALYSIS.md` – analysis and plan
- `docs/SAVE_FORMAT.md` – save format, sources and verification status
- `docs/ARCHITECTURE.md` – project structure
- `THIRD_PARTY_NOTICES.md` – licenses and attribution
