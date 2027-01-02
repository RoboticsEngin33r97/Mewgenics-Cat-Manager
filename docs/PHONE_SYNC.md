# Phone sync

How the desktop app shares a save with the user's own phone. Rules: CLAUDE.md §15. Status 2026-12-23: the computer's
side and the shared libraries are built and tested. The Android app (`CatManager.Android`) works on a real phone: pairing, sync, fetching the game files over wifi and leafing
through animated cats (0.1.1), the cat list and detail page (0.2.0), editing of notes (0.3.0) the family tree (0.4.0), the Breeding Planner (0.5.0), Pair Ranking with class colours (0.6.0), Colony Statistics (0.7.0) and the Team Builder (0.8.0).
0.9.0 adds House Boss, 0.10.0 the new Adventure Team, 0.11.0 the damage estimate and a more patient connection, and 0.12.0 the difficulty choice and more warnings, and 0.13.0 the Today page and a shorter menu; they are built but not yet tried on a phone.

## The app

- **Today**: the first page, with the desktop's advice for the day (`TodaySheet`, shared; a test compares the two for every goal). Tap a cat to see why.
  **My goal** chooses what to breed for, the wanted classes and how many cats to keep. These stay on the phone and are not synced.
  Breeding, Best pairs, Statistics, Team Builder and House Boss are shown only with "Show advanced pages" in Settings.
- **My cats**: every cat of the save with its face, class, level, place and heritable stats. Search (name, class, tag, note), filter, sort.
  Living cats come first (`CatList`).
- **A cat**: large and animated (a dead one lies still), notes, stats, abilities, passives, disorders, mutations, items, injuries,
  facts, parents and kittens (`CatSheet`). The star makes it a favourite.
- **Notes**: favourite, tags (with the tags of other cats to pick from) and note. Saved when the user leaves the page or the app,
  then sent if the computer is reachable. The status line says how many changes are waiting.
- **Family tree**: one cat's family, or the whole colony. The cards are placed by the desktop's own layout (`GenealogyLayouts`), so both show
  the same recorded parents. Drag, pinch, tap a cat to follow its line, + and – to show and hide parents or kittens (`FamilyTreeScene`,
  `PanZoom`).
- **Breeding**: two cats and a room (or its Stimulation by hand), and what a kitten can inherit, with the confidence labels of
  BREEDING_FORMULAS.md and the shared ancestors. The desktop's engine does the sums (`PairPlanner`); a test compares every possible pair.
  Rooms can only be chosen when the phone has the game's files, since the furniture's effects are there. No Monte Carlo on the phone.
- **Best pairs**: the desktop's Pair Ranking (`PairRanker`) with the same goals, presets and weights (`RankingGoals`), and why each pair has its points.
- **Statistics**: the desktop's Colony Statistics (`ColonyStatistics`) in three parts, filtered by status, class, sex and generation
  (`ColonySheet`, `ChartDrawing`). What the save cannot tell is listed as such. Role scores are only on the desktop.
- **Team Builder**: the desktop's adventure teams (`AdventureGuide`, through `TeamSheet`): the suggested team, two alternatives, and why each cat takes its
  class. The unlocked classes are ticked on the phone and stay there; they are not synced. Path Guide is only on the desktop.
- **House Boss**: the boss the save announces, how to prepare, and the retired cats to send against it or another boss (`HouseDefence`, `HouseBossGuide`,
  through `BossSheet`). The button on the first page counts the days down. The portraits are in `swfs/portraits.swf`, offered from desktop 0.13.0 on.
- **Class colours**: a button on the list draws cats in the colours of their class; frames of abilities and passives always have their class's
  colour (`ClassColours`, shared with the desktop). The frames are in `swfs/ui.swf` (46 MB), which the computer offers from this version on;
  a phone that already has the other files fetches only that one.
- **Settings**: pairing, whether the phone may keep the game's files, and the advanced pages.

Pictures are drawn from memory (`ArtView`), not through Android's image loader, which may keep unencrypted copies on disk.

## What goes where

| Data | Direction | On the phone |
|---|---|---|
| The open save (about 100 kB, a copy as one SQLite file) | computer → phone | Read with the same parser, so registry, tree and calculations are the same code |
| Notes, tags, favourites | both ways | Edits wait on the phone until the next sync |
| Game files: text data, seven SWF files, the palette, boss levels, and the sounds the app plays | computer → phone | Encrypted, fetched once and after a game update |

Measured: 161 MB for a colony with 118 cats. The voices are a large part of it, so the size grows with the number
of different voices. `PhoneGameData` picks the files; the server refuses any other.

## Protection

- **Off by default.** While off, nothing listens on the network.
- **Home network only.** Connections from outside the private address ranges are dropped.
- **Encrypted.** TLS 1.2/1.3 with a certificate made on the computer. The QR code holds its SHA-256 fingerprint and the
  phone accepts no other machine.
- **Paired phones only.** The QR code's 128-bit code works once, for five minutes, and is traded for a 256-bit token.
  The computer keeps only a hash of the token. Removing a phone stops its token at once; what it already has stays on it.
- **The computer's private key** and the phone list are in `phones.dat`, encrypted for the Windows user (DPAPI).
- **The phone cannot name a file on the disk or write a save.** It can read the open save and the listed game files, and
  edit notes.

### The phone's files (`SecurePack`)

Two files in the app's private folder: `g.bin` (game files) and `s.bin` (saves, notes, pairing). AES-256-GCM per entry,
a key per file derived (HKDF-SHA256) from a random master key. Entry names are encrypted too, and a changed file is
refused. There is no method that writes an entry out as a file.

On Android the master key is wrapped by a key in the Android Keystore (`PhoneKey`), the files are in `noBackupFilesDir`/cats,
backup and device transfer are off, and there is no export or share function. Sounds are played from memory (`Speaker`).
While the save (not game data) is being read, a plain copy lies in the app's private cache, and is then deleted. Game files are kept only after the
user agrees, and switching that off deletes them.

Limits: on a rooted phone the owner can still get at an app's memory, and a screenshot shows what is on the screen.
A Debug build is debuggable, which lets a computer on USB into the private folder: **put only Release builds on a phone.**

## Merging notes

Each side is compared with the version both had at the last sync (`NotesMerge`); clocks are not used.

- Favourite: the side that changed it wins; if both did, they agree.
- Tags: additions and removals from both sides apply.
- Note: the side that changed it wins. Both changed: both texts are kept, the phone's under `--- From the phone ---`.
  Line ends (Windows and Android differ) do not count as a change.
  Cleared on one side and rewritten on the other: the text stays.

The same rule joins what is being typed on the phone with what a sync brings in the meantime.

## Interrupted sync

The phone syncs when it starts, when the user comes back to it, after an edit, and with the Sync button. Edits are sent first. A file is written next to the old one and replaces it only when complete. If the network goes
away while game files arrive, those that came are kept and the next sync asks for the rest.

If the computer's address changed, the phone broadcasts a question with the fingerprint and connects to whoever answers,
but only accepts the right certificate.

## Known limits

- Only the save open on the computer is offered. Notes for other saves the phone has are synced anyway.
- Port 47821 (TCP and UDP) is fixed. Windows may ask to allow it: private networks only.
- The desktop app must be running.
- The prototype shows cats in their own fur colours, without items; class colours and items are desktop settings that are not synced.

## Tests

`SyncTests`: encryption and tampering, merging, pairing, strangers and impostors, offline edits, edits during a sync,
a lost connection, and (with the game installed) real cats posed and voiced from the encrypted copy alone.

`SkiaTests`: a real cat lives a minute on the phone's stage. One-off check 2026-12-23: 177 pictures of real cats (59 cats,
three poses) drawn with Skia and with the desktop's renderer differ by 0.4 of 255 on average, 0.64 at most.

## Building the phone app

It is not in `MewgenicsCatManager.slnx`, so the desktop app builds without Android tools. Needed: the workload
(`dotnet workload install maui-android`, as administrator), a JDK and the Android SDK. Their paths go in
`src/CatManager.Android/CatManager.Android.csproj.user` (not committed) as `AndroidSdkDirectory` and `JavaSdkDirectory`.

    dotnet publish src/CatManager.Android -c Release -r android-arm64

The APK is signed with the .NET Android debug key of the computer that built it. An APK from another computer cannot
update it: uninstall first, then pair and sync again.

After a crash the app shows the reason at the next start (`CrashReport`). It is kept on the phone only and sent nowhere.
