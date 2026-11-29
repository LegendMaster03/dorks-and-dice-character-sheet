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


## Continuation — superseding status

Prior exact pair Core 569f40cb5df7a11ed08134b4f7e068a816f209b5 / Sheet 83e5c250e6fab3d044f4f2593abfcb69deed8e07 passed integrated functional validation (Sheet Actions run 46231967986).

- Core f02e7c02e914d7f7c37d79806289811e262688c9: earned native class feature descriptors.
- Sheet 36fdd19394e5179f90abd47831b08dd44c929944: class descriptor presentation and saved Life Experience re-evaluation against active catalog fingerprint. Exact integrated run 46232371731 passed.
- Sheet fc942a3fb8c2ee208141cd499acc50c9fa28dbf7: descriptive established Origin traits, source attribution and configured parameters, synthetic fire/cone test. Missing display names fall back to a titleized native ID.
- Core 81584e413785e357f37157736bdc28dd6b5bcc71: independently resolved Life Experience descriptive grants. Both full native CI (46232856127) and structure validation (46232856130) passed.
- Sheet 2f023f475e9bb2dd94695f1e9d2bcc133d476ed8: conventional Origin Skill proficiency, source attribution, cross-source duplicate detection, Life Experience feature presentation. Integrated native-projection and establishment passed; browser and unit builds failed with CS0122 (reader test visibility).
- Sheet a12f8b06fce7c72339a67a70456a6e79f6b034bb: corrects reader visibility. Native smoke run 46233316431 passed; exact integrated run 46233316445 and Sheet validation 46233316427 were still running at last inspection.

Latest implementation pair: Core 81584e413785e357f37157736bdc28dd6b5bcc71 / Sheet a12f8b06fce7c72339a67a70456a6e79f6b034bb. Report-only commit follows.

### Open items

TR-03: full class/Origin/Life Experience/explicit allocation composition remains incomplete; legacy full-composition authority dependency and cross-source duplicate alternatives remain. TR-04: collection-wide baseline qualification remains. TR-05: descriptive paths implemented, but configured biological/construct acceptance, selected class option coverage and display names require verification. TR-06: actual failing Infernal initialization request/response unavailable; no speculative ledger change. Existing native fixed-use tests do not establish production initialization. TR-08/09: task-scoped ability selection, actionable guidance and named positive regressions (Street-Raised/Sage/Criminal, actual recombined Breath Weapon, Infernal initialization and remaining operations) remain incomplete. Additional browser test edit was not committed.

Local SDK/live browser unavailable. CI tests disposable isolated services only. Hold both draft PRs; neither main nor Site modified, no deployment or schema change.


## Continuation — native training composition and isolated acceptance

The prior pair Core 81584e413785e357f37157736bdc28dd6b5bcc71 / Sheet ebf7769f83e18e819e941600017985de567c3b16 passed all five applicable Sheet workflows (exact integrated 46233439179, validate 46233439198, native smoke 46233439182, Pillar 2 integration 46233439148, browser 46233439188).

New implementation:
- Core 88e1c1c4f055a11d033435912a6f8ff738459831: authored initial-class Skill choice slots and independently projected Skill proficiency. Single-class selection; no invented multiclass or unimplemented feature training policies.
- Core 576f9f9c2b219cf31b442c84500bc49824b6a7a3: per-target unresolved Life Experience training dependencies, independent of unrelated item/language choices.
- Core 8afa933bb5c00074a0d8f6638bc279cc57a18db4 and ed86778d27f92a4c5057dacc03676eec873fb531: reuse shared native Skill duplicate composer for independently earned source occurrences; native alternatives, stable occurrence identities, retained originals when a choice is missing/stale. Explicit manual suppression remains supported.
- Sheet 8567dfa23f73469ef9539acb43397499952bcd61: authored Class Skill choices in guided and ordinary sheet; 7cc5617633bb1fb4183975871cfdeda37a9b4450: per-entry dependency text; 3879aafe333656f05ed607525feb9392e866dbda: ordinary source composition no longer invokes verified whole-character authority; check recovery guidance; b062c2779a21840fa124442c7f8e25b8e28fd6b5: preserved existing unavailable wording.
- Sheet f82d900cf730b753237cb0a42a062580865f867e: isolated Infernal level-one initialization and reload test plus Warlock class slots, Street-Raised/Sage/Criminal regression including Hide replacement, Cooking level 0/proficient/+4 activity modifier, Arcana/History and Religion +4, Researcher and Urban Navigation.
- Sheet 05ddbc45cd98a63207541d10f22961b6a2cb72e3 / 4536bfd0e5f076fd310a606a4dee9c0a65ed811f: bounded ledger failure reasons and acceptance evidence. Not a change to entitlement or ledger transition rules.
- Sheet 75e0c0bbc5e54ab0d2a013418426fa9c295dc818: capability-gated native source composition, source attribution, cross-source replacement controls, exact Core pin ed86778d27f92a4c5057dacc03676eec873fb531.
- Sheet 535e6687f9acb6de86c32f3598ddfc2d52eb7d8e: fix null optional RulesInputs collection during ordinary grant composition, discovered in full unit validation.

Validation: Core ed86778 structure 46235399074 and full CI 46235399052 passed. Sheet exact integrated 46235135146, 46235286813 and 46235473240 passed, including new isolated owner-facing scenarios. On 75e0c0b, smoke 46235473213, integration 46235473190, browser 46235473194 also passed; full validation 46235473296 failed. Earlier full validation 46235286674 identified a null collection in OrdinaryTrainingUsesIndependentSavedSourceWithoutWholeCharacterAuthority (179/180 unit tests and 202/202 integration tests); corrected at 535e668. Latest implementation candidate 535e668 has native smoke 46235708242 passing; full validation 46235708225, exact integrated 46235708269, Pillar 2 integration 46235708223 and browser 46235708243 running at last inspection. Report-only commit follows.

Remaining acceptance: TR-03 common Skill composition and initial class selection implemented but cross-source replacement UI requires a targeted direct Origin/Life Experience collision test; mixed/custom Origin mechanical coverage and other earned feature training are not exhaustively supported. TR-04 row-specific qualification implemented but ordinary task ability is still stored, not ephemeral. TR-05 descriptive features now resolve, actual recombined Red/Bronze Breath Weapon and construct acceptance still needed. TR-06 fresh level-one Infernal Rogue initialization and reload succeeded in real isolated services; original level-two failure not reproduced, actual stale-catalog/previous state unknown, limited-use spend/recovery/advance on supported progression still needs exact-pair browser verification. TR-08 actionable reasons improved; task-scoped checks remain open. TR-09 expanded scenarios pass, remaining named regression cases are not all repeated. No new mechanical formulas or schema changes; no main write, merge, or deployment. Both PRs remain drafts pending validation and remaining acceptance.


## Self-review — correction and validation

Core implementation candidate 272d456dad12cea89d4aa5a89797d529a2f39cf1: preserve independently earned starting-Class Skill selections when another class is entered, while retaining the unresolved native multiclass scaling/entry policy; detach the newly added training collections in native snapshots; add direct native duplicate composition and starting-class preservation tests. Both structure validation (46236616506) and full native CI (46236616511) passed.

Sheet implementation candidate b2a0c3b1514f89c34619f10b0f1eff175cd42243: read-only task-specific projection via the existing authenticated presentation endpoint; no task-setting mutation in the ordinary check UI; ordinary Skill modifiers use authored defaults rather than legacy persisted task declarations; existing explicitly saved Competency activity declarations remain readable for API compatibility. Both compact AC presentations retain baseline qualification. New client and isolated-service coverage demonstrates task modifiers without persistent state changes.

Exact integrated functional acceptance 46236628505 passed (native projection, establishment and browser). Full Sheet validation 46236628518 passed. Native smoke 46236628479 and pinned integration 46236628506 passed. Isolated Pillar 2 browser run 46236628517 was still running at last inspection. The earlier report candidate integrated browser run 46235844019 failed waiting for a saved Wisdom input control; repeated exact-candidate acceptance passed, but the intermittent ability-save/render failure is not diagnosed. No claim that the original level-two ledger failure is fixed: level-one initialization passed and the attempted additional level-two browser edit was not committed. Configured Red/Bronze and completed construct feature acceptance, higher-level innate resource transitions and live deployment checks remain outstanding. No main changes or deployment. Ready for independent review, not unconditional merge approval.
