# Mewgenics Cat Manager

An unofficial, fan-made Windows companion app for **Mewgenics**. It reads your save file and helps you understand
and plan your colony: every cat that has ever lived in it, complete family trees, inbreeding, and what two cats'
kittens are likely to inherit.

**It never changes your save.** The save is copied to a private temporary file and only read. Everything runs locally
on your PC: no accounts, no cloud services, no telemetry and no calls to
the internet. Phone sync, off by default, talks only to phones you pair yourself on your home network.

> **Made with AI, checked by a human.** This application was written with an AI coding assistant (Claude Code by
> Anthropic). A human checked the results against real Mewgenics game data: a real campaign save (59 cats, 18 save
> files) and the game installation. Where a number comes from community documentation or an estimate rather than the
> game itself, the app says so (see [Accuracy](#accuracy)).

## At a glance

| | |
|---|---|
| [![Today](docs/images/today.png)](docs/images/today.png) | [![Cat Registry](docs/images/registry.png)](docs/images/registry.png) |
| **Today**: who to give away, who to send, who shares a room tonight, and the goal you breed for. | **My Cats**: every cat that has lived in your colony, with filters, sorting and saved presets. |
| [![Cat Details](docs/images/details.png)](docs/images/details.png) | [![Family Tree](docs/images/tree.png)](docs/images/tree.png) |
| **Cat Details**: stats, mutations, abilities, parents and children. The cat moves, meows and purrs like it does in the game. | **Family Tree**: ancestors, siblings and descendants from the save's own parentage, with inbreeding worked out. |
| [![Breeding Planner](docs/images/breeding.png)](docs/images/breeding.png) | [![Team Builder](docs/images/team.png)](docs/images/team.png) |
| **Breeding Planner**: what two cats' kittens can inherit, with the room's Stimulation and how sure each number is. | **Team Builder**: the best team and classes for the next adventure, and the four retired cats to send against a House Boss, with a countdown to the next one. |
| [![Colony Statistics](docs/images/stats.png)](docs/images/stats.png) | [![Life Cycle](docs/images/life.png)](docs/images/life.png) |
| **Colony Statistics**: status, sex, classes, generations, mutations and inbreeding, with charts and filters. | **Life Cycle**: one cat's life from birth to today, and the lifelines of the whole colony. |
| [![Photo Studio](docs/images/photo.png)](docs/images/photo.png) | |
| **Photo Studio**: portraits and group photos in the game's poses, saved as PNG or as an animated GIF. | |

The screenshots show a real campaign. The cats and icons in them are the game's own art, drawn by the app from the
game installation (see [Legal](#legal)).

## What it does

**Every day**
- **Today**: the start page. What matters most now, who to give away and to whom, who to send on an expedition, and who
  shares a room tonight. Each cat has its stats and one line of advice; click it to see why. Choose what you breed for:
  strong all-round cats, cats for the classes you want, or 7 in every stat.

The menu shows Today, My Cats, Family Tree, Photo Studio and Settings. Turn on **Show advanced information** in Settings
for all the pages below.

**Your colony**
- **Dashboard** (Ctrl+D): cats at home, on adventures, dead and departed, generations, highest inbreeding, disorders.
- **My Cats**: a sortable, filterable table of every cat with its stats, class, status, mutations, abilities and
  inbreeding. Saved filter presets and configurable columns.
  Dead cats carry the game's tombstone and lie in its "play dead" pose.
- **Cat Details**: everything the save knows about a cat: base and current stats, abilities, passives, disorders,
  mutations, injuries, equipment, parents, children, siblings and relationships. You can add private notes, tags and
  favourites, which are stored by the app and never in the save.

**Genetics and breeding**
- **Family Tree**: a tree for one cat or for the whole colony, built only from the parentage recorded in the save. You
  can zoom, pan, expand and collapse branches, and compare two cats to see their shared ancestors.
- **Inbreeding**: Wright's coefficient, computed with the game's own kinship algorithm. On the test saves it matches
  the game's stored values for every cat.
- **Breeding Planner**: pick two cats to see what their kittens can inherit:
  - each base stat, with its expected value and the chance of reaching a target;
  - each active and passive ability;
  - mutations per body part, disorders and birth defects;
  - twins.

  The room's Stimulation is worked out from its furniture. An optional Monte Carlo simulation of up to 1,000,000 kittens
  checks the calculated chances.
- **Pair Ranking**: every eligible pair, ranked by weighted objectives you set, such as maximising Constitution,
  keeping a mutation or avoiding inbreeding. Each score is explained.
- **Class Advisor**: pick a collarless cat to see which class suits it best, or pick a class to see the three collarless cats in the house best suited to it (only they can
  be given a class), and the pairs of living cats, retired ones included, most likely to produce a suitable kitten.
  Every pair, best and worst, shows its three strongest pros and cons: which stats, Stimulation, disorders and
  inbreeding help or hurt, and what you trade off by picking it.
- **Team Builder** (Ctrl+T): suggests the team for your next adventure and the class each cat should take, from the
  collarless cats in the house, with two alternatives. A cat's own abilities and passives pull it towards their class
  (a cat with Cleric spells leans to Cleric). Tick the classes you have unlocked; you can leave your best
  breeders at home. For a **House Boss** fight it suggests the four strongest retired cats in the house, weighing
  their stats, abilities, passives and disorders and whether the team has a front line, a healer and ranged damage. Pick a
  specific boss and it also weighs what helps against that boss: classes, ability elements and effects, and the
  abilities and passives its wiki page recommends. It reads the coming boss and the days left from your save and shows
  a countdown with tips to prepare.
- **Keep or Give Away** (Ctrl+G): which living cats are worth keeping for breeding and which you could give away, with
  the reasons (the kittens it can have, its stats, rare mutations, health, age), and which character would take each one: Tink,
  Baby Jack, Dr. Beanies, Butch, Frank or Tracy. It shows how many cats you have sent each of them and what their next
  reward needs, read from the save.
- **Genetic Analysis** and **Colony Statistics**: diversity, mutation and disorder distributions, generations and
  history, with charts and filters.
- **Life Cycle**: follow a cat from birth (or its arrival as a stray) through its litters, class, expeditions and
  injuries to today or its end, with the lifelines of the whole colony on one chart. Facts the save keeps without a date
  are shown without one.

**Your cats, alive**
- Pictures of *your* cats, drawn from the game's own art in your installation.
- In the cat details the cat plays the game's house animations, with the same sounds the game plays on the same
  frames. It blinks, meows with its own voice and pitch, purrs, kneads, scratches its ear and sleeps. Hold
  the left mouse button on it to pet it.
- Game icons for abilities, passives, disorders and injuries.
- A radio bar with the game's radio songs (pick, random, repeat, shuffle, volume), played from memory only.
- A Photo Studio: portraits and group photos of expedition cats in the game's poses, saved as PNG or as a looping
  animated GIF. **Preview GIF** plays the animation live before you save it. Choose an adventure team and its name is
  written over the cats.
- Class colours and collars from the game, the game's own frames around ability, passive and disorder icons, and an
  enlarged preview with the description when you hover an icon.
- A **Class colours** button: show cats in their class's colours, as the game does, or in their own colours.
- An **Items** button: show the head, face and neck items and the weapon each cat wears on its picture in every view.
  Trinkets are carried, not worn, so the game never draws them on a cat.
- Pictures of every mutated body part, in the cat's colours (its class colours when Class colours is on), and of every
  equipped item in its own colours, in the game's item box. The game's own icons for the stats, class, level, HP, mutations,
  kittens, lovers, rivals and retired cats.
- A random cat from your colony in the top-left corner; click it for another.
- A little Mewgenics humour: cats say their class's lines from the game, Tink gives breeding tips, and the app adds
  a few jokes of its own.

Animation, sound, sound effects, humour and the radio can each be switched off in **Settings**. The app has dark and light themes.

## Install

Download the latest release from the [Releases page](https://github.com/RoboticsEngin33r97/Mewgenics-Cat-Manager/releases):

- **`MewgenicsCatManager-Setup-<version>.exe`**: an installer. It installs for your user (no administrator rights
  needed), adds a Start menu entry and, if you want, a desktop shortcut. Uninstall it from Windows Settings → Apps.
- **`MewgenicsCatManager-<version>-win-x64.exe`**: the whole app in one file. Put it anywhere and start it.

Neither needs .NET installed: the runtime is built in. The files are not code-signed, so Windows SmartScreen may warn
the first time; choose **More info** → **Run anyway**.

## Requirements

- Windows 10 (1809) or 11, 64-bit.
- To build from source: the [.NET 10 SDK](https://dotnet.microsoft.com/download).
- Mewgenics installed through Steam, for names, descriptions, pictures, icons and sounds. Without it the app still
  reads the save, but shows game ids instead of names and no pictures.

## Getting started

To run from source:

```powershell
git clone https://github.com/RoboticsEngin33r97/Mewgenics-Cat-Manager.git
cd Mewgenics-Cat-Manager
dotnet run --project src/CatManager.WPF
```

The app finds your Steam saves and opens the most recent one. You can also pick a save with **Ctrl+O**. While the game
writes to the save, the app notices and offers to reload. Your notes, tags, favourites and settings are kept in
`%LOCALAPPDATA%\MewgenicsCatManager`.

## Accuracy

The app aims to be correct and to show where its numbers come from. Every game rule it uses is documented in
[`docs/BREEDING_FORMULAS.md`](docs/BREEDING_FORMULAS.md), with its source and one of these labels:

| Label | Meaning |
|---|---|
| VERIFIED | Confirmed against the game's implementation or data |
| TESTED | Reproduced with real save data |
| DOCUMENTED | Taken from community documentation (version stated) |
| ESTIMATED | Based on incomplete information |
| UNKNOWN | Not understood yet |

The app shows these labels next to its results, so an estimate never looks like an exact game value. Breeding scores
and role weights are starting points you can change, not the one "best" choice.

## Project layout

| Project | Purpose |
|---|---|
| `CatManager.SaveParser` | Read-only save reader: SQLite, LZ4 and the binary cat records |
| `CatManager.Core` | Domain models, pedigree graph, family-tree layouts |
| `CatManager.GameData` | Reads names, art, icons and sounds from the game's `resources.gpak` at run time |
| `CatManager.Breeding` | Kinship and inbreeding, inheritance rules, rooms, Monte Carlo simulation |
| `CatManager.Analytics` | Colony statistics, cat evaluation, pair ranking, class advisor |
| `CatManager.Infrastructure` | Settings and the local database for notes and favourites |
| `CatManager.WPF` | The Windows app (WPF, MVVM) |
| `CatManager.DiagnosticCli` | `catmanager-diag`: exports a save to JSON and runs other checks |

More detail is in [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md), [`docs/SAVE_FORMAT.md`](docs/SAVE_FORMAT.md),
[`docs/GAME_MEDIA.md`](docs/GAME_MEDIA.md) and [`docs/CHANGELOG.md`](docs/CHANGELOG.md).

## Build and test

```powershell
dotnet build MewgenicsCatManager.slnx
dotnet test MewgenicsCatManager.slnx
```

Some tests read a real save from `saves/` and the installed game. Saves are never committed, so these tests are
skipped when either is missing.

Performance tests (a 3,000-cat colony) run with the rest; see [docs/QUALITY.md](docs/QUALITY.md) for the results and
what was checked for damaged saves.

Every push is built and tested on GitHub Actions; a version tag also publishes the installer and the single-file exe.
See [docs/RELEASING.md](docs/RELEASING.md).

Diagnostic tool examples:

```powershell
dotnet run --project src/CatManager.DiagnosticCli -- list
dotnet run --project src/CatManager.DiagnosticCli -- export <path-to.sav> --out out/cats.json
```

## Troubleshooting

- **Something went wrong:** go to **Settings → Your data → Open log folder**. The day's log and `crash.log` say
  what happened.
- **Windows SmartScreen warns about the download:** the files are not code-signed. Choose **More info** → **Run
  anyway**.
- **No pictures or names:** the app could not find Mewgenics. Set the path to `resources.gpak` in **Settings → Game
  data**.

## Legal

- Mewgenics is made by Edmund McMillen and Tyler Glaiel. This project has no connection to them, and they do not
  endorse it.
- The repository contains **no game assets**: no art, sounds, fonts or texts. The app reads them at run time from your
  own installation into memory only. It never writes them to disk and cannot export them. The one exception is the
  screenshots of the app in [`docs/images`](docs/images): they show the game's art as the app draws it from a game
  installation, to show what the app does. Mewgenics and its art belong to their makers.
- What you save yourself (a photo or GIF of your own cats) is your own picture, made from your own installation.
- Parts of the save parser and the cat-picture renderer were ported from
  [MewTree](https://github.com/TotSamiyMorzh/mewgenics-mewtree) (MIT). See
  [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md) for that and the other libraries used.
- This project is released under the [MIT License](LICENSE).
