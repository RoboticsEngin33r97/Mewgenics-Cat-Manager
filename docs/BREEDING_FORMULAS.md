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

**Source:** project specification (CLAUDE.md §7). **Status: descriptive only** — these bands are not game mechanics.
How F affects birth defects and disorders in the game is not yet modelled (Phase 5) and is **UNKNOWN** here.

## 6. Pedigree confidence

Not a probability. For each cat the app walks up the recorded parents and reports:
depth (longest recorded line), complete depth (generations in which every ancestor is recorded), lines that end at a
recorded founder (both parents −1) and lines that end at a cat without a pedigree entry.
"Complete" = every line ends at a recorded founder; "Partial" = some line ends at an unrecorded cat;
"No entry" = the cat itself is not in the pedigree map (F is then unknown, not 0).

---

## Tests

`tests/CatManager.Tests/KinshipTests.cs` (31 tests): textbook φ values (self, parent–kitten, full and half siblings,
cousins, unrelated), F of kittens from such pairs, an inbred common ancestor (φ = 0.15625), the full-sib mating series
F = 0.25, 0.375, 0.5, 0.59375, 0.671875, relatedness, unknown parents and missing cats, pedigree cycles (reported, no hang),
the validation report detecting a wrong stored value, path sums equal to φ, completeness, the risk bands and an exact
match against every stored value of the supplied save (skipped without `saves/`).

## Not yet covered (Phase 5)

Stat, ability, passive, mutation and disorder inheritance, birth-defect risk and room modifiers. No probabilities for
these are shown anywhere in the app yet.
