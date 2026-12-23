# Mewgenics Cat Manager – Project Specification

## 1. Project Overview

Build a comprehensive Windows desktop application for managing, analyzing and planning the breeding of cats in Mewgenics.

The application shall combine the strongest features of:

- MewTree – family tree visualization, lineage tracking, cat details and colony statistics.
- EXchive – detailed cat inspection, breeding probabilities, mutation inheritance and breeding pair analysis.
- CatScan – advanced filtering, breeding planning, trait analysis and cat comparisons.

The result must be a unified, native Windows application built with C# and WPF.

This is an unofficial fan-made companion application. It must never modify the original game save file.

### Primary objectives

1. Read and parse Mewgenics save files.
2. Display every cat that has existed in the colony.
3. Visualize complete family trees and relationships.
4. Calculate inheritance probabilities for offspring.
5. Calculate inbreeding coefficients and genetic risks.
6. Analyze and rank cats according to configurable criteria.
7. Provide advanced colony statistics.
8. Offer a modern, responsive and information-rich Windows interface.

The application should prioritize correctness, transparency and maintainability over rapid implementation.

---

## 2. Existing Repository and Reference Material

Primary reference repository:

https://github.com/TotSamiyMorzh/mewgenics-mewtree

MewTree is the foundation for this project.

Before implementing anything:

1. Clone and inspect the complete repository.
2. Read its README and LICENSE.
3. Inspect the source code in `src/`.
4. Identify the save-file parser and binary data structures.
5. Identify how cats, mutations, abilities and family relationships are represented.
6. Inspect how the family tree and breeding calculations are implemented.
7. Document which functionality can be reused or ported.
8. Identify functionality that must be implemented independently.

Additional references:

- https://exchive.com/games/mewgenics/
- https://catscan.doles.dev/
- https://mewgenics.wiki.gg/wiki/Breeding
- https://github.com/accessiblefish/mewgenics-save-editor

Do not blindly copy functionality from external tools. Verify their calculations and implementation before adopting them.

Respect the MIT license and preserve required copyright and attribution notices when reusing MewTree code.

Do not redistribute proprietary game assets, artwork, fonts or extracted game resources. Read assets from the user's local game installation where permitted.

---

## 3. Technology Stack

### Required

- C#
- .NET 10 LTS
- WPF
- MVVM architecture
- Nullable reference types enabled
- Async/await for long-running operations

### Recommended libraries

- CommunityToolkit.Mvvm – MVVM implementation.
- Microsoft.Data.Sqlite – SQLite access.
- An appropriate LZ4 library – decompression.
- System.Text.Json – serialization.
- Microsoft.Extensions.DependencyInjection – dependency injection.
- Microsoft.Extensions.Logging – logging.

Choose additional libraries only when they provide clear benefits.

Avoid unnecessary dependencies.

### Architecture

Use a modular architecture:

MewgenicsCatManager/
- src/
  - CatManager.WPF/
  - CatManager.Core/
  - CatManager.SaveParser/
  - CatManager.Breeding/
  - CatManager.Analytics/
  - CatManager.Infrastructure/
- tests/
  - CatManager.Tests/
  - CatManager.Parser.Tests/
  - CatManager.Breeding.Tests/
- docs/
  - SAVE_FORMAT.md
  - BREEDING_FORMULAS.md
  - ARCHITECTURE.md
  - CHANGELOG.md

Responsibilities:

**CatManager.WPF**
- Windows interface.
- Views and ViewModels.
- Navigation and presentation.
- Interactive family tree.

**CatManager.Core**
- Domain models.
- Cat entities.
- Mutations and traits.
- Relationships.
- Shared interfaces.

**CatManager.SaveParser**
- Save-file discovery.
- SQLite reading.
- LZ4 decompression.
- Binary record parsing.
- Game version detection.

**CatManager.Breeding**
- Inheritance calculations.
- Genetic relationships.
- Inbreeding coefficients.
- Breeding pair evaluation.

**CatManager.Analytics**
- Cat scoring.
- Colony statistics.
- Historical statistics.
- Comparative analysis.

**CatManager.Infrastructure**
- Local settings.
- Database storage.
- Caching.
- Logging.
- Backup management.

Keep the application independent of any specific save-file implementation.

---

## 4. Save File Parser

Implement a robust, read-only parser based on MewTree's existing implementation and other verified reverse-engineering references.

### Requirements

- Automatically detect installed Steam game and save locations.
- Allow manual selection of a `.sav` file.
- Support multiple save slots.
- Read SQLite databases without modifying them.
- Extract compressed cat records.
- Decompress LZ4 data.
- Parse cat attributes and associated metadata.
- Detect unsupported or changed save versions.
- Handle incomplete or corrupted save data gracefully.

### Parsed cat information

Extract as much of the following information as the save format supports:

- Unique cat ID.
- Name.
- Gender.
- Age.
- Generation.
- Class.
- Level.
- Base stats.
- Modified/displayed stats.
- Abilities.
- Passive abilities.
- Disorders.
- Mutations.
- Body parts.
- Equipment.
- Parents.
- Children.
- Relationships.
- Current status.
- Location.
- Adventure history, if available.
- Death or departure status, if available.

Distinguish between base stats, inherited stats and temporary or equipment-based bonuses.

Never silently treat missing or unknown values as zero.

### Save safety

The original save must always be treated as read-only.

- Never write to the original `.sav`.
- Never modify the game's SQLite database.
- Never edit game records.
- Create a temporary working copy when required.
- Detect changes to the save file and offer a reload.
- Never assume that the save file is stable while the game is writing to it.

---

## 5. Cat Registry

Create a comprehensive, sortable and filterable cat database.

### Main table

Display:

- Name.
- Portrait.
- Class.
- Generation.
- Gender.
- Status.
- Strength.
- Dexterity.
- Constitution.
- Intelligence.
- Speed.
- Charisma.
- Luck.
- Mutation count.
- Ability count.
- Inbreeding coefficient.

### Filtering

Support filtering by:

- Name.
- Class.
- Gender.
- Generation.
- Status.
- Individual stats.
- Total base stats.
- Mutations.
- Disorders.
- Abilities.
- Passives.
- Parent.
- Ancestor.
- Descendant.
- Inbreeding level.

Support multiple simultaneous filters.

### Sorting

Allow sorting by any displayed attribute.

Provide saved filter presets and configurable table columns.

### Cat details

Selecting a cat opens a detailed information view containing:

- Full cat information.
- Visual appearance.
- All stats.
- Abilities and passives.
- Mutation details.
- Disorders.
- Parents and descendants.
- Individual breeding value.
- Personal notes.
- Favorite status.

Allow users to add private notes and tags without modifying the game save.

---

## 6. Family Tree and Genetic Relationships

Implement an interactive family tree.

### Requirements

- Display parents, grandparents and further ancestors.
- Display children and descendants.
- Show siblings.
- Show shared ancestors.
- Support multiple generations.
- Allow selecting a cat to center the tree.
- Allow expanding and collapsing branches.
- Zoom and pan.
- Highlight direct ancestors and descendants.
- Highlight relationships between two selected cats.
- Distinguish living, dead and departed cats visually.

Provide both:

1. Individual family tree.
2. Complete colony genealogy.

The family tree must be generated from actual parent-child relationships in the save file.

Do not infer parentage from generation numbers or names.

### Relationship analysis

Calculate genetic relatedness using a verified pedigree-based method.

Implement Wright's coefficient of inbreeding where sufficient pedigree data is available.

Account for shared ancestors and multiple inheritance paths.

Handle missing ancestors and unrelated founder cats explicitly.

Display the calculation confidence and available pedigree depth.

---

## 7. Breeding Planner and Inheritance Probability Engine

This is one of the most important parts of the application.

Create a dedicated breeding analysis module.

The user must be able to select any two cats and simulate the expected inheritance of their offspring.

### Parent comparison

Display both parents side by side:

- Base stats.
- Mutations.
- Abilities.
- Passives.
- Disorders.
- Pedigree.
- Inbreeding coefficient.
- Relevant genetic characteristics.

Highlight desirable and undesirable differences.

### Offspring stat inheritance

Calculate the probability distribution for each inherited base stat.

Display:

- Probability of inheriting the mother's stat.
- Probability of inheriting the father's stat.
- Expected stat value.
- Minimum and maximum possible inherited values.
- Probability of reaching a selected target stat.

Do not assume that offspring stats are simply the average of parental stats.

Model the actual game mechanics.

### Ability inheritance

Calculate inheritance probabilities for:

- Active abilities.
- Passive abilities.
- Special inheritance mechanics.
- Ability conflicts and duplicate outcomes.

Display individual probability for each possible inherited ability.

Distinguish between the chance of inheriting an ability category and the chance of receiving a specific ability.

### Mutation inheritance

Calculate probabilities for:

- Each body part.
- Each parental mutation.
- Normal body-part inheritance.
- Birth defects.
- Random mutations, where applicable.
- Mutation conflicts and replacement rules.

Display the result per body part.

### Disorder inheritance

Calculate:

- Maternal disorder inheritance.
- Paternal disorder inheritance.
- Additional inbreeding-related disorder risk.
- Combined probability of offspring receiving one or more disorders.

Avoid treating independent probabilities as mutually exclusive.

### Inbreeding analysis

For each proposed breeding pair, calculate:

- Shared ancestors.
- Common ancestor paths.
- Expected offspring inbreeding coefficient.
- Inbreeding category.
- Relevant birth-defect risks.
- Relevant disorder risks.

Display a clear risk assessment.

Suggested categories:

- 0%: No known inbreeding.
- 0–10%: Low.
- 10–25%: Moderate.
- 25–50%: High.
- 50–80%: Very high.
- Above 80%: Extreme.

These categories are descriptive, not substitutes for the game's actual mechanics.

### Room stimulation and breeding conditions

Allow the user to enter relevant room parameters, including:

- Stimulation.
- Comfort.
- Mutation-related modifiers.
- Other verified breeding modifiers.

Where possible, calculate these values from the save data and furniture.

Never assume default room values when the actual values are unknown.

### Simulation

Provide two modes:

1. Analytical probability calculation.
2. Optional Monte Carlo simulation.

Monte Carlo simulation should allow configurable sample counts, such as 10,000, 100,000 or 1,000,000 offspring.

Display the difference between theoretical probabilities and simulated distributions.

Simulation must use the same verified mechanics as the analytical engine.

---

## 8. Breeding Pair Ranking

Implement automatic evaluation of all eligible breeding pairs.

Rank pairs according to configurable objectives.

Example objectives:

- Maximize Strength.
- Maximize Constitution.
- Maximize Intelligence.
- Preserve a specific mutation.
- Inherit a specific passive.
- Increase desired ability inheritance.
- Minimize inbreeding.
- Minimize disorder risk.
- Maximize total expected base stats.
- Create a specialized class-oriented bloodline.

Allow multiple objectives simultaneously.

Provide configurable weights.

Example:

Tank breeding profile:
- Constitution: 35%.
- Strength: 25%.
- Speed: 10%.
- Remaining stats: 10%.
- Mutation compatibility: 10%.
- Inbreeding risk: 10%.

The user must be able to change these weights.

Display why a pair receives its score.

Do not present a single arbitrary score as an objectively optimal breeding choice.

---

## 9. Cat Evaluation and Role Profiles

Create a configurable evaluation engine.

Evaluate cats for potential roles:

- Tank.
- Fighter.
- Hunter / Archer.
- Cleric / Healer.
- Mage.
- Thief.
- Other available classes.

Use verified class mechanics and ability effects.

Evaluate:

- Base stats.
- Class compatibility.
- Mutations.
- Abilities.
- Passives.
- Disorders.
- Synergies.

Display a score for each role.

Allow users to configure evaluation weights.

Provide a comparison view for multiple cats.

Clearly distinguish calculated values from subjective recommendations.

---

## 10. Advanced Colony Statistics

Create an analytics dashboard.

### Colony overview

Display:

- Total cats.
- Living cats.
- Dead cats.
- Departed cats.
- Cats currently on adventures.
- Number of generations.
- Number of litters.
- Average litter size, if available.
- Average age.
- Average stats.
- Mutation distribution.
- Class distribution.
- Gender distribution.

### Genetic statistics

Display:

- Most common mutations.
- Rare mutations.
- Unique mutations.
- Mutation distribution by generation.
- Average inbreeding coefficient.
- Highest inbreeding coefficient.
- Number of cats with disorders.
- Disorder distribution.
- Genetic diversity indicators.

### Historical statistics

Where data is available:

- Total expedition participation.
- Survival rate.
- Death rate.
- Deaths by class.
- Average generation lifespan.
- Most successful bloodlines.
- Most prolific breeding cats.
- Most common causes of death.

Clearly mark unavailable historical data.

Do not invent historical information that cannot be reconstructed from the save.

### Charts

Provide:

- Line charts.
- Bar charts.
- Pie charts.
- Histograms.
- Generation comparisons.
- Mutation frequency charts.
- Stat distributions.
- Inbreeding distribution.

All charts must support filtering by generation, status and other relevant criteria.

---

## 11. User Interface

Create a modern native Windows desktop application.

Use WPF and MVVM.

### Main navigation

Provide these sections:

1. Dashboard.
2. Cat Registry.
3. Cat Details.
4. Family Tree.
5. Breeding Planner.
6. Pair Ranking.
7. Genetic Analysis.
8. Colony Statistics.
9. Settings.

### Design requirements

- Professional desktop application appearance.
- Dark theme as default.
- Optional light theme.
- Resizable windows.
- Responsive layouts.
- DataGrid with sorting and filtering.
- Dockable or resizable detail panels where appropriate.
- Tooltips for technical terms.
- Clear visual distinction between positive and negative traits.
- Color-coded stat values.
- Consistent icons.
- Keyboard shortcuts for common operations.

Prioritize information density without making the interface cluttered.

Do not use a WebView as the primary application interface.

### Cat portraits

Where technically and legally appropriate, reconstruct cat portraits from assets available in the user's local game installation.

Do not redistribute extracted game assets.

If portraits cannot be generated, provide a neutral fallback icon.

---

## 12. Data Model

Use strongly typed domain models.

Suggested core models:

- Cat
- CatStats
- CatMutation
- CatAbility
- CatPassive
- CatDisorder
- CatEquipment
- CatRelationship
- FamilyRelation
- BreedingPair
- BreedingResult
- InheritanceProbability
- InbreedingAnalysis
- CatEvaluation
- ColonyStatistics
- GameVersion

Use unique IDs rather than names to connect entities.

Names are not guaranteed to be unique.

Keep parsed game data separate from user-created metadata.

---

## 13. Accuracy and Verification

Correctness is more important than implementing every feature quickly.

All game-specific calculations must be supported by evidence.

### Formula sources

Use the following priority:

1. Verified current game implementation or reverse-engineered game code.
2. Reproducible tests against the current game version.
3. Verified game data and documented mechanics.
4. Community documentation with clearly stated version information.
5. Informed estimates, explicitly labelled as estimates.

Do not silently combine formulas from different game versions.

### Formula documentation

Create `docs/BREEDING_FORMULAS.md`.

For every implemented formula, document:

- Mathematical formula.
- Input variables.
- Output.
- Source.
- Game version.
- Known limitations.
- Verification status.
- Unit tests.

Every probability calculation must be traceable.

Use the following confidence labels:

- VERIFIED: Confirmed against current game implementation.
- TESTED: Reproduced through controlled in-game experiments.
- DOCUMENTED: Based on community documentation.
- ESTIMATED: Based on incomplete information.
- UNKNOWN: Not currently understood.

Never display estimated probabilities as exact game probabilities.

### Automated tests

Create unit tests for:

- Save parsing.
- Cat record decoding.
- Parent-child relationships.
- Family tree construction.
- Wright's inbreeding coefficient.
- Stat inheritance.
- Ability inheritance.
- Passive inheritance.
- Mutation inheritance.
- Disorder inheritance.
- Combined probability calculations.
- Cat scoring.
- Breeding pair ranking.

Use known example saves and manually verified test cases where available.

---

## 14. Performance and Reliability

The application must support large colonies.

Requirements:

- Asynchronous save loading.
- Efficient genealogy calculations.
- Caching of parsed game data.
- Lazy loading of large family trees.
- Virtualized cat tables.
- Background computation for expensive analyses.
- Cancellation of long-running simulations.
- Clear error messages.
- Logging of parser and calculation errors.

Avoid blocking the UI thread.

---

## 15. Data Privacy and Save Protection

This application is entirely local.

- No cloud services.
- No telemetry.
- No external API calls.
- No automatic uploads.
- No modification of original game files.
- No unnecessary network dependencies.

All calculations must run locally.

User notes, tags, preferences and favorites should be stored in a separate local application database.

### Exception: the user's own phone (approved 2026-12-23)

An Android companion app may sync with the desktop app over the home network. The computer is the source of truth for the save; the phone keeps a copy so that it works away from home.

- Off by default. The user switches it on and pairs each phone with a one-time QR code.
- Home network only, encrypted, paired phones only. No cloud, no relay, no account.
- The phone may read the save. It may change only notes, tags and favorites, and those are merged so that no text is lost.
- The phone may keep the game data it needs (art, animations, sounds, texts), copied from the user's own installation, under these conditions:
  - Kept only in an encrypted file in the app's private storage, which only the app can read. The key stays in the Android Keystore.
  - Never visible in a file manager, the gallery or another app, and left out of backups and device transfers.
  - No function may export, share or save game data out of the app.
  - The user can delete it in the app.
- The APK contains no game data.

---

## 16. Development Workflow

Work incrementally.

Do not attempt to implement the entire application in one step.

### Phase 1 – Repository analysis

- Inspect MewTree.
- Understand its save parser.
- Identify reusable code.
- Document data structures.
- Identify licensing requirements.
- Produce an architecture proposal.

### Phase 2 – Save parser

- Implement C# save reader.
- Implement SQLite access.
- Implement LZ4 decompression.
- Implement cat record parser.
- Add unit tests.
- Validate against real save files.

Deliverable: A console-based diagnostic tool that exports all parsed cats to JSON.

### Phase 3 – Core application

- Implement domain models.
- Implement dependency injection.
- Implement MVVM infrastructure.
- Create the main WPF window.
- Add save-file loading.
- Implement the cat registry.
- Implement cat details.

### Phase 4 – Genealogy

- Build the relationship graph.
- Implement individual family trees.
- Implement colony-wide genealogy.
- Add shared-ancestor detection.
- Validate inbreeding calculations.

### Phase 5 – Breeding engine

- Implement stat inheritance.
- Implement ability inheritance.
- Implement passive inheritance.
- Implement mutation inheritance.
- Implement disorder inheritance.
- Implement inbreeding risk.
- Add Monte Carlo simulation.
- Document every formula.

### Phase 6 – Analytics

- Implement colony statistics.
- Implement cat evaluation.
- Implement breeding pair ranking.
- Add charts and filtering.

### Phase 7 – Finalization

- Performance testing.
- Error handling.
- UI refinement.
- Documentation.
- Release build.
- Installation package.

At the end of each phase:

1. Build the solution.
2. Run automated tests.
3. Fix all critical errors.
4. Update documentation.
5. Report completed functionality and remaining limitations.

Do not claim a feature is complete unless it has been implemented and tested.

---

## 17. Final Product Requirements

The finished application should allow the user to:

1. Open a Mewgenics save file.
2. View every cat that has ever existed in the colony.
3. Inspect all available stats, mutations and abilities.
4. Browse the entire family tree.
5. Select two cats and analyze their potential offspring.
6. Calculate inbreeding coefficients.
7. Calculate probabilities for inherited stats, abilities, mutations and disorders.
8. Rank breeding pairs according to configurable objectives.
9. Identify the best candidates for specific roles.
10. Analyze the colony's genetic diversity and historical statistics.
11. Track favorite cats and maintain private notes.
12. Reload the save file without losing application metadata.

The application must be useful as a standalone Windows program and must never require the user to edit the original game save.

---

## 18. First Task for the AI Agent

Do not start by implementing the complete application.

First, inspect the MewTree repository and produce:

1. A technical overview of its architecture.
2. An inventory of reusable parser components.
3. An inventory of existing cat and genealogy models.
4. A list of existing calculations.
5. A list of missing features required by this specification.
6. A proposed C#/.NET 10 WPF architecture.
7. A detailed migration plan.
8. A list of uncertain or unverified game mechanics.

Save the report as `docs/INITIAL_ANALYSIS.md`.

Wait for approval before starting the implementation.

The goal is a reliable, maintainable and feature-rich Mewgenics management application, not simply a quick port of an existing tool.
