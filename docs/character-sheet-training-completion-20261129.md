# Character Sheet training remediation — 2026-11-29

## Executive summary

Partial implementation; **not merge-ready**. Rules Core now has explicit governing abilities for all 81 existing Skill identities, and exposes persistent Competency level and proficiency independently from activity-specific check modifiers. Sheet consumes those separate fields and corrects defense profile key selection. Full grant composition, per-row completeness, established feature rendering and Infernal ledger initialization remain incomplete. No main changes or deployment were made.

## Exact revisions

| Repository | Starting revision | Implementation / validation candidate |
|---|---|---|
| Rules Core | bc89c412debe7d61855b46f452be0a241fccfb41 | 569f40cb5df7a11ed08134b4f7e068a816f209b5 |
| Character Sheet | 11594c7be6d9204e464a50f796264f5427a983c6 | a5e5748f5243f28639886706bb358fc7e854f207 |
| Site | aa15e85c5edf032275320b20442fe6c09501be5f | unchanged |

Both development branches: `fix/character-sheet-training-completion-20261129`. Draft PRs: [Core #229](https://github.com/LegendMaster03/dorks-and-dice-rules-core/pull/229), [Sheet #96](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/pull/96). The report-only commit follows the Sheet candidate above; a commit cannot embed its own SHA.

## Skill catalog audit

81 identities, 51 already supplied defaults, 30 missing. No identities added, removed or renamed; composite formulas preserved. Added defaults:

| Ability | Native Skill ID suffixes |
|---|---|
| Strength | climb, jump, swim |
| Dexterity | balance, escape-artist, hide, move-silently, open-lock, ride, tumble |
| Constitution | concentration |
| Intelligence | appraise, decipher-script, knowledge-psionics, psicraft, psionics, read-lips, scry, search, spellcraft, the-planes |
| Wisdom | autohypnosis, innuendo, intuit-direction, listen, spot |
| Charisma | animal-empathy, gather-information, use-magic-device, use-psionic-device |

The historical working catalog remains unchanged. Core's promotion ledger records exact allowed /defaultAbility differences and the validator reads the historical skills.json metadata as it already does for competencies. See Core `docs/rewrite/native-skill-governing-abilities-20261129.md` for source audit and `docs/native-mechanics-api.md` for wire contract. Both knowledge-psionics and psionics remain existing distinct identities with Intelligence; consolidation requires a separate approved decision.

## Competency contract and Sheet presentation

Core projects `competency.<id>.level` and `competency.<id>.proficient` (0/1) independently of ability or proficiency bonus; `.total` remains the activity-specific check total. An explicitly supplied sparse competency map yields level 0 for missing catalog entries; an omitted map remains unknown, not a fabricated untrained state. This is an implementation decision requiring review. No new rank cap or progression formula.

Sheet consumes native fields rather than calculating ranks locally, preserves activity-specific modifier/ability separately, and does not offer persistent level as an ordinary check modifier. Existing task-ability selection still applies to activity checks; task-scoped selection has not been completed. Skill rows and composite rows show their numeric result; proficiency marker remains independent. Family headers do not masquerade as resolved checks. Native AC keys ac.normal, ac.touch, ac.flat-footed and ac.touch-flat-footed are supported alongside legacy keys; both compact cards render the fourth profile when supplied.

## Effective training and other source findings

- NativeCharacterPresentationBridge requires both Upbringing and Background and additional Origin/authority conditions for verified training; NativeVerifiedTrainingReader invokes the authority-dependent training endpoint. Core requires a configured INativeCharacterHostTrainingAuthorityProvider. Merely removing the two-source guard would not establish a valid composition. The existing saved-source path handles independent Life Experience choices but does not fully compose class and Origin grants, explicit allocation and duplicates. Do not invent a local formula or trust a preview. The live Arcana discrepancy was not traced to a captured request/response.
- CharacterLifeExperienceDraftService sends a saved catalog fingerprint; catalog changes can make saved-source projection stale. Revalidate saved selections against current catalog rather than blindly accept stale content. This is not yet implemented.
- The broad trainingBaseline flag remains and can mark individually complete rows as baseline. The underlying incomplete source composition must be resolved before removing meaningful qualifications.
- Core class projection exposes featureIds, but the Sheet presentation bridge does not populate CharacterMechanicsPresentationView.Features from them. Origin presentation currently covers selected mechanical metadata, not full descriptive feature entries. Configured biological features and class features still need implementation; no browser retest of Breath Weapon.
- NativeDirectInnateSpellLedgerEvaluator has multiple early null paths including committed draft revision, profile identity, active fingerprint, bootstrap capability, choice mapping and validation of the native response. No failing Infernal initialization request/response was captured; precise cause remains unconfirmed. No ledger behavior was changed.
- Defense consumer keys were corrected. Exact-candidate browser verification of all four profiles and explicit baseline display remains outstanding.
- Removed the inappropriate persistent competency missing-task-ability guidance; ordinary unavailable Skill guidance remains generic.

## Disposition

| ID | Status |
|---|---|
| TR-01 | Implemented; Core CI passes |
| TR-02 | Implemented native contract and Sheet consumer; exact-pair acceptance outstanding |
| TR-03 | Incomplete; source investigation only |
| TR-04 | Partial; numerical row presentation improved, collection-wide baseline remains |
| TR-05 | Open; confirmed missing presentation path |
| TR-06 | Open; source guards identified, live cause unconfirmed |
| TR-07 | Implemented key resolution and fourth profile; candidate browser acceptance outstanding |
| TR-08 | Partial; task-ability message corrected for persistent competencies |
| TR-09 | Partial; some earlier regression suites pass, required exact-pair scenarios incomplete |
| Additional | Historical working/native validator conflict corrected with exact per-identity divergence; saved Life Experience fingerprint revalidation remains open |

## Validation evidence

Core original implementation 4676cc75c605b0c4bb789218d14a9dd1fa3e26e3: full Release build and C# test suite passed; Python 857 tests with one failed validator test (30 expected historical/native divergences). Corrected candidate 569f40cb5df7a11ed08134b4f7e068a816f209b5: [structure validation](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46231430615) and [complete public native API CI](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46231430609) passed.

Sheet implementation ab208e295fad6075e41aeaa4995a4b16ade5f936: [Validate Character Sheet](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46231434770), [native smoke](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46231434880), [Pillar 2 integration](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46231434773), and [Pillar 2 isolated browser](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46231434785) passed. These are not proof of exact new Core/Sheet compatibility. [Integrated functional acceptance](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46231434801) failed on native-projection and browser jobs; establishment passed. Logs confirm it used Core 1592f1d52101b8e51befbcc1d45c28d3d5d1339c rather than the new candidate. Browser failed expecting Cooking's former check total as effectiveValue; the native probe had a family-row baseline assertion that no longer matched the display contract. Both assertions were corrected and the integrated workflow was pinned to the new Core SHA in subsequent Sheet commits. Exact-candidate CI results are not yet established.

Reproduction commands (used by CI): dotnet run --project tests/NativeCoreContractProbe/NativeCoreContractProbe.csproj -p:RulesCoreCheckout=<core-checkout> -p:DefineConstants=FUNCTIONAL_A_PROJECTION -- <core-checkout>/data/rulesets ; dotnet test tests/CharacterSheet.IntegrationTests/CharacterSheet.IntegrationTests.csproj --configuration Release with the workflow's PostgreSQL fixture and filters; npm run build in src/CharacterSheet.Web/Client; python tests/browser/functional_e_guided_acceptance.py in the isolated three-service environment. See exact-candidate workflow for full setup. Local Git DNS and .NET SDK unavailable; no independent local browser session performed. CI browser evidence is isolated and not a live deployment.

Previous live stabilization report confirms the earlier pending ASI/manual equipment/custom condition broad suppression fix; this session has not independently repeated every live scenario. Pact recovery, advancement, Harvesting and Manufacturing require exact-pair positive regression verification; no new mechanics for unavailable Rogue subclass, unfinished equipment/spell content or combat are introduced.

## Deployment and merge recommendation

Do not merge. Core's catalog fingerprint changes; Sheet and Core must be deployed compatibly after validation, and saved selections/Origin/ledger fingerprint transitions must be checked explicitly. No database schema migration was introduced by these commits. A compatible exact-pair run is necessary but not sufficient: complete TR-03 through TR-06, actionable guidance, and required positive regressions before merge approval. No deployment or main write performed.
