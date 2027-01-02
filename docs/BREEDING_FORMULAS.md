# Breeding formulas

Every game-specific calculation the app performs is listed here with its source and confidence label
(VERIFIED, TESTED, DOCUMENTED, ESTIMATED, UNKNOWN; see CLAUDE.md §13). A formula that is not listed here is not used.

Game version in scope: **Mewgenics 1.1** (the save version the parser accepts; see SAVE_FORMAT.md).

---

## 1. Kinship coefficient φ(x, y)

| | |
|---|---|
| **Formula** | φ(x, y) = 0 if x or y is −1 (unknown parent) or has no pedigree entry; φ(x, x) = ½·(1 + F(x)); otherwise, with y the higher id, φ(x, y) = ½·(φ(x, A(y)) + φ(x, B(y))) where A, B are y's recorded parents. |
| **Inputs** | The pedigree map from the save (cat id → parent A, parent B), as parsed into `PedigreeData`. |
| **Output** | φ ∈ [0, 1]: the probability that a gene drawn at random from x and one from y are identical by descent. |
| **Source** | The game's own `score_coefficient_of_inbreeding` (Mewgenics.exe SHA-256 `25ae2f2f…0590ac7`), as reverse-engineered in p0lymeric/mewgenics_analysis `python/1_verify_coi_calculation.py` (MIT). Ported to C# in `CatManager.Breeding/Genetics/KinshipCalculator.cs` (iterative, memoised by the sorted pair, like the game). |
| **Game version** | 1.1 (the binary hash above is 1.0.20695; all 1.1 saves tested reproduce exactly). |
| **Verification** | **VERIFIED.** `catmanager-diag kinship <save>` recomputes and compares every stored value: the COI in each cat record, the COI in each pedigree entry and every parent-pair value the game memoised. 15 saves and backups of one campaign: 0 mismatches (main save: 59 cat records, 60 pedigree entries, 272 pair values, about 21 ms). The app repeats this check at every load (Genetic Analysis page). |
| **Notes** | Expanding the higher id is the game's rule; it is equivalent to the textbook recursion because a kitten always has a higher id than its parents. φ(−1, −1) = 0, not ½: unknown parents are never treated as the same cat. |

## 2. Coefficient of inbreeding (Wright) F

| | |
|---|---|
| **Formula** | F(kitten) = φ(A, B) for its recorded parents A and B. Founders (both parents −1) have F = 0. |
| **Output** | F ∈ [0, 1]. Shown as "Inbreeding (Wright)" next to the game's stored value. |
| **Source / version / status** | As §1. **VERIFIED.** |
| **Limitation** | Ancestors the game never recorded (strays, starter cats) count as unrelated founders. The true F can be higher if such cats were related; the game makes the same assumption, so the app's value equals the game's. The pedigree confidence (below) says how far back the record goes. |

Expected F of a planned kitten = φ(A, B) of the two candidate parents (same formula, no kitten needed).

## 3. Path decomposition (Wright's path method)

| | |
|---|---|
| **Formula** | φ(a, b) = Σ over common ancestors C, over pairs of upward lines a→C and b→C that share no cat other than C: ½^(n₁ + n₂ + 1)·(1 + F(C)), where n₁, n₂ are the steps of each line. |
| **Purpose** | Explains *why* two cats are related: lists each shared ancestor, its lines and its share of φ. It does not replace §1. |
| **Source** | Wright (1922), standard quantitative genetics; implemented in `RelationshipAnalyzer`. |
| **Verification** | **VERIFIED** as mathematics, and checked in tests to sum to the φ of §1 (textbook cases, an inbred common ancestor, full-sib series, the real save). Lines are enumerated up to 5000 per side; if that cap is hit the list is marked incomplete and the φ of §1 is still exact. |

## 4. Relatedness r

| | |
|---|---|
| **Formula** | r(a, b) = 2·φ(a, b) / √((1 + F(a))·(1 + F(b))); r(a, a) = 1. |
| **Source** | Wright's coefficient of relationship. Not a game value. |
| **Status** | **VERIFIED** as mathematics (tests: parent–kitten and full siblings 0.5, half siblings 0.25). Shown for orientation only; the game uses φ and F. |

## 5. Inbreeding risk category

| F | Label |
|---|---|
| 0 | No known inbreeding |
| > 0 – < 10 % | Low |
| 10 – < 25 % | Moderate |
| 25 – < 50 % | High |
| 50 – 80 % | Very high |
| > 80 % | Extreme |

**Source:** project specification (CLAUDE.md §7). **Status: DOCUMENTED, descriptive only** — these bands are not game
mechanics. The wiki's Breeding page uses the same boundaries from 10 % up (10–25 % slightly, 25–50 % moderately, 50–80 %
highly, above 80 % extremely inbred) but calls everything below 10 % "not inbred"; the app keeps the specification's
"Low" band for 0–10 % because the game's own effects start at 5 % (§12). How F affects birth defects and disorders is
described in §10–§12.

## 6. Pedigree confidence

Not a probability. For each cat the app walks up the recorded parents and reports:
depth (longest recorded line), complete depth (generations in which every ancestor is recorded), lines that end at a
recorded founder (both parents −1) and lines that end at a cat without a pedigree entry.
"Complete" = every line ends at a recorded founder; "Partial" = some line ends at an unrecorded cat;
"No entry" = the cat itself is not in the pedigree map (F is then unknown, not 0).
**Status: VERIFIED** as counting on the save's own pedigree map (no game mechanic is involved).

---

## Tests

`tests/CatManager.Tests/KinshipTests.cs` (31 tests): textbook φ values (self, parent–kitten, full and half siblings,
cousins, unrelated), F of kittens from such pairs, an inbred common ancestor (φ = 0.15625), the full-sib mating series
F = 0.25, 0.375, 0.5, 0.59375, 0.671875, relatedness, unknown parents and missing cats, pedigree cycles (reported, no hang),
the validation report detecting a wrong stored value, path sums equal to φ, completeness, the risk bands and an exact
match against every stored value of the supplied save (skipped without `saves/`).

## Offspring inheritance (Phase 5)

**Source for §7–§14 unless noted:** mewgenics.wiki.gg, page "Breeding" (last edited 13 September 2026), which states
the rules as a numbered birth process and cites datamining of game **1.1.21039** for the birth-defect contest.
Confidence **DOCUMENTED** unless noted. The app reads only facts (numbers and rules) from it; no text is copied.
All formulas live in `CatManager.Breeding/Inheritance/BreedingRules.cs`; the analytical engine
(`InheritanceCalculator`) and the Monte Carlo simulator (`KittenSimulator`) both use only that class.

### Wiki check of 2026-12-19

Every rule of §7–§16 was compared again with the wiki: Breeding (revision 231183, last edited 13 September 2026),
Disorders (last edited 16 December 2026), Stats (last edited 11 December 2026; Comfort crowding) and Skill Share
(last edited 2 October 2026).

| § | Rule | Result |
|---|---|---|
| 7 | Stat from one parent, (100 + \|S\|)/(200 + \|S\|) | Matches; the wiki's table (e.g. 54.55 % and 29.75 % at S = 20) is reproduced by the tests |
| 8 | Actives: 20 % + 2.5 %·S, 2 % + 0.5 %·S, forced class parent 1 %·S, duplicate kept once | Matches |
| 9 | Skill Share+ and passive attempt 5 % + 1 %·S | **Two errors fixed**: the guaranteed passive comes from the Skill Share+ bearer, and a step-4 passive replaces it (see §9) |
| 10 | 15 % per parent; max(2 %, 0.4·I − 6 %) when fewer than two | Matches (Breeding and Disorders pages) |
| 11 | Part contests, 20 % reroll of 1 in 11, 50/50 symmetry | Matches |
| 12 | Defect above 5 %, chance 1.5·F | Chance matches; placement wording is ambiguous (see §12) |
| 13 | Twins = product of fertilities − 1 | Matches; now stated explicitly on the wiki, label raised to DOCUMENTED |
| 15 | Comfort −1 per cat above 4 | Matches (Stats page) |
| — | Same-sex pairs give no kitten | Matches |
| 1–2 | Kinship recursion, φ(x, x) = (1 + F)/2, F(kitten) = φ(parents) | Matches the wiki's definition (and is VERIFIED against the game's stored values) |

Notation: S = the breeding room's Stimulation (entered by the user; no default is ever assumed),
F = the kitten's inbreeding (§2, a fraction), I = 100·F (percent points).

### 7. Base stats

| | |
|---|---|
| **Formula** | For each of the 7 stats independently: the kitten takes one parent's base value. P(favoured value) = (100 + \|S\|) / (200 + \|S\|); S ≥ 0 favours the higher value, S < 0 the lower. Equal values are passed unchanged. |
| **Inputs** | Each parent's base ("heritable") stats from the save; S. |
| **Output** | Per stat: chance of each parent's value, expected value, range, chance of reaching a target. Total base stats: exact convolution of the 7 stats. |
| **Status** | **DOCUMENTED** (wiki table reproduced exactly in tests: 29.75 % for two favoured stats at S = 20). The "one parent's value, never an average" part is **TESTED**: in the supplied save all 24 kittens with both parents on record have every base stat equal to a parent's (168/168; `catmanager-diag breedcheck`, test `Every_kitten_in_the_real_save_has_each_base_stat_of_one_parent`). The Stimulation bias itself is not tested (rooms' past Stimulation is not stored). |
| **Limitation** | Mutation stat bonuses on top of base stats are not part of this prediction. |

### 8. Active abilities

| | |
|---|---|
| **Formula** | Two independent attempts: p₁ = 20 % + 2.5 %·S (certain from 32), p₂ = 2 % + 0.5 %·S (certain from 196), clamped to [0, 1]. Each attempt picks a parent — if exactly one parent has class (non-Collarless) actives, that parent is forced with chance 1 %·S, otherwise 50/50 — then one of that parent's actives uniformly. Same ability twice gives one copy. P(ability x) = 1 − (1 − p₁·q(x))·(1 − p₂·q(x)), q(x) = chance one attempt picks x. |
| **Inputs** | Each parent's four active slots (empty slots dropped); Collarless = ability whose game-data class is Colorless. |
| **Status** | **DOCUMENTED**. **ESTIMATED:** that the pool is the parent's current active slots, and the Colorless-class test for "Collarless". Supported by the save: slot 0 of every cat's stored "inherited" actives is always a Colorless-class ability (the birth ability that attempt 1 overwrites). |

### 9. Passive abilities

| | |
|---|---|
| **Formula** | Step 2: a parent with Skill Share+ is guaranteed to pass its **own other** passive (both parents have it: only the father's — a game bug listed on the wiki). Step 4: one attempt at 5 % + 1 %·S (certain from 95), same parent choice as §8 with class passives; a Skill Share (any level) or the passive already inherited in step 2 is skipped, not rerolled. A step-4 passive that is not skipped **replaces** the step-2 passive (game bug listed on the wiki). With G(p) the step-2 chance, A(p) the step-4 chance of p and A = Σ A: P(p) = A(p) + G(p)·(1 − A); P(any) = 1 − (1 − ΣG)(1 − A). |
| **Status** | **DOCUMENTED** (Breeding page, birth steps 2 and 4 and Known Bugs). **ESTIMATED:** the Skill Share id (`SkillShare`, level 2 = "+"); that the guaranteed passive is chosen uniformly when the bearer has more than one other passive; and which parent is the father when the sexes do not say. The Skill Share page states that Skill Share itself is never passed on, while the Breeding page says Skill Share+ does pass it when it is the bearer's other passive; the app follows the Breeding page (the more specific rule). |
| **Correction 2026-12-19** | Until 0.8.0 the app took the guaranteed passive from the parent *without* Skill Share+ and kept a step-4 passive alongside it. Both contradict the wiki and were fixed in the analytical engine and the simulator; tests `Skill_share_is_not_passed_by_the_normal_attempt_and_skill_share_plus_guarantees_the_other_passive`, `Both_parents_with_skill_share_plus_pass_only_the_fathers_other_passive`, `Skill_share_plus_rules_agree_with_monte_carlo`. |

### 10. Disorders

| | |
|---|---|
| **Formula** | Each parent with a disorder passes one of its disorders (uniform) with 15 %, independently. If fewer than two were inherited: an inbreeding disorder with max(2 %, 0.4·F − 6 %). P(any) = 1 − (1 − a)(1 − b)(1 − pᵢ). |
| **Status** | **DOCUMENTED** (Breeding and Disorders pages; the Disorders page carries a "may change" banner). Which disorder the inbreeding roll gives: one entry drawn uniformly from the game's `birth_defects` pool in `data/passive_pools.gon` (22 entries, Tourettes listed twice, so it counts twice), skipping a disorder the kitten already inherited (**ESTIMATED**: uniform draw and the skip rule are not documented). Without game data the roll is shown as a category only. Probabilities are never added as if exclusive. |

### 11. Body parts and mutations (birth steps 7–9)

| | |
|---|---|
| **Formula** | Each of the 15 parts (body, head, tail, mouth, fur texture, and left/right legs, arms, eyes, eyebrows, ears) is taken from one parent: mutation vs ordinary: P(mutation) = 50 % + 50 %·S/(200 + \|S\|); ordinary vs birth defect: P(ordinary) = 50 % + 50 %·(S − 2I)/(200 + \|S − 2I\|) (**datamined**, v1.1.21039, FUN_1400a7f00); mutation vs defect: P(mutation) = 50 % + 50 %·(S + (S − 2I))/(200 + \|S\| + \|S − 2I\|); otherwise 50/50. Step 8: with 20 % one of 11 choices (10 part groups or the fur palette) is rerolled. Step 9: each pair copies its left or right side (50/50). |
| **Inputs** | Part indices from the save; kind (ordinary < 300, mutation, birth defect, missing part = defect) from the user's game data. Without game data a mutation-table entry is "unknown" and the contest is shown as 50/50, marked uncertain. |
| **Status** | **DOCUMENTED** (contests), **ESTIMATED**: the wiki prints the mutation-vs-ordinary formula flattened; it is read as the fraction above. A rerolled part is modelled as a new random **ordinary** part (**ESTIMATED**; TESTED in so far as all 4 rerolled parts in the supplied save are ordinary and identical on both sides). The number of mutated part groups (§16) is given as a distribution. Save check: 336 of 360 kitten parts equal a parent's part on that side; the rest are consistent with rerolls and defects. |

### 12. Birth defects from inbreeding (step 12)

| | |
|---|---|
| **Formula** | Only above 5 % inbreeding: chance 1.5·F (certain from 66.7 %). It never replaces a defect. |
| **Status** | Chance **DOCUMENTED**. Where it lands is **ESTIMATED**: up to 90 % inbreeding one of the 10 part groups uniformly; above 90 % two different left/right groups. The wiki says "one symmetric body-part group" (≤ 90 %) and "two asymmetric body-parts" (> 90 %), and that this allows up to 12 mutations or defects. It does not say whether "symmetric" limits the first case to body, head, tail, mouth and fur, and above 90 % it may mean single sides (one ear) rather than whole pairs; in that reading a mutation on the other side would survive. Inbreeding above 90 % is rare, so the effect on predictions is small. |

### 13. Twins

P(twins) = fertility_A · fertility_B − 1, each fertility 1.0–1.25 stored in the save. **DOCUMENTED**: the wiki states
that the combined fertility is the product of both cats' values and that the twin chance is combined − 1 (maximum
56.25 % = 1.25² − 1).

### 14. Monte Carlo simulation

**Status:** inherits the label of each rule it draws (§7–§13); the sampling itself is **VERIFIED** as mathematics
by the agreement test below.

`KittenSimulator` draws whole kittens step by step in the wiki's order with `System.Random` (seeded, one stream per
worker), in parallel, cancellable. It shares the rule constants but none of the probability arithmetic with the
analytical engine, so agreement is a real cross-check: the test `Analytical_engine_and_monte_carlo_agree` requires every
predicted probability (stats, totals, each ability, passive, disorder and part outcome) to lie within 5 standard errors
of 400 000 simulated kittens. On the supplied save 1 000 000 kittens of Krimbalina × Seger take about 1 s and differ by
at most 0.09 percentage points.

### 15. Room stats and Stimulation from furniture (Phase 6)

| | |
|---|---|
| **Formula** | For each room: stat = Σ of that stat over the furniture placed in the room (`data/furniture_effects.gon`: Appeal, Comfort, Stimulation, Health, Evolution). Comfort additionally −1 per cat above 4 in the room. Appeal is summed over the whole house. Furniture with an empty room is in storage and counts nowhere. A piece with `BreedSuppression` (e.g. the chastity idol) marks the room as suppressing breeding. |
| **Inputs** | Furniture placements and cat rooms from the save; furniture definitions from the user's own `resources.gpak`. |
| **Output** | `RoomStats` per room; the Breeding Planner picks the room both parents share and fills in its Stimulation; the pair ranking uses it per pair. |
| **Status** | **ESTIMATED** (plain sum; crowding from the wiki, DOCUMENTED). Rare furniture can have higher values and cannot be recognised in the save, so the result is a lower bound when a piece may be rare; unknown furniture ids and unexpected flags are listed, never counted as 0. The room Evolution stat ("Mutation" in the game) affects overnight mutations, not breeding. On the supplied save (day 27): left room (`Floor1_Large`) Stimulation 4, Comfort 0 (8 cats); Attic Stimulation 2, Comfort −3 (7 cats); house Appeal 1. |

### 16. Number of mutated part groups and the cap of 10

| | |
|---|---|
| **Formula** | After the symmetry step there are 10 part groups (body, head, tail, mouth, fur and five left/right pairs). Each group is a mutation with the chance from §11. The distribution of the count is the convolution of these Bernoulli trials, summed over the 12 reroll outcomes (none, or one of 11 choices) and over the inbreeding-defect outcomes (§12), which replace a mutation in the hit group. Because there are only 10 groups, at most 10 inherited mutations follow from the rules themselves; above 90 % inbreeding two groups can be defects. |
| **Status** | **ESTIMATED** (derived from the DOCUMENTED steps). Exact enumeration; checked against Monte Carlo (test `Mutated_groups_and_disorders_agree_with_monte_carlo`). The wiki confirms the cap of 10 inherited mutations (one per group) and up to 12 mutations or defects above 90 % inbreeding (§12). |

### 17. Checking the Stimulation rule against the save

Room values of the past are not stored, so a single save cannot test Stimulation. `StimulationEvidence` (and
`catmanager-diag stimcheck <saves>`) orders several saves by day; a kitten that appears between two saves is used only
when both parents were in the same room in the earlier save, whose furniture gives S. It then counts how often the kitten
took the higher stat and the mutation over an ordinary part, and compares this with the rule and with 50 %
(z score and log likelihood ratio).

On the 19 supplied saves (backups and current, days 0–27): 5 kittens qualified, all from the left room (`Floor1_Large`) with S = 1;
15 were skipped (mostly a parent on an adventure or in no room). Higher stat taken 13 of 22 (rule 11.1 ± 2.3, z +0.83);
mutation taken 10 of 17 (rule 8.5 ± 2.1, z +0.71); ln LR ≈ 0. **Consistent with the rule but uninformative**: at S ≈ 1
the rule and 50 % predict almost the same. Saves from a room with high Stimulation are needed to test it; status stays
DOCUMENTED.

### Not modelled

Mating chance (compatibility, Comfort, libido, sexuality), kitten sex, voice, fur palette, which exact part a reroll
produces (only its kind), rare furniture bonuses, and the Appeal effect on strays. Same-sex pairs are shown with a
warning: the wiki states they produce no kitten.

### Tests

`tests/CatManager.Tests/InheritanceTests.cs` (28 tests): every formula against the wiki's numbers and thresholds, stat
expectation and target chance, total-stat convolution, ability parent choice and duplicates, Skill Share rules,
independent disorders, pair symmetry, outcome sums, analytical vs Monte Carlo agreement, cancellation, and the real-save
stat check.

`RoomAndPoolTests.cs`: room sums, crowding, storage, unknown furniture, suppression, the real-save rooms, the disorder pool
(duplicates, no double count, no roll after two inherited disorders), reroll kind, the mutation cap and Monte Carlo
agreement for mutated groups, and the Stimulation evidence on synthetic saves. `AnalyticsTests.cs`: overview counts,
litters, filtering, histograms, founder contributions and gene diversity, role scores and weights, pair ranking
(normalisation, skipping without Stimulation, same-sex, cancellation, role fit).

## Analytics (Phase 6)

These are calculations on the colony, not game mechanics; weights are the user's, and their defaults are subjective.

### 18. Colony statistics

Counts, averages and histograms over the cats in the filter (generation range, status, sex, class). A litter is the
kittens of one parent pair born on the same day. Inbreeding uses the game's stored coefficient. Diversity of the living
cats: founder contribution p_f = mean over cats of the founder's expected gene share (½ per generation, summed over
paths); effective number of founders f_e = 1 / Σ p_f²; gene diversity = 1 − mean kinship (φ over all ordered pairs,
self included); the share of genes from unrecorded parents is reported separately. Data the save does not hold (expedition
history, most causes of death, past room values) is listed as unavailable, never estimated.
**Status: VERIFIED** as mathematics (standard population-genetics measures computed on save data; tests in
`AnalyticsTests.cs`). They are not game mechanics.

### 19. Role scores

score = 100 · Σ wᵢ·cᵢ / Σ wᵢ, with components cᵢ ∈ [0, 1]: each stat as (effective − min) / (max − min) over the
compared cats (effective = base + mutation stat modifiers); class fit 1 if the collar is one of the role's classes, else 0;
"no disorders" = 0.5ⁿ for n disorders. Starting weights (Tank: CON 35, STR 25, SPD 10, other stats 2.5 each, class 10,
no disorders 10, and similar for Fighter, Hunter / Archer, Cleric / Healer, Mage, Thief) are **subjective** and editable.
The score is relative to the compared cats, not a game value. **Status: ESTIMATED** (subjective weights; the
arithmetic is tested in `AnalyticsTests.cs`).

### 20. Pair ranking

For every eligible pair (living only and opposite sex by default; Stimulation from the shared room, or a value the user
enters for pairs in different rooms, otherwise the pair is skipped and counted) the full prediction of §7–§16 is made.
Each objective's raw value (expected stat or total, role-weighted expected stats, chance to keep a mutation or inherit a
passive or ability, expected mutated groups, offspring inbreeding, any-disorder chance, expected birth defects) is
scaled to 0–1 between the worst and best pair of the run (inverted where lower is better; 1 when all pairs are equal).
score = 100 · Σ wₖ·nₖ / Σ wₖ. "Keep a mutation" combines the part groups that carry it as independent events
(**ESTIMATED**). The explanation lists every objective's raw value, scaled value and weight. Scores compare pairs within
one run; they are not an objectively best choice. **Status: ESTIMATED** (subjective weights on top of the labelled
predictions of §7–§16).

### 21. Class Advisor: best cats and best pairs for a class

| | |
|---|---|
| **Formula** | Class score = Σ wₖ·statₖ / Σ wₖ, in stat units. Starting weight wₖ = max(0, collar bonus of k) + 1 if the class offers k on level-up, read from the user's own `data/classes/classes.gon` and `advanced_classes.gon` (`stat_mods`, `levelup_stats`); e.g. Tank: CON 5, STR 1, SPD 1. Cats: stat = base + the stat changes of the cat's mutations; the three highest scores are shown. Kittens: the exact distribution of the score of the inherited base stats (each stat from one parent, §7, independently: at most 2⁷ combinations). A kitten is suitable if its score is at least T (default: the base score of the third best cat, i.e. it would join today's top 3) and, if required, it has no disorder: P = P(score ≥ T) · (1 − P(any disorder)), exact because disorders are separate rolls (§10). Pairs are ordered by P, then expected score, then lower inbreeding. |
| **Status** | Game data read as-is (**VERIFIED** as data). Using these fields as stat weights is an **ESTIMATE**: the data says which stats a class is built around, not how much each is worth in combat; the user can change the weights. Inheritance itself is DOCUMENTED (§7, §10). Not included: stat changes of the kitten's own mutations, class abilities and the collar (chosen by the player). |
| **Tests** | `ClassAdvisorTests.cs`: reading class files, starting weights, cat ranking, default threshold, exact distribution against a hand enumeration, the disorder factor, agreement with 200 000 simulated kittens, pair order and skipping pairs without a known Stimulation. |

### 22. Keep or give away

| | |
|---|---|
| **Breeding value** | In stat points: ⅔·litter + ⅓·total + rare − age. *Litter*: the mean value (§31) of the cat's two best litters with the cats that live here, close relatives left out; with no partner its own total − 3. *Total*: its seven base stats added up, as the player's goal values them (§32). *Rare*: 1 for a mutation (not a birth defect) no other living cat has, 0.5 when one other has it; 0.1 for a passive nobody else has, since a kitten inherits a passive only by a small chance (§9). *Age*: middle-aged 0.5, old 3. |
| **Places** | The number of cats to keep is the player's (Settings), else four for each room with furniture or cats: every cat above four costs the room 1 Comfort (§15). |
| **Verdict** | Always kept: favourites, the cats of the best breeding pairs (§28), and the best cat by class score (§21) for each class the player wants (§32; a Cleric and a Tank until the player chooses), among the cats that have the class or can still take it. The other places go to the highest values. Every cat without a place is given away; the only carrier of a mutation is then "consider", and so is a cat with a place that is no stronger than a stray (total at most 35) while the colony has a cat of 38 or more. |
| **Strays** | A cat in the house without a room is a stray that leaves the next day. It counts for no other cat's value, and is worth taking in when it wins a place. |
| **Who takes a cat** | Tink: kittens (one day old). Baby Jack: injured cats. Dr. Beanies: cats with a mutation, birth defect or disorder (parasites are not read). Butch: retired cats that reached the act and chapter on his next step (`required_act`, `required_chapter`). Frank: retired cats. Tracy: cats at least `required_age` days old (5). The Organ Grinder collects dead cats himself. Only cats in the house can be sent. The suggested character takes the cat now and needs the fewest cats to its next reward. |
| **Progress** | Cats sent: the cats' departure flags (`DonatedTo*`). Next reward and whether a character takes cats: `files/npc_progress` (SAVE_FORMAT.md §7a) with `data/npc_favor_unlocks.gon`, one favor per cat. |
| **Status** | Value and verdict: **ESTIMATED**, the app's own judgement, not a game rule. Until 0.16.0 the verdict was a fixed share of the colony (the last quarter given away) and a rare passive outweighed the stats; it then disagreed with the advice worked out by hand for several cats of one campaign. Who takes which cats: **DOCUMENTED** (game dialogue, `npc_favor_unlocks.gon`, the wiki), consistent with our save: every cat sent to Jack was injured, every cat sent to Butch and Frank retired. Favor progress: **TESTED** (the counts in `npc_progress` equal the cats sent to each character in our save). |
| **Tests** | `KeepOrGiveTests.cs`: each character's rule, the places and who keeps one regardless, "Outclassed", reading `npc_progress`; `BreedingAdvisorTests.cs`: the best pairs are always kept, and (game installed) the favor table and save progress matching the cats sent. |

### 23. Team Builder: a team and a class for each cat

| | |
|---|---|
| **Formula** | Candidates: collarless cats in the house that are not retired (§21) and not kittens (at most 1 day old), minus any the user leaves home (optionally the cats §22 suggests keeping). Classes: the ones the user ticks as unlocked. A team has at most 4 cats and each class at most once. Score of a team = Σ score of each cat in its class = class score (§21: weighted mean of stats with mutation changes, weights from the game's class data) + ability bonus. Ability bonus of a cat for class C = 1.5 × (its active abilities whose `class` in the game data is C; an upgraded "+" ability without its own class takes its base ability's) + 1.5 × (its passives of class C, disorders excluded) + 0.5 × (its active abilities of another class whose effect suits C's team role, §24: a heal for Cleric, a defence for Tank, Fighter, Butcher or Monk, a ranged or magic attack for Hunter, Mage, Psychic or Monk). A collarless cat that inherited Cleric spells thus leans towards Cleric. The bonus can be turned off ("Weigh the cats' abilities"). The best team maximises this sum, found exactly by dynamic programming over the cats with the set of classes used as state, keeping the 3 best partial teams per state; the 2nd and 3rd best teams are the alternatives. Each member shows its place among all candidates for its class and the better ones the team uses elsewhere. |
| **Kittens** | A cat at most 1 day old (today − birthday ≤ 1) is a kitten and is not sent. **TESTED** by player observation (20 Dec 2026): a cat 1 day old is still a kitten and cannot go on an adventure. **DOCUMENTED**: Tink takes kittens 1 day old (§22). Not checked: that every cat 2 days old can go. A cat of unknown age (no current day) is not excluded. |
| **Game rules used** | 4 cats per adventure (the game asks before embarking with fewer: `POPUP_TRY_EMBARK_LESS_THAN_4`); one collar per class on the collar screen unless a Blank Collar adds one more (`SHOP_BLANKCOLLAR_DESC`); Medic, Thief and the advanced classes are unlocked by completing chapters (`data/adventure_progression_unlocks.gon`). **DOCUMENTED** from the game's own text and data. |
| **Status** | The class score as a measure of how good a cat is in a class: **ESTIMATED** (§21). The ability bonus and its weights: **ESTIMATED**. The wiki (Classes, last edited 18 Dec 2026) says a class decides which abilities are offered after fights and that a Skill Stone makes spells of the cat's own class cost 1 mana less, so a class ability builds on its own class; it does not say an ability works better with the matching collar, nor what it is worth against a stat point. Which classes are unlocked is not read from the save (the user ticks them). Not weighed: items, Blank Collar duplicates, and how classes work together in battle. |
| **Tests** | `TeamPlannerTests.cs`: the best sum beats giving each cat its best class first, kittens (0 and 1 day old) left out, each class once, only collarless cats at home, only ticked classes, alternatives in order, leaving breeders home, no team without cats or classes, a cat with Cleric abilities taking Cleric over its best stat class (and not when the bonus is off), the bonus parts (upgrades, passives, role matches; disorders and other classes add nothing), the note about another class's abilities, and the real save. |

### 23a. The Adventure Team: health and what the team can do

| | |
|---|---|
| **Formula** | With "Weigh the cats' abilities" on, a team's score = Σ (class score with ability bonus, §23) + Σ toughness (§26, Cat on the route: CON under or over 6, passives that keep the cat alive) + 12 × the average share of answers over the fights (§26a). The fights are the bosses and minibosses that can be met in every area the save has unlocked, weighted by their chance within their area and × 1.5 for a boss. With the option off, §23 from stats alone. |
| **Unlike Path Guide** | No route is known, so the worst prepared fight does not count extra, and what single enemies are immune to is not subtracted. With no unlocked area in the save, only §23 and toughness count. |
| **What helps in most fights** | Healing, Cleanse, a front line, ranged damage, area damage, and stun/sleep/Freeze/Slow: in how many of the fights each is among the needs of §26a, and which cat in the team has it, else the chance that a class is offered it. |
| **Search** | As in §26 (Team): from the best teams of §23, swapping cats and classes while the sum rises. The alternatives are the next best teams the search saw. |
| **Roles** | An ability that hits from afar (its reach, §26a) now suits a ranged class, and a heal a cat can only give itself no longer suits a healer. The same rule decides the roles in House Boss (§24). |
| **Status** | Enemies, areas, abilities: **VERIFIED** as read. The wiki's advice: **DOCUMENTED**. Weights and the team: **ESTIMATED**. It shows preparation, not a chance of winning. Not weighed: items, common enemies, levels, difficulty. |
| **Tests** | `FightPlanTests.cs`: answers before slightly better stats, stats alone when the option is off, warnings, no unlocked areas, roles from reach. `PhoneTeamTests.cs`: the phone gives the same teams, points, answers and warnings as the desktop. |

### 24. House Boss: the best team of four retired cats

| | |
|---|---|
| **Formula** | Candidates: living retired cats in the house (`Retired` status bit, listed in `house_state`, not dead) that are not Super Retired. **Fight stat** per stat k = current value as stored in the save (inherited + levelling + injuries) + Σ stat change of the cat's mutations + the stat change of its collar (game data). **Own score** = Σ of the seven fight stats + 1.5 × active abilities + 1.5 × upgraded ("+") active abilities + 2 × passives + 1 × passive levels above 1 − 2 × disorders. **Team score** = Σ own scores + 5 × number of roles covered by at least one member + 100 × the share of the boss's health the team takes off in ten turns (§27; 400 health when no boss is chosen). Roles: *front line* (Tank, Fighter, Butcher, Monk, or a cat with a defence ability), *healer* (Cleric, or a healing ability), *ranged damage* (Hunter, Mage, Psychic, Monk, or a ranged or magic attack). The team is the best of every combination of 4 cats from a pool of at most 28 (the 22 highest own scores plus the 2 best not-yet-included cats per role, so a needed specialist is never cut). Ties: the earlier combination in own-score order. Reserves: the 4 highest own scores outside the team. A member that §22 suggests keeping for breeding gets a warning; a member that is the team's only cover for a role says so. The team score of simply the 4 highest own scores is shown for comparison. With "Weigh abilities and class mix" off, own score = fight stats only and no role bonus. |
| **What an ability does** | Read from the game data (`data/abilities/*.gon`) for the ability and every block up its `variant_of` chain: `meta.type_icon` (the game's own category: attack/melee → damage, ranged/magic → ranged damage, heal, defense, buff, debuff, movement, spawn), a positive `heal` (or a heal formula) → heal, a non-zero `damage` → damage. An upgraded ability is one with `variant_of` (shown with "+" in the game). **VERIFIED** against the game data (test reads RangedHeal, RangedHeal2 and Dash). Many base abilities have no `type_icon`, so the ranged role also comes from the ability's reach (its own or its template's, §26a), and a heal the cat can only give itself gives no healer role. The points against a chosen boss (§25) still use the type_icon alone. |
| **Game rules used** | On the day a House Boss arrives the player picks a group of cats from the house, retired cats included; a lost fight kills every cat in it and destroys their items; the tips speak of four retired cats, high-level ones preferred (wiki: House Boss, last edited 25 Nov 2026; Butch's dialogue). Class roles: the wiki's class descriptions (Classes, last edited 18 Dec 2026): Tank "absorbing damage", Fighter "melee attacks", Cleric "keeping your team alive", Hunter "hitting things from a distance", Mage spells, Psychic "from afar", Monk ranged and melee stances, Butcher melee. Up to 4 active abilities and 2 passives; actives upgrade at level 6, passives at levels 7 and 9 (wiki: Abilities). **DOCUMENTED**. The game does not pick the cats itself. |
| **Super Retired** | A cat whose `house_boss_kills` list is not empty fought a house boss and won; it cannot defend the house again but can still breed. Rule: Butch's dialogue after the first house boss (`NPC_BUTCH_BUTCH_FIRST_HOUSE_BOSS_BEAT_4`..`7`), **DOCUMENTED**. Save field: **TESTED** on one campaign, empty for every cat in each backup before the Guillotina fight (days 34–40) and `[0]` for exactly the four cats that won it on day 41. Not seen: a second boss, or what a lost fight leaves (every cat in it dies). |
| **Status** | The weights (1.5, 1.5, 2, 1, 2, 5 per role and 100 for damage) and the choice of the three roles: **ESTIMATED**. The wiki gives no party-composition advice, so the role bonus is a judgement, labelled as such in the app. Not weighed: what each ability is worth beyond its category, items, buff/debuff synergies and the boss itself. Super Retired cats are left out (see the Super Retired row). |
| **Tests** | `TeamPlannerTests.cs`: fight stats with levelling, injuries and collar (not-retired and dead cats left out; Super Retired cats left out and counted; ties to the higher level); ability points (actives, upgrades, passives, passive levels, disorders, unknown ids); a Cleric and a Hunter beat the 3rd and 4th Fighter (163 vs 159 and 162) while stats-only picks the four Fighters; a role from a healing ability; breeder warning; no retired cats; ability functions from the real game data; the real save. |

### 25. House Boss: the best team against a chosen boss

| | |
|---|---|
| **Formula** | As §24, with one boss chosen from the nine fights in `data/house_boss_info.gon`. **Own score** = §24 own score + **boss points**. Boss points = Σ (w_k − 1) × fight stat k over the boss's stat weights + Σ over the boss's counters that match. A counter is an *element* (an active ability whose damage `elements` contain it), an *effect* (an active ability whose `effects` apply it), *knockback* (an active ability with a positive `knockback`), a *function* (§24), a *class* (the cat's collar), an *ability* (an active ability with that id or upgrading it) or a *passive* (a passive or disorder with that id). Ability counters score their points once per matching ability, at most 2; class and passive counters once. A negative element counter (an immunity) only counts abilities that do damage. **Team score** = Σ own scores + Σ role bonus, where a role is worth the boss's role weight if it has one, else 5. Same search, pool and reserves as §24. |
| **Elements, effects and knockback** | Read from the game data for the ability and its `variant_of` chain: every `elements [..]` or `element ..` value, every key of an `effects { }` block, and a positive `knockback`. **VERIFIED** against the game data (tests read Fireball: Fire, Burn; Surf: Water, knockback). |
| **The bosses and their counters** | Guillotina (SPD ×1.5; knockback +2, Water +2, Ice +2, Freeze +2, Immobile +2, Petrify +2, Poison +2, Fire −1, summons −1; wiki: Guillotina, 2 Dec 2026). Guillotina 2 (ranged attacks +1, Stun +1; wiki: Guillotina 2, 2 Dec 2026). Guillotina 3 (Butcher +3, Cleanse +2, knockback +2, Immobile +2, Bear Trap +2, Grapple +2, Stun +1, Freeze +1, Holy damage −2; healer worth 8; wiki: Guillotina 3, 9 Dec 2026). Pyrophina (Water +3, Earth +2, Mountain Form +4, Cleanse +1, Fire damage −3, Burn −2, knockback −1; wiki: Pyrophina, 2 Dec 2026; fire and knockback immunity also in `data/characters/kaijus.gon`). Zaratana (Eat Rock +4, Butcher +3, Tank +1; wiki: Zaratana, 8 Dec 2026). Pyrophina vs Zaratana (Tank +2, Shield +1, Cleanse +2, Water +2, Butcher +2, Mountain Form +3, Soul Link +2; healer worth 10, front line 8; wiki: Pyrophina vs Zaratana, 2 Dec 2026). C-800 (CON ×1.5; Electric +2, Poison +2, Bleed +2, Thorns +2, DivineShield +2, Hack +3; wiki: C-800, 2 Dec 2026). C-1000 (Electric +2, Fear +2, Hard Head +4, Bullseye (HawkEye) +2, Backflip +2, Stinky +2; wiki: C-1000, 2 Dec 2026). Hitler III (Thief +3, Crushinator +3, Stun +1; wiki: Hitler III, read 20 Dec 2026). |
| **Any boss** | `HouseBosses.Any`: no counters, no extra weights, so the team is the plain HouseDefence suggestion. TESTED (same team and score as no boss). |
| **Coming boss** | Read from the save (`next_house_boss`, `house_boss_countdown`; SAVE_FORMAT.md §2), **TESTED** on 18 saves of one campaign. The arrival day is today + the days left: **ESTIMATED** (the wiki says a counter shows the days left and gives a week to prepare, but not exactly when it ticks). The boss card switches to the coming boss when a save names one. |
| **Preparation tips** | `HouseBossTips`: the time left (save), too few retired cats, a missing role or nothing that helps in the suggested team (the suggestion), the three strongest counters and two worst things to avoid (the boss profile), and the wiki's general rules (losing kills the cats and destroys their items; Loot Corpse and The Box are off; a win gives a quest item and refills food). Advice, not mechanics. |
| **Portraits** | Each fight shows the game's own portrait of its boss from `swfs/portraits.swf` in the user's installation, drawn in memory and never saved (Guillotina1Portrait, Guillotina2HeadPortrait, Guillotina3BodyPortrait, PyrophinaPortrait, ZaratanaPortrait, both for the kaiju fight, Terminator1Portrait, Terminator2Portrait, HitlerPortrait). **VERIFIED**: a test checks each exists. |
| **Status** | What helps and hurts against each boss: **DOCUMENTED** (the boss's wiki page). The boss list: **VERIFIED** (game data; a test compares it). The points, stat weights and role weights: **ESTIMATED** (the wiki gives tips, not numbers). Health is the wiki's Normal-difficulty value, shown only. Not weighed: items, difficulty, and tips the data cannot see (e.g. Water tiles from items, the order to attack in). Effects with other names than the ones listed (e.g. Grapple applies Grappled, not Immobile) are only caught where an ability counter names them. |
| **Tests** | `TeamPlannerTests.cs`: against Pyrophina fire damage counts against at most twice and a fire heal not at all, while water, Mountain Form and the knockback immunity count; Zaratana puts the Eat Rock cat first (52 points); C-800 weighs CON 1.5×; Pyrophina vs Zaratana's healer is worth 10; nine profiles with sources; with the game installed, the profiles match `house_boss_info.gon` and every named ability, passive and class exists. |

### 26. Path Guide: the team for a chosen route

| | |
|---|---|
| **Areas and routes** | The chapters, their order, acts and names come from `data/chapter_id_enum.gon`; each chapter's exits from the `exit` nodes of `data/maps/<chapter>.gon` (`next_map`), hidden exits included when they lead to a chapter of the same act (that is how The Caves and The Boneyard reach Meat World). Exits to another act (the Alley's hidden exits to Act 2 and 3) are left out. A route is a path from an act's first chapter. **VERIFIED** against the game files. |
| **Unlocked areas** | Read from the save's `properties` table: the flags the game itself lists in `chapter_id_enum.gon` (`pause_menu_completion_hints.map_areas`), e.g. `mapflag_SewersUnlocked`, `mapflag_MeatWorldUnlockedFull`; the Alley counts as unlocked once `departed_first_real_adventure` is set. A flag counts when its value is non-zero or non-empty (SAVE_FORMAT.md §2a). **TESTED** on a day-41 save: Alley, Sewers, Junkyard, Caves, Boneyard, Desert, Crater, Bunker, Moon; the others locked, as in the game. Only routes through unlocked chapters can be chosen. |
| **Bosses and minibosses** | A chapter's `bosses { }` and `minibosses { }` blocks name its fights (or `levels/<folder>/boss/` when there is no bosses block). Each fight's enemies are read from its level files: a .lvl starts with `u32 version, u32 width, u32 height`, spawns are records `u16 x, u16 y, u32 spawn id`; spawn ids map to characters in `data/spawns.gon`, and editor categories 8–11 (minibosses, cat minibosses, bosses, nemesis) are the fight's own enemies. The main enemy is the boss category first, then the most health. A fight is named after two enemies when the second has at least half the main one's health (Chubs & Nubs). **TESTED**: every boss and miniboss level of game 1.1 gives the expected enemies (Boris in The Sewers, Spinnerette in The Caves, Big Slime on the Caves miniboss levels). |
| **Who can be met** | A chapter ends with one boss from its `bosses` pool and has one miniboss fight (the `miniboss` node of `data/maps/standard_nodes.gon`) from its `minibosses` pool. Some fights join their pool only once unlocked: the blocks of `data/adventure_progression_unlocks.gon` with `unlock_boss` (Queen Hippo: complete the Alley 3 times; Gambit, Rat King, Bumblefoot, Infested Pair: complete their area once; Arthur, the Jester miniboss: the Jester class, complete The Rift). The save lists the unlocked ones (`files/unlocks`, list 4; SAVE_FORMAT.md §7b) and counts the progress (`sfunlockcounter_<unlock id>`). Fight names are the game's (`data/boss_cutscene_info.gon`). **VERIFIED** against the game files and the save, and the same as the wiki: Bosses (2 Dec 2026: two bosses in each starting chapter, one elsewhere), Minibosses (3 Dec 2026: chapter 1 four minibosses plus Arthur, chapter 2 two, chapter 3 one, chapter 4 none) and the area pages (20 Dec 2026: the unlock conditions above). A test checks every chapter against these counts and the eight gated fights. |
| **Chance** | Chance of a fight = 1 / the fights of its pool that can be met (unlocked, or not gated); 0 for a gated fight the save has not unlocked. **ESTIMATED**: the split is even because the game data gives no weights and the wiki only says the pick is random. Not modelled: the Sewers' Flushmaster is replaced by Frostbiter in snow or blizzard (wiki, The Sewers); the first visit to the Desert, Sewers, Bunker and Crater always brings the fight that is not gated (the comments in adventure_progression_unlocks.gon say the gate exists to ensure that). |
| **Fight details** | Clicking a fight shows each enemy: health, size, tag, its passives with the game's tooltip text (`data/keyword_tooltips.gon`: name, `tooltip_stacks` with the value put in, `tooltip_stackless`, aliases), each ability with its description when the game has one and its damage elements, the statuses it applies and knockback, and the statuses with their tooltips. **VERIFIED** as read. Passives without a tooltip (internal AI flags such as BossRewards) are not shown. |
| **Who it is** | The game's own description of each enemy (`graphics.tooltip` in `data/characters`, e.g. ENEMY_GAMBIT_DESC; `{buddyname}` shown as "one of your cats") and the first line the boss says before the fight (`quotes` in `data/boss_cutscene_info.gon`, by encounter id, or the main enemy's id for a chapter's unnamed boss). **VERIFIED** as read; every one of the 52 fights has a description (test). |
| **Weaknesses** | Two kinds, shown apart. *From its traits* (**VERIFIED** as read): Undead → Holy hurts it; `ElementWeakness`; `ElementImmune` and `TileElementDamageImmunity` (Creep left out: it only means the creep tiles do not hurt it); `StatusImmunity`; `StunImmunity`, `CCImmunity`, `DebuffImmunity`, `GoopImmunity`; Brace n (takes n less from each hit); Thorns; `ChanceToBackflip`. *Weaknesses and dangers* (**DOCUMENTED**): per fight, what works against it and what to watch out for, summarized in the app's own words from its page on mewgenics.wiki.gg, read 21 Dec 2026, with the page's last-edited date (2–20 Dec 2026) shown with it (`EnemyNotes.cs`). It is players' advice and is labelled so; what an ability or passive can answer is used in the choice of team (§26a). A test checks every fight has a note and every note names a fight the game has. |
| **Icons** | Abilities: the game's icon (`swfs/ability_icons.swf` AbilityIcon) by the ability's id, else by the id before an underscore (BearTrap_Enemy → BearTrap), else the cats' ability of the same name, else the icon of the first status it applies; passives and statuses: the status icon the keyword names (`icon_frame` → ui.swf StatusIcon), else the passive icon. Most boss moves and the common statuses (Poison, Burn, Stun, …) have none in the data (the game picks those in its code), so a plain symbol stands in: ⚔ a damaging move, ✦ another move, ◆ a passive, ● a status. |
| **Enemy traits** | From `data/characters/*.gon`: health, size, passives (`Undead`, `Brace n`, `ElementImmune x`, `ElementWeakness x`, `StatusImmunity x`, `StunImmunity`, `CCImmunity`, `DebuffImmunity`, `Thorns`, `Trample`, `SpawnThingOnDamage`, …) and abilities, whose `effects` (statuses) come from the same ability data as §25. **VERIFIED** as read. |
| **Route profile** | The counters a cat can *lose* points on (as in §25), with weight w = the fight's chance × (1 for the main enemy, 0.5 for others): immune to an element → that element −1.5w; immune to a status, stuns, crowd control or debuffs → −1w on it; what the fight's wiki page says is useless there → minus as well. Also the stat emphasis: Brace n → STR and INT +0.02·n·w; summoners → SPD +0.03w. Capped at ±2.5 per counter and 0.3 per stat. What *helps* is not averaged over the route but asked per fight, see §26a. **ESTIMATED**: the traits are the game's; the numbers are this app's. |
| **Cat on the route** | Route points = the lost points above + Σ emphasis_k × (stat_k − 5) + toughness. Toughness uses CON in the class (Constitution × 4 = max health, wiki Stats page, 11 Dec 2026, **DOCUMENTED**): −0.7 per point under 6, +0.2 per point over 6 (at most 4 points), +0.5 per passive that keeps the cat alive (Shield, Brace, dodge, health; at most two). They are added to the §23 class score (with abilities when that option is on). The toughness numbers are **ESTIMATED**; the reason for them is that on one campaign most of the cats that died on adventures had CON 4–6 (a small sample). |
| **Team** | The team with the highest Σ (class score + route points) + fight points (§26a). §23's search gives the first teams; from each of them, and from one greedy team, the search swaps one cat/class at a time, or two cats' classes, as long as the sum rises (among the 160 best cat/class choices). A test compares it with every possible team on ten small colonies; on a large colony the best team is likely but not guaranteed. |
| **Warnings** | Above the team: fewer cats than the team size; no more cats able to go than places (then the guide only chooses classes); cats with CON under 5 in their class; and up to three fights the team is under half prepared for, bosses first, with what is missing. |
| **Other roles and cats** | Every ticked class, the ones the route needs most first (relevance: its role needs and whether it has abilities with the route's counters, from the catalog's abilities), with up to three cats outside the team, shown with class score + route points (as on the team's cards) and ordered by that plus the fight points the cat gives alone. |
| **Status** | Areas, exits, fights, enemies and unlock flags: **VERIFIED** / **TESTED** as above. Chances, counters, weights and the team: **ESTIMATED**. Not weighed: items, events, the common enemies, difficulty and the order of fights within a chapter. |
| **Tests** | `PathGuideTests.cs`: routes only through unlocked chapters, gated fights at 0 % until the save unlocks them, unlock blocks read as gates, keyword values filled in, the pools and gates of the real game against the wiki, clicking the last chapter keeps the chosen branch, the default route, the even chance split, Undead → Holy, fire immunity, Brace → STR, boss health, level spawn scanning; with the game installed, every chapter's fights resolve to enemies and the real save gives an unlocked default route. `TeamPlannerTests.cs` covers the class search. |

### 26a. Path Guide: the team against each fight

| | |
|---|---|
| **What helps in a fight** | *From the enemies' data*: Undead → Holy (weight 1); an element weakness → that element (1); harmful statuses its abilities apply → Cleanse (0.4 + 0.2 per status, at most 1); Large or Trample → a front line (0.7); summons → area or ranged damage (0.6); Thorns → ranged damage (0.5); every fight → healing (0.8 boss, 0.5 miniboss). *From the wiki*: the advice in the fight's note (§26 Weaknesses) that an ability or a passive can answer, weight 1 (`WikiNeeds`). The traits are **VERIFIED** as read, the wiki advice is **DOCUMENTED**, the weights are **ESTIMATED**. |
| **What a cat brings** | Its own abilities and passives, from the game data: elements, statuses they apply, knockback, summons, heal, defence, and reach and area. Reach and area are often only in the ability's template (`data/ability_templates`), which is read too: 35 of the Hunter's 60 abilities hit from afar. For a line, as in every plain melee attack, `max_aoe` is the length, and for a straight shot the reach, so neither is area damage by itself. A heal that is Holy (Booster) is no Holy damage. Raising the dead (Reanimate, Infected) counts as summons. A status or a heal an ability can only give the cat itself (Cat Nap's sleep, Soothing Glow's heal) does not count. A passive's level is respected; a cat immune to a status the fight applies counts as a part of a Cleanse. **VERIFIED** as read (test on the real game). |
| **What a class brings** | *For certain*: its basic attack (`attack_pool`; the Tinkerer also throws its crafted weapon), so a Necromancer, Hunter, Mage, Thief, Psychic or Tinkerer hits from afar and the Cleric's attack is Holy and heals allies (the Druid's song, 1 health, does not count as a healer), and a front line for a front-line class. *By chance*: 1 − Π (1 − s) over one ability from the class's starter list (`starter_abilities`), one passive (`passive_pool`) and one ability from the whole class (`ability_pool`) at a level-up; s = the share of the list that answers. The Jester, without a starter list, draws from its pool and has one of nine basic attacks. The lists: **VERIFIED** as read. That a cat gets one starter ability and one class passive with the collar: **TESTED**, all 84 cats with such a class in one campaign's saves (days 36–51). That all in a list are as likely, and one level-up before the boss: **ESTIMATED**. |
| **Damage** | Every fight also asks for damage, weight 2: the share of its health the team takes off in five turns, with the enemy's Brace and the chosen difficulty's health counted (§27, §29). It adds up over the cats. **ESTIMATED**. |
| **Fight points** | Coverage of a need = 1 − Π (1 − coverage by each cat), so a second cat with the same answer adds nothing when the first is sure. A fight's share = Σ weight × coverage / Σ weight. Points = 12 × the average share (weight: the fight's chance, × 1.5 for a boss, × 1.15 to 1.45 for an enemy with 1 to 3 or more extra turns a round) + 6 × the lowest share, so one hopeless boss costs more than a small gain elsewhere. **ESTIMATED**. |
| **What it is not** | A share is how many of the known answers the team has, **not a chance of winning**. Not weighed: levels, items, events, common enemies, elite traits, the order of the fights and how the player plays. |
| **Tried on real saves** | On copies of one campaign's saves. The player's team of day 51 (Cleric, Tank, Necromancer, Tinkerer; Desert → Crater → Moon), just before the collars: 22 of 40 answers for certain, 16 before basic attacks were counted. With what the collars then gave (among them Purifier, a class passive that cleanses): 30. The team lost to the Man in the Moon at levels 5 to 6; damage was not counted then. With it, that fight comes out as the weakest of the route, before the collars (31 % of the damage) and just before the fight (52 %). This shows what the count sees, not that the team would win. |
| **Tests** | `FightPlanTests.cs`: needs from traits and abilities, answers before slightly better stats, no gain from a double answer, self-only heals and sleeps, the class chance (starter, passive, level-up), basic attacks, plain hits that are no area damage, the search against every team, frail cats and warnings, templates and passive levels; with the game installed, every wiki answer names a real fight and something a cat can have, every class list names real abilities and passives, and every cat with a class in the save got a starter ability and a class passive. |

### 27. Damage per turn (House Boss, Path Guide, Adventure Team)

| | |
|---|---|
| **Formula** | One hit = base + stat bonus. Bonus: STR − 5 (basic melee attacks), ⌊(STR − 5) / 2⌋ (melee abilities), ⌊(DEX − 5) / 2⌋ (ranged attacks), 0 (spells). Against Brace B a hit does max(1, hit − B). Per turn = the best attack that takes the turn's action + the attacks paid with mana, most damage per mana first. Mana over n turns = CHA + (n − 1) × INT. Once per turn, once per fight and a cost that grows with each cast (counted as once per turn) limit the uses. Team = Σ cats. Share = min(1, n × damage per turn / health). n = 10 for House Boss, 5 on an adventure. |
| **Why five turns on an adventure** | **TESTED** on one campaign, from the game's own log (`debug.log`, 27 Dec 2026): the eight bosses and minibosses three teams beat took each cat 4.5 turns on average, from 2 (a thief cat) to 7 (Big Slime, Spinnerette), and in the fights that ended the runs (Boris, Gambit) the first cat fell on its second or third turn. Few fights, one player. House Boss keeps ten: no such fight is in the log. |
| **Input** | Base, hits, mana and limits from the ability, its `variant_of` chain or its template (`damage_instance.damage`, `target.multihit`, `cost`). Fight stats (§24). Health and Brace of the enemies; in a fight with several, those with at least half the health of the biggest (the Moon's hands do not count). House bosses: health on Normal (§25). A cat that does not wear the collar yet: the mean over the class's starter list. |
| **Sources** | Base damage, health and Brace: **VERIFIED** as read. Stat bonuses, mana: **DOCUMENTED** (wiki: Stats, 11 Dec 2026); the rounding is not stated there, but DEX 6 still gave Leech Shot 3 in the game (**TESTED**, one case). Brace: the game's own text and wiki: Brace (Status), 22 Sep 2026. The Moon's Brace comes off when its hands are lured into its face (wiki: The Man in the Moon, 2 Dec 2026); the app assumes half the time, **ESTIMATED**. |
| **Status** | **ESTIMATED**: all mana goes to damage, every attack hits one target, the fight lasts the turns given above. The weights (100 in House Boss, 2 in a fight) are chosen so that damage can outweigh a second healer. |
| **Not counted** | Statuses (Poison, Burn, Bleed), summons, items, weapons, criticals, passives, area damage on several enemies, and about a fifth of the class abilities that do damage (theirs is a formula the app does not read, such as Freeze Ray or Reap). Druids and Necromancers, who fight through summons, come out too low. |
| **Tried on real saves** | One campaign. The four cats that beat Guillotina (400 health): 41 a turn by their final stats. The four the app suggested on day 51, which then lost to Guillotina 2 (500 health): 33. Two fights, so this fits but proves little. With damage counted the app would have swapped one of the two Clerics for a Thief: 39, still low: the hardest hitter among the retired cats (a Fighter, 19 a turn) had been given away around day 43. |
| **Tests** | `DamageEstimateTests.cs`: bonuses, Brace, mana and limits, health, reading from ability, base and template (heals and summons give none), every class's basic attack in the real game. `TeamPlannerTests.cs`: a hard hitter before a second healer. `FightPlanTests.cs`: damage adds up and is measured against health and Brace. |

### 28. Weak teams, and which pair to breed first (Team Builder)

| | |
|---|---|
| **Team strength** | Mean over the team of the seven inherited stats added up. Below 38: "hardly stronger than strays" (red); below 42: "a little stronger" (yellow). Levels, collars and injuries are not counted. |
| **A stray's total** | 35. **TESTED** on one campaign (day 63): 63 of 73 strays had 35, the other ten 36. |
| **Best pairs** | Every two cats in the house that are no kittens, can have kittens together (§31) and have a kinship of at most 0.15 (§6). Order: the value of the litter (§31) at the Stimulation of the room they share, else of the room with the most. Each cat is used once. With the rooms' stats not known the pairs are compared at Stimulation 0 and the text names no Stimulation. |
| **What it is used for** | The best pair is named when the team is weak. The cats of the two best pairs and the favourites stay home by default ("Leave my best breeders at home") and are never suggested for giving away (§22). |
| **Status** | Inheritance: as §7. The limits 38 and 42, two pairs and the order: **ESTIMATED**. The strength is a fact about the cats, **not a chance of winning**: in the campaign it was made from, teams of 35 to 37 both came home and died. |
| **Not weighed** | Abilities, mutations, disorders, age, fertility and whether the two like each other. A house boss that is about to come may need the same cats. |
| **Tried on real saves** | One campaign. Over 63 days the mean total went from 35 (strays) to 36 (bred), the best cat 39, with Stimulation 5 in both rooms on day 63. The older rule for staying home (the better half by breeding value) would have sent a cat of 39 and kept one of 33. |
| **Tests** | `BreedingAdvisorTests.cs`: order of the pairs, kittens, siblings and sexuality left out, favourites, the warning's limits, no warning for a strong team, never given away. `PhoneTeamTests.cs`: the same on the phone. |

### 29. Adventure hazards: difficulty, quick bosses, electricity in water (Path Guide, Adventure Team)

| | |
|---|---|
| **Difficulty** | Health of every boss and miniboss × `boss_health_multiplier`: 1, 1.2, 1.4, 1.6 for Normal, Hard, Crazy, Impossible (`data/difficulties.gon`). From Hard they also get `boss_elite_buffs` = 1, 2, 3 elite traits drawn at random. **VERIFIED** as read; that both hold for minibosses too: **DOCUMENTED** (wiki: Difficulty, 10 Dec 2026), and in the game's log of one Hard run every boss and miniboss was elite. |
| **Chosen, not read** | Where the save keeps the difficulty is **UNKNOWN**, so the player chooses it in the team settings; Normal until then. The higher levels a quest item gives are left out. |
| **Elite traits** | Not counted: which ones a boss gets is not known before the fight. Some lower its health (Shielded, −20 %), others add Brace or damage. The warning says so. |
| **Extra turns** | Turns a round = 1 + `dispersed_bonus_turns` + `evenly_dispersed_bonus_turns` + `round_start_bonus_turns` + `round_end_bonus_turns`, as the enemy starts the fight. **VERIFIED** as read; the log shows the same for Gambit (3) and Boris (4). A fight's weight × (1 + 0.15 per extra turn, at most three): **ESTIMATED**. |
| **Electricity in water** | A warning when the route goes through the Sewers (Adventure Team: when they are unlocked) and a cat has an ability with the Electric element or one that puts it on its weapon (Electrolyze), or its class may start with one. Electricity spreads through water tiles, wet units and metal: **DOCUMENTED** (wiki: Elements). That it hits the player's own cats is **ESTIMATED**: in one Sewers run four of nine knockouts were by the team's own Tinkerer throwing its weapon, but the log does not name the cause. It does not change the team's score. |
| **Tests** | `AdventureHazardsTests.cs`: health and warning by difficulty, turns and their weight, who is warned about and where; with the game installed, the four difficulties, the turns of Boris and Gambit, and Electrolyze. `FightPlanTests.cs`: damage over five turns. |

### 30. Estimated chance on a route (Path Guide)

An estimate from a simplified simulation, **not a guaranteed number**. The app always says so next to it and never shows one exact figure.

| | |
|---|---|
| **What is played** | Every area of the route in order: two common battles, a miniboss, a common battle, the boss. 1000 expeditions for each of three paces (below), with fixed dice, so the same team and route give the same answer. Common battles are drawn from the area's own level files, minibosses and bosses from §26. |
| **A battle** | Each round everybody acts once in random order, an enemy once more per extra turn (§29). A cat hits the enemy with the least health left for its damage a turn (§27, five turns) × 0.5 to 1.5; half of what is left after a kill reaches the next enemy. A cat that can heal does so when somebody is under 60 % health. An enemy hits a random cat, one of a front-line class twice as often. Lost when every cat is down, or after 30 rounds. |
| **Enemies** | Health (else 4 × CON), Brace and turns as read. Damage a turn: the mean of its attacks with readable damage; 5 when it has attacks but none can be read; hits of 100 or more (Crater Maker's Consume, 50 000) are left out, as they are meant to be dodged. One that summons adds an enemy with 5 health a round, up to eight. |
| **Between battles** | Health back: CON up to 5, then 5 + 1 per 2 CON, also for a downed cat; the lowest-level cat still standing levels up; a downed cat loses a point of a random stat. **DOCUMENTED** (wiki: Health, 4 Nov 2026; Battle, 2 Dec 2026; Adventure, 9 Dec 2026; Stats, 11 Dec 2026). A level as 6 % more damage, an injury as 4 % less (CON: one in seven): **ESTIMATED**. |
| **Difficulty** | Health as §29. Of the elite traits only Tough, Damaging and Shielded are played, each drawn one time in 16. |
| **The three paces** | Share of a cat's damage that lands 1.2, 1.2, 1.1; share of enemy turns that hurt, common 0.3, 0.3, 0.4, bosses 0.55, 0.7, 0.85; spread between fights 0.7. Chosen to fit rounds and downed cats in 25 logged fights of three expeditions. **ESTIMATED**. |
| **What is shown** | The lowest and highest of the three, five points wider on both sides, rounded outwards to 5, at least 15 wide, never above 95. The two fights that end most expeditions, and the first area that stops at least half of the teams that reach it as the place to go home before. |
| **Tried on older expeditions** | One campaign, area by area. Seven expeditions the paces were not fitted to: 13 areas, 10 passed (mean estimate 78 %) and 3 lost (33 %); a passed area had the higher estimate in 90 % of the 30 pairs; Brier score 0.110 against 0.178 for always saying the average. The first try gave 0.142: it showed that Consume was counted as a usual hit, which was then corrected, so the test is not wholly independent of the model. With three losses this is a sign, not proof. |
| **Known misses** | The three expeditions the paces were fitted to: no better than guessing (6 areas, Brier 0.247 against 0.222). A Desert team that lost to Gambit got 96 to 100 %, which is why the range shown is widened. A Desert team that got through had 17 to 44 %. |
| **Not in it** | Positions, reach, movement, items, statuses, events, shops, the hard path and its extra battles, champions, weather, most elite traits, abilities gained on the way, how the player plays. The four are simulated with the collars suggested. |
| **Status** | **ESTIMATED**. |
| **Tests** | `ExpeditionForecastTests.cs`: winning, losing, health and levels between battles; stronger teams, weaker bosses and lower difficulty give the better chance; the same question gives the same answer; no forecast without levels; the wording never promises. With the game installed: common battles in every area, and no hit of 100 or more. |

### 31. The value of a litter, and the plan for the day (Today)

| | |
|---|---|
| **Who can pair** | Two cats of different sexes, neither with sexuality above 0.9; or any two cats when one of them is neutral, because the game then ignores sexuality (**DOCUMENTED**: wiki, Breeding, edited 13 Sep 2026). Until 0.16.0 the app wrongly left out a cat that likes only its own sex even with a neutral partner. |
| **Litter value** | Good kitten − 10·trouble. *Good kitten*: μ + 1.54·σ of the sum of the seven stats (§7), at most the best possible sum; 1.54 σ is the mean of the best of ten normal draws. *Trouble*: new birth defect from inbreeding (§12) + 0.15 for each parent with a disorder (§10) + 0.5 for each birth defect of a parent (at most 1 for each) + the disorder chance from inbreeding above its base of 2 % (§10). |
| **Close relatives** | Kinship above 0.15 is never suggested: siblings and parent with child (0.25) are out, half-siblings (0.125) are allowed but pay for the risk. |
| **Rooms** | At most four cats in a room while there are places. For each cat: the mean over its possible partners in the room, as the game picks partners at random there, of max(0.3, litter value − (best value in the colony − 5)), or −15 for a close relative; +2 when its best partner (§28) is there, +0.3 when it need not move. Starting from where the cats live, the best move or swap is made until none helps (colonies over 80 cats at home keep their rooms). |
| **Team** | The Adventure Team (§23a) with the player's classes and difficulty. Cats to give away go only when the team would be short without them. |
| **Food** | Nights ≈ `house_food` / cats at home: one food for each cat and night, **ESTIMATED** from one campaign. |
| **Headline** | The first that applies: a house boss within a day; food for at most one night; a kitten for Tink today; cats to give away; a team that is out; a full team without serious warnings; else stay home and breed. |
| **Status** | Odds: as §7, §10 and §12. The cost of trouble, the weights, the limits and the order: **ESTIMATED**. |
| **Tried on real saves** | One campaign: saves of days 94, 103 and 113, and the cats of days 110 to 113. It agreed on most cats with the advice worked out by hand on those days; a small check, not a proof. |
| **Not weighed** | Charisma, libido, lovers and Comfort in the chance to mate; fertility; what a kitten inherits besides stats. |
| **Tests** | `DayAdvisorTests.cs`: litter value by hand, who can pair, places, siblings apart, strays, food, kittens, and (game installed) one place for each living cat. |

### 32. What the player breeds for (Today)

| | |
|---|---|
| **Goals** | The value of a stat v in the litter value (§31) and in a cat's own value (§22). *Strong*: v. *Classes*: w·v, with w = 0.5 + 3.5·(class weight / sum of the class's weights, §21), so that the seven w add up to 7; with several classes a cat or pair counts by the one it suits best. *Perfect*: 9 for a 7, else 3 + v/2. Expected totals, best totals and risks shown are never changed by the goal. |
| **Best pairs** | *Classes*: first the best pair for each wanted class, then the best of the rest; as many as there are classes, at least two and at most four, each cat once. Otherwise as §28. |
| **Keeping the sevens** | *Perfect*: for each stat, the rarest first, one cat with the highest value there is stays, unless a cat already chosen has it; a resident before a stray, a younger before an old one. The only cat with such a value also stays home from expeditions. A stray that alone has a higher value than every resident is worth taking in. |
| **Chance of the sevens** | Product over the stats where a parent has a 7 of the chance to inherit it (§7). It is the chance to get all sevens the pair can give, not seven sevens. |
| **Limit** | A kitten takes each stat from one parent, never more than the better one. **TESTED**: in one campaign 0 of 1 092 stats of bred cats lay above both parents, and every stat of its 261 cats was from 3 to 7. So a 7 that no cat in the house has can only come with a stray: there 37 of 735 stats were 7 (5 %). That 7 is the top is what has been seen, not read from the game. |
| **Team** | The wanted classes are added to the unlocked ones. Of the teams at most 1 point behind the best, the one with most wanted classes goes. |
| **Status** | Values of the stats, the pairs kept and the 1 point: **ESTIMATED**. |
| **Tests** | `DayAdvisorTests.cs`: a wanted class keeps its best cat, a class changes the best pair, sevens counted and kept, a stray with a missing seven, and (game installed) a full plan for every goal. |
