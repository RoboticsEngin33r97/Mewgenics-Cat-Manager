# Living cats: voices and animations

How the Cat Manager makes the cats move and speak. Everything is read at run time from the user's own
`resources.gpak`; no sound, art or animation from the game is in this repository.

Confidence labels as in `BREEDING_FORMULAS.md`.

## Voices — `audio/voices/`

| What | Source | Confidence |
|---|---|---|
| A cat's voice set is the save's `voice` string; the files are `audio/voices/<voice>.gon` | Save record + gpak | VERIFIED (every cat in our save has a matching file) |
| A voice file has `SoundEffectGroups` (Angry, Death, Happy, Hiss, Hit, Normal, Purr, Sad, Sing); each lists `files [...]` in the folder `Folder` | Voice GON files | VERIFIED |
| Playing a group picks one of its files at random | `audio/house_sfx.gon` comment ("chooses 1 file from here at random") | DOCUMENTED (game data comment) |
| Group keys `pitch`, `pitch_range`, `volume`, `volume_range` | `house_sfx.gon` comments | DOCUMENTED; the voice groups of our install set none of them, so they are 1 |
| WAV files are 16-bit PCM, 44.1 kHz mono | File headers | VERIFIED for the files checked; the reader also takes 8/24/32-bit PCM and float |
| The save's `pitch` is applied as a playback-rate factor (pitch 2 = an octave up, half as long) | Usual engine meaning of "pitch"; catgen.gon `voice_pitch_range_low/high .5` | ESTIMATED — the game code that applies it has not been read |
| `#include`/`#define` macro lines (`voice_template.gon`) are skipped; they hold `limit_amount`, `delay_range` and the channel volume | Voice GON files | ESTIMATED that skipping them changes nothing audible in the house |

## Animations — `swfs/catanis.swf`

| What | Source | Confidence |
|---|---|---|
| The clip `CatTest` holds every cat animation; frame labels name them (idleF, kneadF, cleanF, scratchearF, tailwagF, sleepStartF/LoopF/EndF, toidleF, chuckleF, class idles such as TankIdleF, …) | SWF frame labels (`catmanager-diag swf swfs/catanis.swf`) | VERIFIED |
| Each label shows one clip whose children are the named slots `tail`, `leg1`, `leg2`, `arm1`, `arm2`, `body`, `head`, the same slots as the family-tree rig, so the cat's own parts are drawn in them | Display lists | VERIFIED |
| A nested clip plays its own timeline from the frame it was placed; the animation clip is advanced by elapsed time at the SWF frame rate (60 fps) | SWF semantics | VERIFIED (SWF format) |
| Head names such as `head_eyes_closed` select a face (catgen.gon `faces`): closed eyes use `CatEyeClosed`, an open mouth `CatMouthOpen` from catparts.swf | SWF names + catgen.gon | DOCUMENTED (names match; the game's exact face mapping is not read) |
| A class swaps its idle: `graphics.alt_animations [idle, TankIdle]` in `data/classes/*.gon` → label `TankIdleF` | Class GON files | DOCUMENTED |
| Editor markers in the clips (`*MARKER*`, `*PLACEHOLDER*`, `PointMarker`) are not drawn | Symbol names | ESTIMATED |

### Being petted, and event results

| What | Source | Confidence |
|---|---|---|
| `swfs/catanis2.swf` clip `_Append_CatTest` continues `CatTest` with the same slots and coordinates | Symbol name, display lists | VERIFIED |
| `beingPetF` is the cat being petted: 199 frames, the same 66-frame stroke three times and one more frame, with the faces `petted` and `petted2` | Label, `beingPet` in the game's program, catgen.gon | VERIFIED (data); when the game stops it is not read |
| The cat of the event screen is `events_fla.Symbol7_253` in `swfs/events.swf`; `resultGood` (from its label `loop`, frame 39) sits and smiles among stars; `resultVeryGood` is a somersault, then (`loop`, frame 126) a bob that repeats every 24 frames | Labels, display lists | VERIFIED |
| The Photo Studio offers both loops as poses, for GIFs above all: `resultGood` with its stars, `resultVeryGood` as one bob without the splash of light under the cat; size and place are fitted to the idle cat | Compared with a recording of the game | Fit ESTIMATED |

events.swf is over 100 MB, so only these two clips are kept in memory, and the file is not copied to the phone.

## Faces — `data/catgen.gon` `faces`

| What | Source | Confidence |
|---|---|---|
| Each named face sets `eyebrow_up`, `eyebrow_rotation`, `face_offset`, `mouth` and `eyes`; a value left out is that of `default` (15 up, no turn, offset [10 0]) | catgen.gon | VERIFIED (data); the fallback to `default` is ESTIMATED |
| Eyebrows sit `eyebrow_up` pixels (20 twips each) above the eye, and eyes, eyebrows, mouth and the head's fur texture move by `face_offset` | Compared with an in-game picture of one cat (Irma, default face) | TESTED for `default`; ESTIMATED for the other faces |
| The ears are drawn behind the head | The same picture; the order of the part names in the game's program (`CatEar`, `HeadItemB`, `FaceItemB`) | TESTED (one cat) |
| A face item moves with the face; a positive `eyebrow_rotation` lowers the end at the nose; a pair is left, right | Names of the faces (`angry`, `worried`) | ESTIMATED |
| The right eye uses `CatEye_Right` / `CatEyeClosed_Right`, which differ from the left for eye 750 only | catparts.swf | VERIFIED (data) |
| `mouth smile` is drawn with `CatMouthSmile` | catparts.swf | DOCUMENTED (the names match) |
| `ear_rotation` turns each ear about its marker; negative lets the tips droop outwards | Names of the faces (`ears_down`, `sad` negative; `ears_up`, `shock` positive) | ESTIMATED |
| A `headblend_<face>` beside the head is not drawn: its opacity is how far the head's face has changed into that one | catanis.swf and catanis2.swf names; the names in the game's program | ESTIMATED |

## Behaviour — `CatBehaviour`

When the game plays an idle activity, how often a cat meows and which sound goes with which activity is decided by the
game code, not its data. These are therefore **ESTIMATED** and labelled as such in Settings:

- Idle for 7–16 s, then a random activity: knead (purrs), clean, scratch ear, tail wag, or sleep
  (start → 2–4 loops, purring each loop → wake → back to idle).
- A meow every 6–18 s while idle: Normal, or Happy 30 % of the time; the mouth is open for the length of the sound.
- A blink every 2.5–6 s for 0.12 s. Faces in lists, cards and the family tree blink too (no sound there).
- Holding the left mouse button (a finger on the phone) on the cat: the game's petting animation, purring, until it is let
  go; the stroke is then finished. It interrupts what the cat was doing. The animation is the game's; the purring and the
  end of the stroke are ESTIMATED.
- Dead cats keep their still picture and make no sound.

Sound and animation can be switched off, and the volume set, in Settings → Living cats.

## Tests

`CatLifeTests`: voice GON parsing, WAV decoding, pitch resampling, idle/activity/meow/purr/blink timing, the
placed-at frame of nested clips, and (with the game installed) that real cats can be posed in every animation used and
that every Normal/Happy/Purr file of their voices decodes.

## Icons — abilities, passives, disorders and injuries

Drawn from the game's own art at run time (`GameIconLibrary`, `GameIconService`, `GameIcon` control). Shown in the cat
details (abilities, passives, disorders, injuries) and the Breeding Planner (parent cards and the inheritance tables).

| What | Source | Confidence |
|---|---|---|
| `swfs/ability_icons.swf` clip `AbilityIcon`: one frame per ability, frame label = icon name | SWF frame labels | VERIFIED |
| Same file, clip `PassiveIcon`: passives and disorders (labels such as Rabies, Scatological) | SWF frame labels | VERIFIED |
| An ability's icon is `meta.ability_icon`, else that of the ability it is a `variant_of`, else its id | `data/abilities/*.gon` | DOCUMENTED (data) |
| A passive or disorder level can name its own `icon` (DejaVu2); otherwise the id | `data/passives/*.gon` | DOCUMENTED (data) |
| Upgraded ids without an icon of their own (Marked2) use the base id's icon | Naming pattern | ESTIMATED |
| Status icons: `swfs/ui.swf` clip `StatusIcon`; `data/keyword_tooltips.gon` `icon_frame` names the frame, counted from 1 | Checked against the art (Leech → teeth, Flying → wings, RandomInjury → bone) | VERIFIED |
| Injuries show the game's `RandomInjury` icon, the cursed injury the `Cursed` icon | keyword_tooltips.gon | ESTIMATED (the game's own choice for injuries on a cat is in its code) |
| Plain movement (`DefaultMove`) has no icon | No frame of that name | VERIFIED |

Every ability, passive and disorder in our test save resolves to a game icon (test
`Every_ability_passive_and_disorder_of_the_real_save_has_a_game_icon`).

Icons from the community wiki are **not** used: the app makes no network calls and bundles no game art (CLAUDE.md §2, §15).
Every icon the save needs comes from the game itself.

## Animation sound effects (scratching, kneading, …)

`audio/combat_sfx.gon` ties sounds to animation frames with groups named `Ani_<Rig>_<animation>_Frame<n>` (frames
counted from 1; the catanis.swf label's facing letter F/B is dropped). `GameSoundBank` reads them; `CatBehaviour`
requests each cue once when the animation passes its frame, and `CatVoiceService.PlayEffectAsync` plays one random file
of the group (and of its `extra_events`) at the group's pitch and volume range.

| What | Source | Confidence |
|---|---|---|
| Scratching an ear: `cat_scratchear_01–03` on frames 19, 35, 46, plus a short foley on frame 2 | combat_sfx.gon | VERIFIED (data) |
| Kneading (`cat_knead_*`, pitch 0.9–1.1), falling asleep, waking up, chuckle (petting) | combat_sfx.gon | VERIFIED (data) |
| Cleaning is silent: the game has commented its `cat_clean.wav` group out (`/* … */`) | combat_sfx.gon | VERIFIED (data) |
| `pitch range [..]` (a typo in a few game groups) is read as `pitch_range`; values without a key are skipped | Reading of the file | ESTIMATED |

Switch: Settings → Living cats → "Sound effects of the animations" (needs cat sounds on).

## Mewgenics humour

Switch: Settings → Mewgenics humour → "Show humour". Nothing humorous changes a number.

| Where | What | Source |
|---|---|---|
| Cat details | The cat says a line of its class (click for another); dead or departed cats get an app joke | Game: `data/catquotes.gon` + text table; app for gone cats |
| Breeding Planner | Tink's breeding tip (her inbreeding tip when the kitten would be ≥ 10 % inbred) and an app quip on the inbreeding | Game: `NPC_TINK_TINK_TIPS_*`; app for the quip |
| Dashboard | A random house-NPC tip ("Another tip") and an app joke made from the colony's numbers | Game: `NPC_*_TIPS_*`; app |
| Status bar | A funny line while a save loads | App |

Icons inside NPC lines (`[img:comfort]`) are written as `[Comfort]`; mood tags (`[m:happy]`) are dropped. The app's own
jokes are labelled "Cat Manager", never attributed to a game character.

## Where the media lives

Sounds, pictures, icons and animations are read from the user's `resources.gpak` **into memory only**:

- Sounds are decoded from the gpak bytes, resampled and mixed in memory (`WavReader`, `Resampler`, `CatVoiceService`).
- Art is turned into in-memory drawings (`CatArtComposer`, `PortraitService`, `GameIconService`).

On the computer, none of them is written to disk, cached as a file or exported. The only exception is the diagnostic tool's `gpak`
command, which may write plain text game data (GON, CSV, TXT, JSON) and nothing else (`GameMediaPolicy`). The repository
contains no game media. `.gitignore` blocks such files, and the test `The_project_sources_contain_no_game_media` enforces
it.

## Radio

`audio/music/radio.gon` lists the radio's songs: `all` holds the starting songs (names commented out there are the ones
unlocked later), `locked` holds the rest, each with the area that unlocks it as a comment. The files are
`audio/music/radio/songs/<id>.ogg` (Ogg Vorbis). `RadioLibrary` reads a song's compressed bytes from resources.gpak into
memory, and NVorbis decodes them while the song plays. The decoded music is never kept whole, written to disk or
exported. Song titles are the ids written as titles, because the game's text table has no names for them.

The app does not read which songs the save has unlocked. Later songs are hidden by default because their titles may
give away later areas.

## Photo Studio

The photos use the cat animations of catanis.swf, frozen at one frame, drawn with each cat's own parts and palette.
"Class stance" is the class's idle animation (`graphics.alt_animations`). A saved photo is the user's own picture. It is
a PNG of the composed scene, not a game file.

Which cats "have been on an expedition" is read from the flags: OnAdventure, Retired (cannot be sent again after
coming back) and DiedInBattle. These are DOCUMENTED by mewgenics_analysis and MewTree. The save keeps only the current
team and its name (`adventure_state`); earlier teams are read from the game's own backups of the save, as far back as the
game keeps them (SAVE_FORMAT.md §6). The app keeps each team it sees (name, cats, day) in its own database. Choosing a team writes its name as the caption.

## Sleeping z's

The game does not draw the z's as a particle effect. Its house cat (`swfs/2d_catanis.swf`, `FlatCat` at
`sleepingIdle`) places a text field containing "z" (font EdmundMcMillen_INTLv4, 25 px, black) three times, about
40 frames apart, on a 120-frame loop at 60 fps. Each z rises up and to the right of the head, grows from about 1.7 to 2.5
times its size, tilts a little and fades in and out. `SleepZs` reads these placements relative to the head, and the
glyph's outline from the embedded font. It draws them over a catanis.swf cat whose animation is a sleep (sleepLoopF,
sleepF), scaled by the ratio of the two rigs' head sizes. Where the z's sit relative to a catanis head is an
ESTIMATED mapping, because the two rigs are different drawings. The motion and the glyph are the game's own.

## Class colours and icon frames

Each class names one or more rows of `textures/palette.png` in `classes.gon` (`graphics.palette`; the Jester lists
every class). Entry 1 of the row is the main colour, the same one the class's collar shows (ui.swf `ClassCollar`).
Colorless has no palette and no colour. The frames around icons are the shells of the level-up chooser
(`AbilityChooser` in ui.swf): the ability card (`ABILITYICONSHELL`), and the passive shell, whose second frame is the
dark cloud used for disorders. Parts the game fills in at run time (damage, mana, type, elements, the class marker, the
placeholder icon) are left out. The class tint of a frame is the app's estimate.

## House rig

In the house, the game draws cats with a second rig, `FlatCat` in `swfs/2d_catanis.swf`. It uses the same part slots
(head, body, tail, legs, arms) as the combat rig `CatTest` in catanis.swf. The app plays some of its animations (rolling
onto the back: `playfulRoll`) with the cat's own parts. It scales and moves the rig so that the idle body matches the
combat rig's idle body. That fit is ESTIMATED.

## Class collars and sex icons

Collars are the frames of `ClassCollar` in ui.swf, labelled by class id. The sex icons are the symbols
`FontIcon_male`, `FontIcon_female` and `FontIcon_neutral` in ui.swf, drawn as they are. Both are read from the
installation when shown and kept only in memory.

## Class colours for cats

With **Class colours** on, a cat is drawn with the palette row its class names in `classes.gon` (`graphics.palette`)
instead of its own fur palette (`PaletteIndex`); both index the rows of `textures/palette.png`. For a class that lists
several palettes (the Jester) the app picks one by the cat's id, so the cat keeps its colour (ESTIMATED). The app icon
is not game art: it is drawn by `tools/IconGen`.

## Path Guide map

The Path Guide map uses the game's own map art from `swfs/map.swf`, drawn from the user's installation and kept only in
memory: each area's picture is the first sprite in its exit node `MapNodeExit_<Area>` (the symbol a chapter's exit names
in `override_art`); the area titles are the frames of `map_fla.WorldName_370`, labelled by chapter (`alley` … `theinfinite`),
of which only the title sprite is drawn; the start area, the lock and the boss marker are `MapNode_Home`,
`MapNode_Locked` and `MapNode_Boss`. The layout of the areas (columns by chapter, one row per branch) and the paper
background are the app's own; the game's `WorldMap` symbol is a placeholder layout and is not used. The fights show the
enemies' portraits from `swfs/portraits.swf` (`<Enemy>Portrait`), as the House Boss cards do. In a fight's detail card the
enemy's abilities, passives and statuses carry the game's ability, passive and status icons where the game data names one
(BREEDING_FORMULAS.md §26, Icons); the others get a plain text symbol, not game art.

## On the phone

The phone app (approved exception, CLAUDE.md §15) keeps the files it needs in one encrypted file. See `PHONE_SYNC.md`.
