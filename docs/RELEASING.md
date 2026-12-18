# Releasing

Releases are built by GitHub Actions (`.github/workflows/build.yml`) on a Windows runner. Every push to `main` is
built and tested, and its installer and exe are kept as a workflow artifact. A tag `vX.Y.Z` also publishes a GitHub
release with:

- `MewgenicsCatManager-Setup-X.Y.Z.exe`: an Inno Setup installer (`installer/MewgenicsCatManager.iss`). It installs per
  user by default, with no administrator rights, and offers an all-users install.
- `MewgenicsCatManager-X.Y.Z-win-x64.exe`: the self-contained single-file app.

Neither needs .NET on the user's computer: the .NET runtime and the native libraries (SQLite, WPF) are inside the
exe, which unpacks its native parts to `%TEMP%\.net` when it starts. No game files are part of a build; the app reads
them from the user's own installation at run time.

## Make a release

1. Set `<Version>` in `src/CatManager.WPF/CatManager.WPF.csproj` (the workflow refuses a tag that does not match).
2. Add the version's section to `docs/CHANGELOG.md`.
3. Commit, then tag and push:

   ```powershell
   git tag v0.4.0
   git push origin master:main --tags
   ```

## Build locally

```powershell
dotnet publish src/CatManager.WPF/CatManager.WPF.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none -o artifacts/publish
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" /DAppVersion=0.4.0 installer\MewgenicsCatManager.iss
```

The installer lands in `artifacts/`. Inno Setup 6 is needed only for the installer; the exe in `artifacts/publish`
works on its own.

## Known limits

- The files are not code-signed, so SmartScreen may warn on first start.
- Windows on ARM runs the x64 build through emulation; there is no native ARM64 build.
- The app icon (`src/CatManager.WPF/Assets/app.ico`) is original art drawn by `tools/IconGen`, not taken from the game.
