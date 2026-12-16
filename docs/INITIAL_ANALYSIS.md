# Mewgenics Cat Manager – Initial analys (Fas 1)

Datum: 2026-12-16
Status: **Utkast för godkännande.** Ingen implementation har påbörjats.

Analyserade källor:

| Källa | Version / commit | Licens | Användning |
|---|---|---|---|
| [TotSamiyMorzh/mewgenics-mewtree](https://github.com/TotSamiyMorzh/mewgenics-mewtree) | `cf95412` (v1.0.0, 2026-10-08), testad mot spel v1.1 | MIT | Primär grund – får porteras med attribution |
| [p0lymeric/mewgenics_analysis](https://github.com/p0lymeric/mewgenics_analysis) | HEAD (läst via webben) | MIT | Fältlayout för cat-posten (ImHex-mönster härledda från dekompilering), COI-verifiering |
| [accessiblefish/mewgenics-save-editor](https://github.com/accessiblefish/mewgenics-save-editor) | `a3fc14f` | **AGPL-3.0** | Endast som faktareferens – ingen kod får kopieras |
| [mewgenics.wiki.gg/wiki/Breeding](https://mewgenics.wiki.gg/wiki/Breeding) (+ Stats, Mutations, Disorder Pools) | Delvis datamined från v1.0.20763 – v1.1.21039 | CC (wiki) | Formelkälla, nivå DOCUMENTED |
| EXchive, CatScan | – | Stängd källkod (webbtjänster) | Endast funktionsinspiration, inte analyserade på kodnivå |

Lokal miljö: riktiga sparfiler finns i `%APPDATA%\Glaiel Games\Mewgenics\<SteamID>\saves\` (`steamcampaign01.sav`, `test00.sav`, `backups\`). .NET SDK 11.0.100 och WindowsDesktop runtime 10.0.15 är installerade, så `net10.0-windows` kan byggas och köras.

Klonade referensrepon ligger i `reference/` (ska inte versionshanteras i projektet).

---

## 1. Teknisk översikt av MewTree

MewTree är ett litet Python 3.10-program (~2 500 rader, inga tredjepartsberoenden) som läser en *kopia* av sparfilen och genererar **en enda fristående HTML-sida** (`mewtree.html`) med all data inbäddad som JSON. All interaktiv logik (släktträd, layout, inavel, parjämförelse, statistik) körs i JavaScript i webbläsaren.

```
src/
  locate.py      (159 r)  Hitta Steam, bibliotek, sparfiler, resources.gpak (Win/Linux/Proton/macOS)
  mewsave.py     (132 r)  SQLite-läsning, LZ4-dekompression, cat-postparser, pedigree, house_state
  build_tree.py  (544 r)  CLI, gpak-läsare, GON-parser, speltexter (csv), bygger JSON → HTML, --watch
  catface.py     (673 r)  SWF-parser; komponerar kattens ansikte/kropp som SVG ur catparts.swf + palette.png
  mewfont.py     (158 r)  Extraherar spelets typsnitt ur SWF → TrueType
  template.html  (813 r)  Hela UI:t: SVG-träd, layout, Wright-släktskap, parjämförelse, "fun stats"
```

Dataflöde:

```
.sav ──copy──▶ temp ──sqlite3──▶ cats(key,data) ──LZ4──▶ parse_cat()   ┐
                                 files: pedigree, house_state          ├─▶ dict ─▶ JSON ─▶ template.html
                                 properties: current_day, gold …       ┘
resources.gpak ──▶ combined.csv (texter), data/*.gon (förmågor, passiva, föremål, mutationer),
                   swfs/catparts.swf + palette.png (porträtt), ui.swf, ability_icons.swf, fonts
```

Styrkor: korrekt read-only-hantering (kopia till tempkatalog), fungerande pedigree-avkodning (Abseil swiss table), spelets egna texter och grafik läses från användarens installation, robust felhantering per katt.

Svagheter som inte ska ärvas:

- Parsern är delvis **heuristisk**: förmågor hittas genom att söka efter strängen `DefaultMove`; utrustning och klass hittas genom att skanna efter alla längdprefixade alfanumeriska strängar och ta den sista som klass. Fungerar på v1.1 men är skört mot formatändringar och kan ge tysta fel.
- Ingen versionskontroll av cat-postens formatversion (u32 vid offset 0).
- Okända fält tolkas aldrig som "okänt" – t.ex. `coi` faller tillbaka till `0.0` om katten saknas i pedigree (bryter mot kravet "behandla aldrig saknat som noll").
- Domänlogik (släktskap, generation, statistik) ligger i presentationslagret (JS).
- Inga automatiska tester.

---

## 2. Inventering av återanvändbara parserkomponenter

| Komponent | Fil | Bedömning | Plan |
|---|---|---|---|
| LZ4 block-dekompression | `mewsave.py:22` | Korrekt, ~20 rader | Ersätt med `K4os.Compression.LZ4` (MIT, beprövad) – `LZ4Codec.Decode` med känd utdata-storlek från u32-prefixet |
| Blob-format `[u32 uncompressed][lz4]` | `mewsave.py:49` | Verifierat mot v1.1 | Porta. Save-editorn nämner även variant `[u32][u32 comp_len][lz4]` – detektera båda, logga vilken |
| Cat-post (namn, kön, flaggor, personlighet, kroppsdelar, stats ×3, HP, förmågor, passiva, klass, nivå, födelsedag) | `mewsave.py:48-92` | Fältordningen stämmer med p0lymerics `cat.hexpat` | **Skriv om** som sekventiell, strikt parser enligt hexpat (formatversion 19), utan strängsökningar |
| Pedigree (`files.pedigree`, Abseil flat_hash_map: `{i64 child, i64 sire, i64 dam, f64 coi}`) | `mewsave.py:109-119` | Korrekt, innehåller **spelets egen COI per katt** | Porta direkt – och använd COI-värdet som orakel för att verifiera vår Wright-implementation |
| `house_state` (katt → rum) | `mewsave.py:120-125` | Korrekt | Porta |
| `adventure_state` (katter på äventyr) | saknas i MewTree; finns i save-editor | Format är enkelt (u32 ver, u32 n, n × u64) | Implementera självständigt och verifiera mot sparfil |
| `properties` (dag, guld, mat, räknare) | `mewsave.py:104` | Nyckel/värde | Porta |
| `furniture`-tabellen | endast `count(*)` i MewTree | Krävs för rumsstatistik (Comfort/Stimulation) | Implementera självständigt; effekter läses ur spelets `data/furniture/*.gon` |
| Statusflaggor (bit 1 retired, 5 dead, 10 ålderdom, 11–17 bortgiven till NPC, 18 dog i strid; hexpat: bit 0 owned, 19 on_adventure) | `mewsave.py` docstring, `template.html:384` | Delvis verifierat | Porta som `[Flags] enum`, okända bitar bevaras och visas |
| Sparfils-/Steam-detektering (registry, libraryfolders.vdf, loginusers.vdf) | `locate.py` | Bra | Porta (Windows-delen) |
| gpak-arkivläsare (`u32 n, n×{u16 len, name, u32 size}, data`) | `build_tree.py:63` | Enkel, läser bara utvalda poster | Porta |
| GON-parser (spelets datafilformat) | `build_tree.py:79-116` | Liten tokenizer | Porta |
| Speltexter `data/text/combined.csv` | `build_tree.py:139` | Flerspråkigt | Porta |
| SWF-parser + porträttkomposition | `catface.py` | Komplex (673 r), genererar SVG | Porta i en senare fas till WPF `Geometry`/`DrawingImage`; neutral ikon som fallback |

Fält som p0lymerics hexpat dokumenterar men MewTree inte läser (måste implementeras och verifieras): formatversion, `entropy`, `last_injury_debuffed_stat`, StatModifier-vektor, `actives_inherited[4]` explicit, utrustningsposter per slot (head/face/neck/weapon/trinket med egen version), `collar`, `coi` i själva cat-posten, `deathday_house`, `house_boss_kills`, `lifestage` (Young/Midage/Old), `cleared_zones`, avklarad akt/kapitel/svårighet, och 13 skadefält (broken_paw … radiated).

---

## 3. Befintliga katt- och genealogimodeller

MewTree har inga typade modeller – en katt är en Python-`dict` som sedan blir ett JSON-objekt:

| Fält (Python) | Innehåll | Motsvarande domänmodell |
|---|---|---|
| `id` | SQLite-nyckel (`cats.key`) | `CatId` (strongly typed `long`) |
| `name` | UTF-16 | `Cat.Name` (inte unik!) |
| `sex` | 0 hane, 1 hona, 2 neutral | `Sex` enum |
| `flags` | u64 statusbitar | `CatStatusFlags` |
| `libido, sexuality, lover, lover_aff, aggression, hater, hater_aff, fertility` | f64 / i64 | `CatPersonality`, `CatRelationship` |
| `texture, palette, collar_palette, parts{14}` | kroppsdelsindex (≥300 = mutation, -2 = saknad del/defekt) | `CatAppearance`, `BodyPart`, `CatMutation` |
| `base`, `lvlup`, `inj` | 3 × 7 stats | `CatStats` (Heritable / Levelling / Injury – hålls separata) |
| `actives, basic, innate, passives[(name,tier)]` | strängnycklar | `CatAbility`, `CatPassive`, `CatDisorder` |
| `items`, `cls`, `level`, `born`, `hp`, `dead` | | `CatEquipment`, `CatClass`, … |
| `parents`, `coi` | från pedigree | `FamilyRelation`, `InbreedingAnalysis` |
| `room`, `status` (house / dead / gone) | härlett | `CatLocation`, `CatStatus` |

Genealogi i `template.html`:

- `kids` byggs genom att invertera `parents`.
- `genOf` – generation = 1 + max(förälderns generation), grundare = 0. (Härledd ur faktiska relationer, inte ur namn – OK enligt spec.)
- `anc` / `desc` – rekursiv mängd av förfäder/ättlingar.
- Layout: lagerbaserad (rank = generation, föräldralösa grundare dras ned bredvid sina barn), barycentersortering, överlappsupplösning, en block per familjekomponent.
- Lägen: hushållets linjer, alla familjer, alla katter, favoriter, en katts linje.

Observera: föräldrar som inte finns i `cats`-tabellen filtreras bort (`x in cats`). Om spelet rensar gamla katter förloras alltså grenar tyst – vi ska behålla ID:t som "okänd förfader" och sänka konfidensen i stället.

---

## 4. Befintliga beräkningar

| Beräkning | Var | Metod | Bedömning |
|---|---|---|---|
| Släktskapskoefficient (kinship) / inavel för kattunge | `template.html:315-319` | Rekursiv Wright/Malécot: `f(a,a) = ½(1+f(p1,p2))`, `f(a,b) = ½Σ f(parent(a), b)` där `a` är den yngre generationen; memoiserad; okända föräldrar = obesläktade grundare | Matematiskt rätt metod. Ska porteras och **verifieras mot spelets COI i pedigree** (p0lymeric har ett skript `1_verify_coi_calculation.py` som visar att detta är möjligt) |
| Katts egen COI | läses ur pedigree | Spelets värde | Använd som sanning; vår beräkning är kontroll |
| Gemensamma förfäder | `template.html:537` | Snitt av förfadersmängder | Porta; utöka med vägar (path enumeration) och bidrag per förfader |
| Kattungens basstats-intervall | `template.html:590` | Min/max av föräldrarnas värden ("varje stat kommer från en av föräldrarna") | Korrekt men ofullständig – saknar Stimulation-viktning |
| Inavelsetiketter | `template.html:381,586` | ≥12,5 % hög, ≥3 % varning | Godtyckliga – ersätts av spelets kategorier |
| Läggning/"skulle de para sig" | `template.html` (`fancies`) | Enkel regel (README säger uttryckligen: inte spelets kod) | Ersätts med wikins kompatibilitetsformel (DOCUMENTED) |
| "Född med 7" | template | Basstat = 7 | Trivial |
| Ålder | `day - born` | | Porta |
| Kolonistatistik, "awards" | `funHtml` | Räkning/topplistor | Delvis återanvändbart som idéer |

**Saknas helt:** sannolikheter för stats med Stimulation, förmåge-/passiv-/mutations-/disorder-arv, födelsedefekter, Monte Carlo, parrankning, rollbedömning.

---

## 5. Funktioner som saknas jämfört med specifikationen

| Specavsnitt | Finns i MewTree | Att bygga |
|---|---|---|
| §4 Parser | Ja (heuristisk) | Strikt sekventiell parser, versionsdetektering, adventure_state, möbler, ändringsbevakning med säker omläsning, varianthantering, "okänt ≠ 0" |
| §5 Registry | Nej (bara träd + panel) | Virtualiserad DataGrid, multi-filter, sortering, filterpresets, kolumnval, anteckningar/taggar/favoriter i egen databas |
| §6 Släktträd | Ja (webb) | WPF-rityta med zoom/pan, expand/collapse, lazy loading, relationsmarkering mellan två katter, konfidens/stamtavlsdjup |
| §7 Avelsplanerare | Minimal | Hela sannolikhetsmotorn (stats, aktiva, passiva, Skill Share, mutationer per kroppsdel, defekter, disorders, inavel), rumsparametrar, Monte Carlo |
| §8 Parrankning | Nej | Hela modulen |
| §9 Rollprofiler | Nej | Hela modulen (kräver klassdata ur gpak) |
| §10 Statistik | Delvis ("fun stats") | Dashboard, diagram, filter per generation/status, tydligt markerad saknad historik |
| §11 UI | Webbsida | Native WPF, mörkt/ljust tema, kortkommandon |
| §13 Verifiering | Inga tester | BREEDING_FORMULAS.md med konfidensnivåer, enhetstester, testdata |

---

## 6. Föreslagen arkitektur (C# / .NET 10 / WPF)

```
MewgenicsCatManager.sln
src/
  CatManager.Core/            ingen extern dependency
    Models/        Cat, CatId, CatStats, StatBlock, CatMutation, BodyPart, CatAbility, CatPassive,
                   CatDisorder, CatEquipment, CatStatusFlags, CatRelationship, FamilyRelation,
                   GameVersion, SaveSnapshot, Confidence (VERIFIED/TESTED/DOCUMENTED/ESTIMATED/UNKNOWN)
    Abstractions/  ISaveReader, IGameDataProvider, IPedigree, IUserMetadataStore
    Values/        Known<T> / Maybe-typ för "okänt" i stället för 0
  CatManager.SaveParser/      Microsoft.Data.Sqlite, K4os.Compression.LZ4
    SaveLocator             Steam/registry/vdf, flera konton och slots
    SafeSaveCopier          kopierar .sav (+ -wal/-shm om de finns) till temp, öppnar Mode=ReadOnly
    CatRecordReader         sekventiell BinaryReader per formatversion (v19 först)
    PedigreeReader, HouseStateReader, AdventureStateReader, FurnitureReader, PropertiesReader
    FormatVersionGuard      okänd version → tydlig varning, delvis parse
  CatManager.GameData/        (tillägg till spec – separerar spelresurser från sparfil)
    GpakArchive, GonParser, TextTable(csv), AbilityCatalog, PassiveCatalog, MutationCatalog,
    FurnitureCatalog, ClassCatalog, PortraitComposer (SWF → WPF Geometry, senare fas)
  CatManager.Breeding/
    Pedigree graph, KinshipCalculator (Wright, memo, path enumeration), InbreedingAnalyzer
    Inheritance/  StatInheritance, ActiveInheritance, PassiveInheritance, MutationInheritance,
                  DisorderInheritance, BirthDefectModel
    Simulation/   OffspringSimulator (Monte Carlo, delar regelkod med analytiska motorn), seedbar RNG
    Formulas/     varje formel en klass med [Formula(Id, Source, GameVersion, Confidence)]
  CatManager.Analytics/
    ColonyStatistics, CatEvaluator (rollprofiler), PairRanker (viktade mål + förklaring)
  CatManager.Infrastructure/
    UserMetadataDb (SQLite: anteckningar, taggar, favoriter, presets), Settings (JSON),
    ParseCache, Logging (Microsoft.Extensions.Logging → fil), SaveWatcher (FileSystemWatcher + debounce)
  CatManager.WPF/
    CommunityToolkit.Mvvm, Microsoft.Extensions.Hosting/DI
    Views: Dashboard, Registry, CatDetails, FamilyTree, BreedingPlanner, PairRanking,
           GeneticAnalysis, ColonyStatistics, Settings
    Themes: Dark (default), Light
  CatManager.DiagnosticCli/   (Fas 2-leverans: exportera alla katter till JSON)
tests/
  CatManager.Tests/, CatManager.Parser.Tests/, CatManager.Breeding.Tests/   (xUnit)
  TestData/  syntetiska poster + anonymiserade utdrag (inga hela användarsparfiler i repo)
docs/
  INITIAL_ANALYSIS.md, SAVE_FORMAT.md, BREEDING_FORMULAS.md, ARCHITECTURE.md, CHANGELOG.md,
  THIRD_PARTY_NOTICES.md
```

Beroenderiktning: `WPF → Analytics → Breeding → Core`, `WPF → Infrastructure → Core`, `SaveParser → Core`, `GameData → Core`. Breeding/Analytics känner inte till SQLite eller binärformat.

Biblioteksval (utöver spec): `K4os.Compression.LZ4` (MIT), xUnit, en diagramkomponent för WPF – förslag **ScottPlot.WPF** (MIT, enkel, snabb) eller LiveCharts2; för trädlayout porteras MewTrees lagerlayout först, med MSAGL (MIT) som alternativ om den inte räcker för hela kolonin.

Designprinciper:

- Varje sannolikhet returneras som `Probability { Value, Confidence, FormulaId }` så UI:t aldrig kan visa en uppskattning som exakt.
- Spelets och användarens data hålls åtskilda (`SaveSnapshot` vs `UserMetadata`), kopplade enbart via `CatId` + sparfilens identitet.
- Monte Carlo och analytisk motor använder samma regelobjekt (en "kattungegenerator" som både kan enumereras och samplas).

---

## 7. Migrationsplan

Följer specens faser; varje fas avslutas med build + tester + dokumentation + rapport.

**Fas 2 – Parser (först)**
1. Skapa solution, projekten Core, SaveParser, GameData, DiagnosticCli, Parser.Tests.
2. `SafeSaveCopier` + `SaveLocator` (port av `locate.py`).
3. Cat-post: sekventiell läsare enligt hexpat v19; jämför fält-för-fält mot MewTrees utdata på samma sparfil (kör MewTree i Python som referens och diffa JSON).
4. Pedigree, house_state, adventure_state, properties, furniture.
5. `docs/SAVE_FORMAT.md` med varje fält: offset/typ, källa, verifieringsstatus.
6. Tester: LZ4-runda, syntetiska poster, felaktiga/trunkerade poster, okänd version.
7. Leverans: `catmanager-diag export <save> out.json`.

**Fas 3 – Kärnapp:** DI/hosting, MVVM-skal, huvudfönster med navigering, laddning (async), registry med virtualisering/filter/sortering, katt-detaljer, metadata-databas.

**Fas 4 – Genealogi:** grafmodell, Wright-kinship + path enumeration; **valideringstest: vår COI == spelets COI för samtliga katter i användarens sparfil** (tolerans 1e-9); individuellt och kolonivitt träd.

**Fas 5 – Avelsmotor:** en formel i taget, i ordningen stats → aktiva → passiva (+ Skill Share) → disorders → inavelsdisorders → utseende/mutationer → randomisering/symmetri → födelsedefekter. Varje formel dokumenteras i `BREEDING_FORMULAS.md` och testas analytiskt och med Monte Carlo (statistisk tolerans).

**Fas 6 – Analys:** statistik, rollprofiler, parrankning, diagram.

**Fas 7 – Slutfas:** prestanda (stor syntetisk koloni, t.ex. 5 000 katter), felhantering, installationspaket (MSIX eller självständig publish), dokumentation.

Kontinuerligt: när spelet uppdateras – kör parsern mot nya sparfiler, jämför formatversion, flagga avvikelser.

---

## 8. Licens och attribution

- **MewTree (MIT):** porterad kod får användas. Bevara copyright-notisen "Copyright (c) 2026 MewTree authors" och licenstexten i `THIRD_PARTY_NOTICES.md`, samt en kommentar i porterade filer.
- **p0lymeric/mewgenics_analysis (MIT):** samma hantering om fältdefinitioner porteras direkt.
- **mewgenics-save-editor (AGPL-3.0):** ingen kod får kopieras eller porteras om vi inte vill att hela appen blir AGPL. Används endast som pekare för att självständigt verifiera fakta mot riktiga sparfiler. Dess `gamedata/*.json` är extraherad speldata och ska inte användas – vi läser motsvarande data ur användarens `resources.gpak`. Den innehåller också uppgifter som motsäger verkliga sökvägar (t.ex. sparfilsplats) och anses därför opålitlig.
- **Spelresurser:** läses vid körning från användarens installation, cachas lokalt hos användaren, distribueras aldrig. Inga spelresurser i repo eller testdata.

---

## 9. Osäkra eller overifierade spelmekaniker

Konfidens enligt specens skala. "DOCUMENTED" = wiki, delvis med angiven datamining-version; ingen är ännu VERIFIED eller TESTED av oss.

### Sparformat

| Punkt | Status | Kommentar |
|---|---|---|
| Fältordning cat-post v19 | DOCUMENTED (hexpat från dekompilering av 1.0.20695) | MewTree bekräftar delvis på v1.1 – måste testas mot aktuell version |
| Statusbitar utöver dead/retired/NPC | ESTIMATED | Bit 19 on_adventure m.fl. behöver verifieras |
| Pedigree-hashtabellens layout | TESTED (av MewTree, p0lymeric) | Okontrollerade slots innehåller skräpminne – får aldrig läsas |
| Möbel-blob, rumstilldelning, positioner | ESTIMATED | Behövs för Comfort/Stimulation |
| Rumsstats (Comfort, Stimulation, Health, Appeal, Mutation) | UNKNOWN | Oklart om de lagras i sparfilen eller räknas fram från möbler – måste undersökas. Om okänt: användaren matar in, aldrig standardvärden |
| Livshistorik (äventyr, dödsorsak utöver bitar) | UNKNOWN | Hexpat har `house_boss_kills`, `cleared_zones`, `deathday_house`; mer finns troligen inte |
| Kullar / kullstorlek | UNKNOWN | Kan endast approximeras (syskon med samma föräldrar och födelsedag) – märks som härlett |

### Avelsmekanik (wiki Breeding, datamined v1.0.20763–v1.1.21039)

| Mekanik | Wikins formel | Status / risk |
|---|---|---|
| Basstat per stat | Ärvs från en förälder; sannolikhet för det "gynnade" värdet p = (100+\|S\|)/(200+\|S\|), S>0 gynnar högre, S<0 lägre | DOCUMENTED. Oberoende per stat antas (tabellen = pˣ). Lika värden → deterministiskt |
| Aktiv förmåga | Försök 1: 20 % + 2,5 %·S (ersätter slumpad collarless-förmåga); försök 2: 2 % + 0,5 %·S; förälderval: 1 %·S chans att tvinga den förälder som ensam har klassförmåga, annars slump; dubblett → bara en kopia | DOCUMENTED |
| Passiv förmåga | 5 % + 1 %·S; Skill Share/Skill Share+ eller redan ärvd → försöket hoppas över | DOCUMENTED |
| Skill Share+ | Garanterar förälderns andra passiv; kända buggar (båda föräldrar → bara faderns; steg 4 kan skriva över) | DOCUMENTED, buggar måste modelleras eller flaggas |
| Disorders | 15 % per förälder, oberoende, en slumpad disorder | DOCUMENTED |
| Inavelsdisorder | Om < 2 ärvda: max(2 %, 0,4·F − 6 %) | DOCUMENTED; Stats-sidan anger avvikande värde (32 % vid 100 %) – konflikt |
| Kroppsdelar | 15 delar, en förälders version; mutation vs normal: 50 % + 50 %·S/(200+\|S\|); normal vs defekt: med S − 2·F%; mutation vs defekt | DOCUMENTED; **mutation-vs-defekt-formeln är oklart återgiven** → ESTIMATED |
| Slumpmässig omrullning | 20 % att en av 11 grupper slumpas om | DOCUMENTED; vilken fördelning omrullningen använder (vikter, taggar) är UNKNOWN |
| Symmetrisering | 50/50 vänster↔höger | DOCUMENTED, men källan har en TODO om asymmetri – kan ändras |
| Födelsedefekter | Om F > 5 %: chans 1,5·F (garanterad vid 66,6 %); ≤ 90 %: en symmetrisk grupp, > 90 %: två asymmetriska delar | DOCUMENTED (FUN_1400a7f00, v1.1.21039) |
| Vilken defekt / vilken disorder | Pool `birth_defects` (21 namn) – vikter okända | UNKNOWN vikter |
| Inavelskoefficient | Wright-släktskap mellan föräldrarna; vildkatter = 0 | Kan bli **VERIFIED** via jämförelse med pedigree-COI |
| Inavelskategorier | Wiki: < 10 % ej inavlad, 10–25 lätt, 25–50 måttlig, 50–80 hög, > 80 extrem | Specens kategori "0–10 % Låg" avviker från spelets "ej inavlad" – föreslår att visa spelets etiketter |
| Tvillingar | P = fertilitet_A·fertilitet_B − 1 | DOCUMENTED |
| Parningskompatibilitet | 15 %·Charisma·libido·lover_mult·sexuality_mult; två rullningar med ·√(1+0,1·Comfort); Comfort ≤ −10 → misslyckas | DOCUMENTED (v1.0.20763) |
| Kattungens klass | – | UNKNOWN (troligen Collarless vid födsel; ska verifieras) |
| Personlighet (libido, sexualitet, fertilitet) | Slumpas vid födsel, ärvs ej | DOCUMENTED |
| "Stimulation" för ett rum – exakt summering av möbler, katter per rum | – | UNKNOWN |
| Versionsskillnader | v1.1.21016 ändrade bl.a. negativ Stimulation och defektarv | Formler måste versionsmärkas; vi riktar in oss på aktuell spelversion och detekterar den |

### Rollbedömning

Klassmekanik, förmågornas effekter och synergier är inte analyserade. Ska byggas från spelets `data/abilities`, `data/passives` och klassfiler i gpak; vikter är alltid användarens subjektiva val och märks så.

---

## 10. Beslut som behöver godkännande

1. **Arkitekturen** ovan, inklusive extra projekt `CatManager.GameData` och `CatManager.DiagnosticCli`.
2. **Biblioteksval:** K4os.Compression.LZ4, xUnit, ScottPlot.WPF (diagram), MSAGL endast vid behov.
3. **Inavelskategorier:** visa spelets egna etiketter i stället för specens förslag (eller båda).
4. **Testdata:** får anonymiserade utdrag (enskilda katt-blobbar) ur dina sparfiler läggas i `tests/TestData`? Hela sparfiler läggs inte i repot.
5. **Git:** initiera repo i projektroten med `reference/` i `.gitignore`.

Vid godkännande startar Fas 2 (parser + diagnostik-CLI).
