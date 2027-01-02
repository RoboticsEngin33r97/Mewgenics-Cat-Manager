# Changelog

## Unreleased

### 0.17.0: Today, and a simpler app (2027-01-02)

- New start page, Today: the day's advice in plain words. What matters most now, who to give away and to whom, who to send and as what, and who shares a room tonight. Each cat has its stats and one line of advice; click it to see why.
- Choose your goal on the Today page: strong all-round cats, cats for the classes you choose (any class, such as Druid or Tinkerer), or the very best with 7 in every stat. Who to keep, the pairs, the rooms and strays follow it (BREEDING_FORMULAS.md §32).
- Going for 7 in every stat, the app keeps a cat with each 7 you have, shows which stats nobody has at 7, and tells you when a stray brings one: a kitten never gets more than its better parent.
- The menu is shorter: Today, My Cats, Family Tree, Photo Studio and Settings. "Show advanced information" in Settings brings every other page back, with all filters and columns in My Cats (the Cat Registry before).
- Keep or Give Away is worked out anew. A cat's value now comes from the kittens it can have, with the risk of birth defects taken off, and from its own stats. A rare passive no longer outweighs strong stats. The app keeps four cats to a room, or the number you choose in Settings, instead of always giving away a quarter. Your best cat for each class you choose is always kept, a Cleric and a Tank to begin with (BREEDING_FORMULAS.md §22 and §31).
- The best breeding pairs are now ordered by what a good kitten is worth minus the risks, and allow distant relatives (BREEDING_FORMULAS.md §28).
- Fixed: a cat that only likes its own sex can have kittens with a neutral cat. Before, the advice left it out.
- The rooms are now called Left room and Right room, as you see them in the house. The save calls them large and small, but they are equally big.
- Ctrl+1 opens Today; the Dashboard is now Ctrl+D.
- Hold the left mouse button on a cat to pet it: it now plays the game's own petting animation and purrs until you let go. Before, a click made it chuckle.
- Photo Studio: two new poses to save as a GIF, the cat of the event screen after a good result (sitting among stars) and after a very good one (bobbing with joy).
- Photo Studio: choose an adventure team for the group photo. Its cats are ticked, those that fell on the way included, and its name is written at the top of the picture and the GIF. You can change the text. The team out now comes from the save, earlier ones from the game's own backups. The app remembers every team it has seen, since the game deletes old backups.
- A long caption is made smaller so it stays inside the picture.
- Faces smile and turn their ears where the game's animations say so.
- Phone app 0.13.0: starts with the same Today page, and My goal to choose what you breed for, the classes and how many cats to keep. My cats shows the living ones first. Breeding, Best pairs, Statistics, Team Builder and House Boss are shown when you switch on "Show advanced pages" in its settings. The choices stay on the phone.

### 0.16.0: The chance on a route, and difficulty (2026-12-28)

- Path Guide estimates the chance to finish the chosen route with the suggested team. It plays the route thousands of times with dice against the enemies each area can bring, common battles included, and shows a range for each area, the most dangerous fights and where to consider going home. An estimate, not a guarantee: positions, items, statuses, events and how you play are not in it (BREEDING_FORMULAS.md §30).
- New choice in the Team Builder: the difficulty you will play on. From Hard, bosses and minibosses have more health and elite traits; Path Guide and the Adventure Team count the health and warn. The save does not say which difficulty is set, so choose it yourself (BREEDING_FORMULAS.md §29).
- Path Guide and the Adventure Team now measure damage over five turns instead of ten, as fights last in the game's log, and bosses that take several turns a round weigh more. A boss's details show its turns.
- A warning when a cat that can deal electric damage, or a class that may start with it, goes through the Sewers: electricity spreads through water and can hit your own team.
- Phone app 0.12.0: the same difficulty choice and warnings (not the estimated chance: the phone has no common battles).
- Path Guide and the Adventure Team warn when the cats are hardly stronger than strays, and name the pair to breed first, what its kittens can expect and how Stimulation helps (BREEDING_FORMULAS.md §28).
- "Leave my best breeders at home" is now on from the start and keeps the cats of the two best breeding pairs and your favourites. Before, it could send your strongest cat and keep a weak one.
- Keep or Give Away never suggests giving away a cat of the two best breeding pairs.

### 0.15.0: Damage counts (2026-12-26)

- Path Guide, the Adventure Team and House Boss now count damage: about how much the team does per turn, against the boss's health and Brace. A team that hits too weakly gets a warning, and a second healer no longer takes the place of a cat that can win the fight. An estimate (BREEDING_FORMULAS.md §27).
- Phone sync: a computer that is busy when the phone connects is no longer taken for one that is away.
- Phone app 0.11.0: the same damage estimate in its teams, and the connection fix.

### 0.14.0: Teams chosen fight by fight (2026-12-24)

#### Path Guide (2026-12-24)

- Path Guide now chooses the team fight by fight. It reads what each cat's own abilities and passives do and matches them with every boss and miniboss on the route: their traits, the statuses they apply and the wiki's advice. The fight the team is least prepared for counts extra.
- Cats with little health lose points; passives that keep a cat alive give some.
- Each fight shows how many of the answers the team has. Click it to see who has which, what a class may be offered, and what nobody has.
- Warnings before you go: a short team, no cats to choose between, frail cats, and the fights with the weakest preparation.
- Fixed: abilities that hit from afar or hit an area are now recognised (the reach is in the game's ability templates, which were not read); before, one of the Hunter's 60 abilities was known as ranged.
- The numbers are estimates and show preparation, not a chance of winning (BREEDING_FORMULAS.md §26a).
- Path Guide and the Adventure Team count what a class brings: its basic attack (a Necromancer hits from afar, a Cleric's attack heals), and the chance of the ability and the passive a cat gets with the collar, from the game's own lists.
- Fixed: a plain melee hit was counted as area damage, a holy heal as Holy damage; raising the dead now counts as summons.

#### Adventure Team (2026-12-24)

- The Adventure Team now looks at more than stats and class: cats with little health lose points, and the team as a whole gets points for what it can answer in the bosses and minibosses of all areas you have unlocked.
- Each team shows what helps in most fights (healing, Cleanse, a front line, ranged and area damage, stuns), who has it and what is missing, with the same warnings as Path Guide.
- "Weigh the cats' abilities" off still gives a team from stats alone.
- House Boss: abilities that hit from afar now give the ranged role, and a heal a cat can only give itself no longer makes it a healer.
- Phone app 0.10.0: the same teams, warnings and answers in its Team Builder.

### 0.13.0: Phone sync, cats that look like the game's (2026-12-23)

#### Phone sync (2026-12-23)

- New in Settings: Phone sync. Off by default. It lets the Android app read the open save over the home network, and merges notes, tags and favourites both ways. Pair a phone with a QR code that works once, for five minutes; remove it again in the same place. The Android app is built from source (docs/PHONE_SYNC.md); it is not part of this release.
- The app starts again when phone sync was left on. It crashed at every start after sync had been switched on.
- Phone app 0.9.0: House Boss, with the days left on the button.
- Phone app 0.8.0: Team Builder for the next adventure.
- Phone app 0.7.0: Colony Statistics with charts and filters.
- Colony Statistics: "Births per day" also shows the days without births.
- Phone app 0.6.0: Pair Ranking, class colours, and the game's frames around abilities, passives, mutations and items. The desktop app must be this version too, since it hands out the art of the frames.
- Phone app 0.5.0: Breeding Planner: choose two cats and a room and see what a kitten can inherit.
- Phone app 0.4.0: family tree, for one cat or the whole colony, with drag, zoom and tap.
- Phone app 0.3.0: favourites, tags and notes can be edited on the phone, also away from home. The app syncs by itself after an edit and when it is opened again.
- Phone app 0.2.0: a list of every cat with its face, with search, filter and sorting, and a page per cat with stats, abilities, passives, disorders, mutations, items, injuries and family.
- Phone app 0.1.1: leafing through the cats no longer crashes (a cat was thrown away while the phone's drawing thread was still drawing it).
- When the same note was changed on the phone and on the computer, both texts are kept.
- Cat Details shows a note, tag or favourite changed elsewhere at once, and keeps what is being typed.
- How it works and what protects it: docs/PHONE_SYNC.md.

#### Cats look like they do in the game (2026-12-22)

- Eyebrows sit above the eyes instead of on top of them; bushy eyebrows used to hide the eyes.
- Eyes, eyebrows, mouth and the head's fur pattern are turned slightly to the side, as in the game, and the ears are drawn behind the head.
- Animated faces (angry, scared, wincing and so on) take their eyebrows, direction and closed eyes from the game's own list of faces (data/catgen.gon). Turned ears and smiling mouths are not drawn yet.

### 0.12.0: Path Guide, House Boss tab, boss details (2026-12-21)

#### Team Builder in tabs, and Path Guide (2026-12-21)

- Team Builder now has three tabs: Adventure team, Path Guide and House Boss. The tab you used last opens again.
- New Path Guide tab: the game's map, drawn with the game's own art, one act at a time. Click an area to plan a route to it; only areas your save has unlocked can be chosen, the others are greyed out with a lock. Below the map: the four cats to take on that route with the role each plays, then every other class you have unlocked with the best cats for it, then the bosses and minibosses the route can bring (with portraits, chance and health) and what they do.
- The bosses, minibosses and what they do are read from the game files (map files, boss and miniboss levels, enemy data). What helps against them (Holy against the Undead, Cleanse against poison and stuns, a front line against large tramplers, …) and the weights are estimates (BREEDING_FORMULAS.md §26).
- House Boss moved to its own tab. While a house boss is announced the tab warns like the warning card: its colour, the warning sign, the days left, and a glow that pulses faster as the day comes. The short alert on the other tabs opens it.
- Click a boss or miniboss in Path Guide to read about it: each enemy's health and size, its passives and the statuses it can inflict with the game's own tooltip text, and every ability with what it does (damage and element, statuses, knockback).
- Who you can meet is now checked against the game, the save and the wiki: bosses and minibosses that only appear once unlocked (Queen Hippo after three Alleys; Gambit, Rat King, Bumblefoot and the Infested Pair after one completion of their area; Arthur with the Jester class) are greyed out at 0 % until your save has unlocked them, and the chance is split among the rest. Fights carry the game's own names (Infested Pair, The Abandoned Ones).
- A fight's card now says who the enemy is (the game's own description, and the line the boss says before the fight), what its traits make it weak or immune to, and the wiki's advice on what works against it and what to watch out for, labelled as players' advice with the page and its date. Abilities, passives and statuses show the game's icons where the game data has one, else a plain symbol.

### 0.11.0: Super Retired cats, retirement crowns, kittens stay home (2026-12-20)

#### Retirement in Cat Registry and Cat Details (2026-12-20)

- New Retirement column in Cat Registry, sortable and hideable: No, Retired or Super Retired, with the crown the game puts on the cat. A Super Retired cat's crown burns. Cat Details shows the same status and crown under the cat's name and in Facts.
- The crowns come from the game's own art (swfs/catparts.swf), drawn from the installed game. Which crown goes with which act and chapter is an estimate from the crown pictures and the wiki: brighter metal for a later act, a bigger crown for a later chapter.

#### House Boss leaves Super Retired cats out (2026-12-20)

- Cats that already beat a house boss are Super Retired: they can still breed but cannot defend the house again. The House Boss team no longer suggests them, and the summary and tips say how many there are. They are read from the cat record's house boss kills, checked against the backups from before and after the first fight.

#### Team Builder leaves kittens home (2026-12-20)

- A cat at most 1 day old is still a kitten and cannot go on an adventure, so the suggested adventure teams no longer include it. The summary says how many kittens are too young to go. The rule comes from play (TESTED) and matches Tink, who takes kittens 1 day old.

### 0.10.0: House Boss countdown, teams per boss, abilities in Team Builder (2026-12-20)

#### House Boss: the best team against a chosen boss (2026-12-20)

Added
- Team Builder has a new card under House Boss: pick one of the nine house boss fights (Guillotina 1–3, Pyrophina,
  Zaratana, Pyrophina vs Zaratana, C-800, C-1000, Hitler III) and it suggests the four retired cats that do best against
  that boss, with reserves. On top of stats, abilities and the class mix it weighs what the boss's wiki page says helps
  or hurts: classes (a Butcher against Zaratana), the elements and effects of the cats' abilities (water against
  Pyrophina, poison against Guillotina, fire damage marked down against fire-immune Pyrophina), knockback, and named
  abilities and passives (Eat Rock, Mountain Form, Hard Head, …). Some bosses weigh a stat or a role more. Each cat
  card says what helps and hurts it; a fold-out lists every counter for the boss. Counters DOCUMENTED, points
  ESTIMATED (BREEDING_FORMULAS.md §25). The chosen boss is remembered.
- **The app finds the coming boss by itself.** The save names the next house boss and the days left (`next_house_boss`,
  `house_boss_countdown`). Team Builder opens with a countdown card: the boss, its portrait, the estimated day it
  arrives and tips to prepare (time left, gaps in the suggested team, what to bring and avoid, the wiki's rules). The
  boss card switches to that boss by itself. The Dashboard shows "Next house boss" too.
- The countdown card is a warning: hazard stripes, a warning strip and a glowing frame, amber while more than three days
  are left, red at three days or fewer, and pulsing faster as the day comes.
- The warning sits in a new "House Boss" section, below the adventure teams (now titled "Suggested adventure team").
  The top of Team Builder has a short alert in the same colour with "Go to House Boss", which scrolls there.
- One House Boss team card instead of two: "Who to send against <boss>". It follows the boss your save says is coming
  (marked COMING in its list) and says so; pick another boss, or "Any boss" for the plain strongest team, to compare,
  and "Back to <coming boss>" returns. The boss itself is described in that card only when the warning above does not
  already show it. "Weigh abilities and class mix" now applies to every boss.
- Each boss is shown with its portrait from the game (swfs/portraits.swf in your installation, drawn in memory, never
  saved): small in the boss list and larger beside the summary; the kaiju fight shows both kaijus.
- The game data reader now reads each ability's damage elements, the status effects it applies and whether it knocks
  back.

#### Team Builder weighs abilities when it suggests a class (2026-12-20)

Changed
- A cat's own abilities and passives now count when Team Builder picks its class: each active ability or passive of a
  class adds 1.5 to the cat's score for that class (an upgraded "+" ability counts for its base ability's class), and an
  ability of another class whose effect suits the class's role (a heal for a Cleric, a defence for a Tank, …) adds 0.5.
  A collarless cat that inherited Cleric spells now leans to Cleric rather than Tank. The weights are ESTIMATED
  (BREEDING_FORMULAS.md §23). **Weigh the cats' abilities** turns it off.
- Each member's card shows the ability bonus in its score, an **Abilities fit** note, and an **Other class abilities**
  note when it has abilities of a class it was not given.
- The sex of a cat is shown with the game's own male, female and neutral icons everywhere, the same as in Cat Details
  and the Cat Registry: Team Builder and House Boss cards, Keep or Give Away, Pair Ranking, Class Advisor (best cats,
  pairs and the cat picker), the Breeding Planner's parent cards, the family tree cards and every cat drop-down. They
  were a ♂ / ♀ text symbol before, which some fonts drew oddly. A new `SexIcon` control draws them (with the text
  symbol only when the game's art is not available).
- The Team Builder footnote now says how abilities are weighed.

Fixed
- The game-media test now allows the README's screenshots in `docs/images` (the one approved exception) and still
  fails on any other picture, sound or game file in the sources.

### 0.9.0: House Boss fighters, animated GIFs and a security review (2026-12-19)

#### Animated GIFs in Photo Studio (2026-12-19)

Added
- **Save as GIF…** in Photo Studio: the chosen poses play from the start at the game's speed and loop, with the
  background, caption and names of the photo, in three sizes (cats 200, 320 or 480 px). Each cat plays its own
  animation; the GIF lasts as long as the longest (at most 300 frames), with one fixed layout so a jumping cat moves.
  Written by a small built-in GIF89a encoder (`GifEncoder`: median-cut palette, LZW, looping, transparency), no new
  dependency. Only the user's own picture is written, never the game's files.
- **Preview GIF** check box: the preview plays the animation live, drawn from the game's art on every screen refresh
  like the cat in Cat Details (no GIF is made or decoded). It plays the very frames, layout and timing the GIF is
  written from, at the chosen GIF size, so what you see is what is saved.
- Fixed faint light dots that floated beside some cats (plain on dark backgrounds): a few of the game's fur masks are,
  or carry, a sliver far smaller than a pixel, which the smoothed mask let the fur show through. Mask pieces under one
  square pixel are now left out. Checked on 59 cats in every pose: 1,135 of 13,393 frames had such dots, now none.

#### Photo Studio claws (2026-12-19)

Fixed
- **Showing claws** (and the other claw animations: dash attack, falling claws) drew a green placeholder paw. The
  game names that paw `arm1_claws`/`arm2_claws`; it is now the cat's own paw with its claws out, the claws being the
  paw's `aux` clip in catparts.swf, which stays hidden in every other pose.

#### House Boss fighters (2026-12-19)

Added
- **Team Builder** suggests the four strongest retired cats in the house to send against a House Boss, with the next
  four as reserves. Strength is the sum of the stats each cat fights with now (levelling, injuries, mutations and collar
  included; ESTIMATED). Breeders suggested by Keep or Give Away are flagged, since a lost fight kills every cat in it.
  See BREEDING_FORMULAS.md §24.
- The House Boss team now weighs **abilities and the class mix**: active abilities, upgraded (+) abilities, passives and
  their levels count, disorders count against, and a team covering front line, healer and ranged damage scores more.
  Roles come from the wiki's class descriptions and from what each ability does in the game data (its `type_icon`,
  `heal` and `damage`, now read into the catalogue). Every combination of the most promising cats is tried. The
  weights are ESTIMATED; a check box shows the stats-only pick for comparison.

#### Security review and wiki check (2026-12-19)

Fixed
- **Skill Share+ inheritance** now follows the wiki: the guaranteed passive is the Skill Share+ bearer's own other
  passive (it was taken from the other parent), and a passive from the normal attempt replaces it instead of being kept
  alongside it. Both the analytical engine and the Monte Carlo simulator are corrected; see BREEDING_FORMULAS.md §9.

Security
- Saves are opened with `PRAGMA query_only` and `trusted_schema = OFF`; rows with unexpected types become parser
  messages instead of stopping the load; saves over 512 MB are refused before they are read into memory.
- Game data: zlib data in SWF files, SWF bitmaps and `palette.png` is inflated with a size ceiling (no decompression
  bombs); damaged PNG chunks, sizes and palette indices and SWF tag lengths that would overflow are reported as damaged
  data instead of crashing; GON files nested deeper than 256 levels are refused instead of overflowing the stack;
  archive entries over 1 GB are refused.

Documentation
- Every section of BREEDING_FORMULAS.md now carries a confidence label, and a table records the wiki check of every
  breeding rule. The twin chance is now DOCUMENTED (the wiki states the product rule).

### 0.8.0: Team Builder and Keep or Give Away (2026-12-19)

Added
- **Keep or Give Away** page (Ctrl+G): suggests which living cats to keep for breeding, which to consider and which to
  give away, compared with the rest of the colony, with the reasons for each. For every cat it shows which characters
  would take it (Tink, Baby Jack, Dr. Beanies, Butch, Frank, Tracy) and suggests the one closest to its next reward.
  Cards at the top show what each character wants, whether they take cats now, how many you have sent and the next
  reward. The weighting is the app's own (ESTIMATED); see BREEDING_FORMULAS.md §22.
- **Team Builder** page (Ctrl+T): suggests up to four collarless cats in the house and a class for each, one collar per
  class as on the game's collar screen, with the two next best teams as alternatives. The team with the highest sum of
  class scores is found exactly. Each cat shows its stats for the class, where it ranks for that class, disorders,
  injuries and whether it is one of your best breeders; you can leave those at home. You tick the classes you have
  unlocked (remembered); they are not read from the save. See BREEDING_FORMULAS.md §23.
- The save's `files/npc_progress` (each character's favor progress) and the game's `data/npc_favor_unlocks.gon` are read.

Changed
- Page shortcuts point at the page, not its place in the menu, so a new page no longer moves them.

### 0.7.1: Items keep their own colours (2026-12-18)

Fixed
- Items keep their own colours, as in the game. In 0.7.0 their grey parts took the cat's fur or class colours, on the
  cat and in the item pictures; now an item looks the same on every cat. Item boxes keep the game's grey; only body-part
  boxes take the class colour when Class colours is on.

### 0.7.0: Items on the cats, mutation and item pictures, game icons (2026-12-18)

Added
- An **Items** button in the top bar shows the items each cat wears on its picture in every view: head, face and neck
  items (`HeadItemF/B`, `FaceItemF/B`, `NeckItemF/B` in `swfs/catparts.swf`, at the item's `frame` from
  `data/items`) and the weapon. A neck item sits behind the head. Trinkets are not drawn: the game never draws them on
  a cat. The setting is remembered.
  - Weapon animations place the weapon at the game's `weapon` marker. Other poses have no such marker; there the
    weapon is held in the front paw (`arm2`) with the grip of the first frame of `weaponstabF` (ESTIMATED).
  - Item art has grey palette slots; they are shaded with the cat's own palette, or its class palette when Class
    colours is on (ESTIMATED: the game's own rule for item colours is not known).
- Cat Details shows a picture of every mutated or defective body part and of every equipped item, in the game's item
  box (`ui.swf` `ItemBG`). Parts are drawn in the cat's colours. With Class colours on, the box is tinted with the
  class colour (this app's choice), otherwise it keeps the game's grey. Items show their rarity, and "no use limit"
  instead of "uses left -1".
- Breeding Planner shows both parents' parts as pictures in the body-part table, and stat icons in the stat table.
- The game's font icons (`ui.swf` `FontIcon_*`) for the seven stats in the registry headers, Cat Details and the
  Breeding Planner, and for class, level, HP, retired, mutations, kittens, lovers and rivals in Cat Details.

### 0.6.2: Strongest pros and cons for every pair (2026-12-18)

Added
- Class Advisor: every pair, best and worst, shows its three strongest pros and its three strongest cons side by side,
  so you see at a glance what you trade off when you pick it. The reasons panel lists the outcome, then the pros and
  the cons, strongest first. How strong a reason is, is this app's own weighting (ESTIMATED): a stat by its share of
  the class weights, a gamble or a risk by how likely it goes wrong, Stimulation, disorders and inbreeding by their
  effect. It is documented in `PairReasons`.

### 0.6.1: Drop-down lists take every click (2026-12-18)

Fixed
- Drop-down lists sometimes ignored a click on a row. The theme draws a row without a background, so only its text and
  icon took the click; a click beside them did nothing. Every row now takes a click across its whole width. In the
  Class Advisor class list, the larger collar picture also opened at the mouse over the rows below and caught their
  clicks; no tooltip opens while a drop-down list is open (`DropDownFixes`).

### 0.6.0: Class Advisor reasons, cat thumbnails, dead cats (2026-12-18)

Added
- Dead cats get the game's tombstone (`swfs/interactive_objects.swf` Tombstone) next to their name in the registry,
  Cat Details, Life Cycle, the family tree and the drop-down lists. Their full pictures (Cat Details, Life Cycle,
  Breeding Planner) lie in the game's "play dead" pose (`deadF`, last frame), and their small pictures have closed
  eyes. Both are drawn in memory from your installation.
- Small pictures of the cats in every drop-down list of cats: Breeding Planner parents, Family Tree focus and
  compare, Photo Studio, the registry's relative filter and Class Advisor. Pictures are drawn in memory from the game's
  art and only for the rows shown (`CatThumbnail`, `CatComboBox`).
- Class Advisor: **Which class suits a cat?** Pick a collarless cat in the house to see every class ranked by how well
  its stats fit, with the game-data weights of each class. Each class shows how the cat compares with your living cats
  that already have that class, and which stats count. Advanced classes are marked, since they must be unlocked in the
  game first. Double-click a class to show its best cats and pairs.
- Class Advisor explains every pair. A new tab lists the worst pairs, worst first, next to the best ones. Each pair
  gets a short "what makes it good" or "what holds it back" column, and the selected pair shows a list of reasons marked
  good, depends on luck, or bad:
  - the chance of a suitable kitten;
  - each weighted stat: both parents high, both low, or only one high, with the chance of the higher value;
  - the Stimulation and how often it gives the higher stat;
  - the disorder risk and where it comes from;
  - the inbreeding category.
  A stat counts as "high" when it reaches the kitten score you entered. That rule is the app's own reading of the
  numbers, not a game rule (`PairReasons`).

Changed
- Performance test: the budget for the relationship analysis is 10 s instead of 2 s. On a busy machine it sometimes
  took 2 s, which made the test fail now and then (also on GitHub).
Changed
- Class Advisor: the best three cats for a class are chosen only from collarless cats in the house, the only cats
  that can be given a class. Cats that already have a class, are on an adventure or are retired are left out there,
  and the "Include cats on an adventure" option is gone. All living cats are still possible parents in the pair search
  (for example a retired cat with a stray); retired cats are marked "(retired)". The default kitten threshold comes
  from the new top 3.

### 0.5.0: Phase 7 continued: performance, reliability, polish (2026-12-18)

Security
- `catmanager-diag gpak <filter> <folder>` no longer writes outside the output folder. Entry names come from the
  archive file, and a name with `..`, a drive, a rooted or UNC path, `:` or a device name could escape the folder
  ("zip slip"). Such entries are now refused and reported, and the command exits with code 2 (`ArchivePaths`).
- The working copy of a save now checks the SQLite `-wal` file the same way as the database: whether it exists, its
  length and its write time before and after the copy, and that all its bytes were read. A rollback journal that
  appears during the copy is also caught. Before, a WAL written while it was copied could pair the database with half
  a transaction. Such a copy is now rejected and retried.

Added
- Large-colony performance tests (3,000 cats, deep looped pedigree) with time budgets; results in docs/QUALITY.md.
- Background-task and fatal errors are logged; a failure at start-up is written to `crash.log` and shown instead of
  the app vanishing.
- A damaged notes database no longer blocks the save: cats are shown without notes, with a warning banner.
- Settings: the version, **Open data folder** and **Open log folder** buttons, and the full list of keyboard shortcuts.

Changed
- The dashboard groups repeated parser messages ("cat 61, 62, 63 … and 2,995 more"); one line per message made it
  slow on large or damaged saves.
- A wider range of parser errors is reported as *Could not load the save* instead of an error dialog.

Verified
- 240 damaged copies of a real save: no crash in parsing, analysis, ranking or drawing (docs/QUALITY.md).
- The SQLite native library in use (SQLitePCLRaw 2.1.14) has no known vulnerability (`dotnet list package --vulnerable`).

### 0.4.0: Life Cycle, class colours, app icon and installer (2026-12-18)

Added
- **Life Cycle** page (Ctrl+L, and a button in Cat Details): a cat's life from birth or its arrival as a stray,
  through its litters (dated by the kittens' birthdays, with the partner and kittens), class, expeditions and
  injuries, to today or its end (death day and cause, or who it was given to). Facts the save keeps without a date are
  marked undated; nothing is dated by guess. Below it, the colony's lifelines: one bar per cat from birthday to its
  last day, litters as dots, and a dotted stub where the save does not date the end. `Lifecycle`, `LifelinesChart`.
- **Class colours** button in the top bar: cats drawn in their class's palette row (classes.gon graphics.palette)
  instead of their own; saved in the settings. A class with several palettes (the Jester) gets one chosen by the cat's
  id (ESTIMATED: the game's own pick is not in its data).
- A random cat from the colony in the top-left corner, blinking; click it for another.
- An original app icon in the style of the game's cats (drawn by `tools/IconGen`; no game art).

Phase 7
- Self-contained single-file exe and an Inno Setup installer (per-user, no administrator rights, Start menu entry,
  optional desktop shortcut). Neither needs .NET installed. Checked locally: the published exe starts, loads a save and
  uses only its built-in runtime.
- GitHub Actions workflow: builds and tests every push in Release; a version tag publishes the installer and the exe as
  a GitHub release. See docs/RELEASING.md.
- Version 0.4.0.

### Hover previews, class collars and the game's sex icons (2026-12-17)

Added
- Hovering an ability, passive, disorder, status, collar or sex icon shows it enlarged at the mouse with its name and
  description (`GameIcon`, `IconRef.Title`/`Description`).
- Class collars from the game (swfs/ui.swf ClassCollar) by the class name in the registry, the cat details, the
  Breeding Planner and the Class Advisor; the colour swatch remains for a class without a collar.
- The game's own sex icons (ui.swf FontIcon_male, FontIcon_female, FontIcon_neutral) in the registry and the cat
  details, larger and clearer than the text symbol, which stays as the fallback without the game.

### Class colours, icon frames and rolling cats (2026-12-17)

Added
- Class colours from the game: each class's palette row (classes.gon graphics.palette, textures/palette.png entry
  1), the colour of its collar; the Jester, whose palette lists every class, is a gradient. Shown as a collar-coloured
  swatch by the class in the registry, the cat details, the Breeding Planner and the Class Advisor (`ClassInfo.Colors`,
  `ClassSwatch`). DOCUMENTED by the game data; the swatch itself is the app's.
- The game's frames around icons: abilities in the ability card shell, passives in the passive frame and disorders in
  the dark cloud frame (swfs/ui.swf AbilityChooser shells), with the icon where the game puts it. Class abilities and
  passives have their frame tinted in the class colour (how the game tints its shells is not in its data: ESTIMATED).
  `GameIconLibrary.DrawFramed`, `IconFrame`.
- Cats in the house now sometimes roll onto their back, paws up, purring: the house rig's "playfulRoll"
  (swfs/2d_catanis.swf FlatCat), drawn with the cat's own parts and fitted to the combat rig's size
  (`CatArtComposer.AddHouseRig`, labels "house:…"). The fit between the two rigs is ESTIMATED.

### Radio, Photo Studio and livelier cats (2026-12-17)

Added
- Radio bar at the bottom of the window: the game's radio songs (audio/music/radio.gon, radio/songs/*.ogg) with song
  list, previous/next, random song, repeat, shuffle, volume, play and pause (Ctrl+Space). A song's compressed bytes are
  read into memory and decoded while playing (`RadioLibrary`, NVorbis); the music is never written to disk and cannot
  be exported. Songs the game unlocks later are hidden unless "Include later songs" is ticked. Setting "Show the radio
  bar".
- Photo Studio page (Ctrl+P, and "Portrait" in the cat details): a portrait of one cat, or a group photo of up to 8
  cats that have been on an expedition (out now, retired after one, or fallen in battle; the save keeps no earlier
  parties). Each cat poses in one of 26 of the game's animations, at a chosen moment, with a face (normal, eyes closed,
  meowing, yawning) and facing. Backgrounds, caption and names; saved as PNG (512, 1024 or 2048 px cats) or copied.
  `PhotoPoses`, `Expeditions`, `CatPhotoService`.
- A sleeping cat floats z's, as in the game: the z's of the game's house cat (2d_catanis.swf, FlatCat at
  "sleepingIdle"), drawn in the game's own embedded font, with their rise, growth, tilt and fade read frame by frame
  and placed relative to the cat's head. Shown on the animated cats while they sleep and in sleeping photos.
  `SleepZs`; the SWF reader now reads text fields (DefineEditText) and embedded fonts (DefineFont2/3).
- The cat in the details view is larger (360 px). The Breeding Planner's parent cards show the cats, animated.
- New dependency: NVorbis 0.10.5 (MIT).

### Game media stays in memory (2026-12-17)

Changed
- `GameMediaPolicy`: only text game data (GON, CSV, TXT, JSON) may be written out. `catmanager-diag gpak <filter> <outDir>`
  no longer writes sounds, pictures or SWF art; it lists them as "not written".
- `.gitignore` excludes audio, image, SWF and gpak files; a test fails if any appear in the project sources.

### Scratching sounds and Mewgenics humour (2026-12-17)

Added
- The game's own animation sounds, on the frames the game uses: scratching an ear, kneading, falling asleep, waking up,
  being petted (`GameSoundBank`, audio/combat_sfx.gon). Setting "Sound effects of the animations".
- Mewgenics humour, setting "Show humour": cats say their class's lines from the game in the cat details, Tink gives
  breeding tips in the Breeding Planner, NPC tips and colony jokes on the dashboard, funny loading lines
  (`ColonyHumor`, `IGameCatalog.CatQuotes`/`Tips`, `GameTextTable.GetDialogue`).
- `GonParser.Parse(text, lenient)` for the game's loosely written sound file.

### Game icons for abilities, passives, disorders and injuries (2026-12-17)

Added
- Ability, passive, disorder and injury icons drawn from the game's own art (swfs/ability_icons.swf, swfs/ui.swf) in the
  cat details and the Breeding Planner (parent cards and inheritance tables).
- `GameIconLibrary`, `CatArtComposer.DrawSymbol`, `AbilityInfo.Icon`, `PassiveInfo.IconFor`; WPF `GameIconService`,
  `GameIcon`. Sources and confidence in docs/GAME_MEDIA.md. No wiki images: the app stays offline.

### Living cats: voices and animations (2026-12-17)

Added
- The cat details picture is alive: the game's own house animations (swfs/catanis.swf) drawn with the cat's own parts,
  the class idle where the class has one, random activities (knead, clean, scratch ear, tail wag, sleep), blinking,
  and meows and purrs with the cat's own voice set and pitch from the save; the mouth opens while it meows. Click the
  cat to pet it. Dead cats keep their still picture.
- Faces in the registry, family tree and Class Advisor blink.
- `CatManager.GameData/Audio`: `CatVoiceLibrary`, `WavReader`, `Resampler`. `CatArtComposer.Pose`/`Animation`,
  `CatFace`, `CatBehaviour`. `SwfDocument.FrameRate`, `FrameLabels`, and the frame each placement started.
- `ClassInfo.IdleAnimation` from the class files. WPF: `CatVoiceService` (NAudio), `AnimatedCat`, `CatPortrait`.
- Settings → Living cats: animation on/off, sound on/off, volume.
- `catmanager-diag swf <entry> [filter]`.
- docs/GAME_MEDIA.md with sources and confidence. Timings and the pitch meaning are ESTIMATED.
- New dependency: NAudio.Core and NAudio.WinMM 2.2.1 (MIT).

### Phase 6 – Analytics, rooms and the remaining breeding gaps (2026-12-17)

Added
- `CatManager.Analytics` project:
  - `ColonyStatistics`: overview, genetics, diversity (effective founders, gene diversity, unknown ancestry) and history, with a generation/status/sex/class filter. Data the save does not hold is listed as unavailable.
  - `CatEvaluator` and `RoleProfile`: role scores for Tank, Fighter, Hunter / Archer, Cleric / Healer, Mage and Thief. The weights are editable and every score is explained.
  - `PairRanker`: ranks all eligible pairs by weighted objectives (expected stats or total, role fit, a mutation, passive or ability, many mutations, low inbreeding, disorder risk, birth defects). It runs in parallel, can be cancelled and explains each score.
- `CatManager.Breeding/Rooms`:
  - `RoomCalculator`: room Appeal, Comfort (with crowding), Stimulation, Health and Evolution from the furniture in the user's game data. Unknown furniture and breeding suppression are flagged.
  - `StimulationEvidence`: tests the Stimulation rule on kittens born between two saves.
- The inbreeding roll now draws a named disorder from the game's `birth_defects` pool. A rerolled part is an ordinary part. The new distribution of mutated part groups shows the cap of 10.
- WPF:
  - **Colony Statistics** page with an Overview, Genetics, History and Role evaluation tab. It has charts (column, bar, line, donut) with hover values, a filter row, and role weights.
  - **Pair Ranking** page with presets, weights, specific-trait objectives, room or manual Stimulation, progress and cancel, and an explanation for each pair. "Open in Breeding Planner" opens the chosen pair in the planner.
  - The Breeding Planner picks the parents' shared room and fills in its Stimulation; it can still be entered by hand. It shows the furniture behind the value, disorders from the pool and the number of mutated part groups.
  - New `ChartView` control.
- `catmanager-diag rooms <save>`, `stimcheck <saves or folders>` and `gpak <filter> [outDir]` (for local study; extracted files stay outside the repository).
- `docs/BREEDING_FORMULAS.md` §15–§20. 31 new tests; 181 in total.
- **Class Advisor** page (Ctrl+7; Genetic Analysis, Colony Statistics and Settings move to Ctrl+8, Ctrl+9 and Ctrl+0): pick a class to see the three living cats that fit it best (with portraits and an explanation) and the ten pairs most likely to have a suitable kitten, with an exact chance per pair. Class weights come from the game's class data and can be changed. `ClassAdvisor` and `ClassProfile` in Analytics, `IGameCatalog.Classes`, §21. 9 more tests; 190 in total.

Verified
- Room values on the supplied save: Floor 1 large room Stimulation 4, Attic Stimulation 2, matching the furniture in each room.
- Mutated-group counts and pool disorders agree with Monte Carlo.
- The pages were checked in the running app with screenshots: statistics tabs, role table, ranking of 31 pairs in 0.1 s, and opening a pair in the planner with the room chosen automatically.

Known limitations
- The Stimulation rule could only be checked on 5 kittens, all born at Stimulation 1. The result is consistent with the rule but uninformative, so its status stays DOCUMENTED (see §17).
- Rare furniture values cannot be recognised in the save, so room values are a lower bound when a piece may be rare.
- Several details remain ESTIMATED: the uniform pool draw, the reroll kind, and the independent combination of groups for "keep a mutation".
- Role and objective weights are subjective starting points. Scores compare cats or pairs with each other and are not game values.

### Phase 5 – Breeding engine (2026-12-16)

Added
- `CatManager.Breeding/Inheritance`: `BreedingRules` (every rule as a sourced formula), `ParentGenetics` (what a parent passes on, read from the save and the game data), `InheritanceCalculator` (exact chances for base stats and their total, each active, passive and disorder, the inbreeding disorder, each body part after contest, symmetry, reroll and inbreeding defect, twins) and `KittenSimulator` (parallel, seeded, cancellable Monte Carlo of whole kittens with the same rules).
- WPF Breeding Planner page: two parents side by side (class, inbreeding, pedigree, actives, passives, disorders, mutations), room Stimulation input (nothing is calculated until it is entered), target stat value, facts with confidence labels, tables for stats, actives, passives, disorders and body parts, Monte Carlo with 10 000, 100 000 or 1 000 000 kittens and a Simulated column next to every calculated chance, sources and limits. Warning for same-sex pairs. "Plan a kitten of these two" from the Family Tree comparison.
- `catmanager-diag breed <save> <A> <B> <stimulation> [samples]` and `breedcheck <save>`.
- `docs/BREEDING_FORMULAS.md` §7–§14. 26 new tests; 150 in total.

Verified
- Analytical and simulated chances agree within noise (test with 400 000 kittens; 1 000 000 kittens on the supplied save: largest difference 0.09 percentage points).
- All 168 base stats of the 24 kittens with both parents on record equal one parent's value (TESTED).
- The planner checked by screenshots for Krimbalina × Seger and Clark × Minhal (ability chances recomputed by hand).

Known limitations
- The rules come from the community wiki (game 1.1.21039), labelled DOCUMENTED, not from the game code; several details are ESTIMATED (see BREEDING_FORMULAS.md).
- Stimulation had to be entered by hand, and the disorder pool, the reroll kind and the mutation cap were not modelled (all addressed in Phase 6).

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
