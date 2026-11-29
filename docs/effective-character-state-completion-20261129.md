# Effective character state completion and compatibility remediation — 2026-11-29

**Disposition: PARTIAL IMPLEMENTATION — HOLD MERGE AND DEPLOYMENT.** The defense certification defect, a historical Life Experiences input dependency, and the saved custom Origin descriptive-feature dependency have been corrected on coordinated development branches. Both Core workflows and five applicable Sheet workflows passed at the code candidates below, including the integrated workflow explicitly pinned to the new Core revision. The complete assignment is not accepted: unified training composition, numerical custom Origin projection, historical Infernal ledger compatibility, positive limited-use acceptance, and precise dependency diagnostics remain outstanding.

## 1. Revision record

| Repository | Verified starting main | Code candidate |
| --- | --- | --- |
| Character Sheet | 111e7e1e6ec52a083470ee1650135830bdd42c59 | 10ea415ee51bc33fab5f9e735c74086d8e083fef |
| Rules Core | f9a6762cee5f299d1e97e0a4c2b92d9e3c4235bf | e299dcf43df284d7a5d026889f936d6ccc778f92 |
| Site | aa15e85c5edf032275320b20442fe6c09501be5f | unchanged |

Branch in both modified repositories: `fix/effective-character-state-completion-20261129`. Draft PRs: [Sheet #97](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/pull/97) and [Core #230](https://github.com/LegendMaster03/dorks-and-dice-rules-core/pull/230). This report is a documentation-only descendant of the Sheet code candidate.

Sheet implementation commits:
- 8aa116d32019942cf4c44ed5b519bfe7f0c79857 — saved historical Life Experiences and persisted custom Origin descriptive features, with regression tests.
- 10ea415ee51bc33fab5f9e735c74086d8e083fef — ordinary defense completeness and obsolete certification expectations; exact Core pin.

Neither main was modified; no deployment or live character mutation was performed.

## 2. Evidence and scope

Reviewed the November 29 live training retest, stabilization retest and November 28 follow-up defect review; inspected relevant portions of previous implementation reports and native training/API documentation, including competency-baseline-v1 and native-seed-skills-and-competencies. Inspected current projection bridge, presentation and Life Experience services, native verified training reader, Core projector and training reducers, Origin construction/evaluation paths, ledger evaluator and regression tests. This was not an exhaustive reread of all architecture and historical documentation.

The historical reports establish the observed symptoms, not the contents of the particular failing persisted records. The available environment provided GitHub source access and Actions execution but no authenticated live development browser, production database, or local .NET build environment. Historical failing request/response pairs and saved state could not be captured. Regression fixtures and source-confirmed failure conditions are distinguished from direct reproduction below.

## 3. Defect disposition

| ID | Status | Confirmed cause, correction and remaining work |
| --- | --- | --- |
| EC-01 | Partial | Ordinary typed defense values were qualified solely because a separately verified defense snapshot was absent or manual inputs were used. Removed the unconditional Core certification diagnostic and corresponding Sheet qualification. Optional verified input contracts remain; ordinary presentation does not supply those snapshots. TrainingDependency, manualRuleBaseline, Origin numerical coverage and broad partial-state classification still require remediation. |
| EC-02 | Open | Origin/Life Skill grants can enter native source composition, but class training is applied separately afterward. Life Experience Competency training is reduced source-locally before combining with stored ranks and training flags. Complete exactly-once cross-source Skill/Competency composition, including duplicate resolution and supported feature grants, was not implemented. Historical source correction improves one input path but does not establish effective composition completeness. |
| EC-03 | Partial; ordinary typed defense correction implemented and automatically tested | Core emitted equipment-grants-unverified after a successful native typed defense calculation; Sheet independently set defenseBaseline for missing verification or manual inputs. Removed both certification dependencies. Known Origin coverage, size, numeric validation and actual native effect checks remain. Native item occurrence contribution projection and all live equipment/Origin combinations remain unverified. |
| EC-04 | Partial | ReadSavedTrainingAsync rejected saved source selections lacking a newer draft evidence record, despite persisted foundational selections and occurrence identities. Now re-evaluates supported sources with current native catalog, retaining explicit saved ruleset identity checks. PostgreSQL historical-state fixture verifies the request and unchanged saved data. The original Conventional Warlock was not reproduced; whether this is its exact failure remains unknown. |
| EC-05 | Partial | Descriptive custom Origin features were coupled to active-catalog fingerprint equality and numerical projection. Saved initial construction evidence matching the exact committed profile now permits descriptive features independently. Bio/Construct reader fixtures pass. Numerical characteristics, current mixed/native evaluation and Construct movement remain unresolved; no real historical Red/Bronze or fresh custom Origin end-to-end verification was performed. |
| EC-06 | Open | The ledger evaluator rejects historical Origin fingerprint mismatch, requires a matching source draft revision, initial proposal identity, mapped class progression and source evidence. Core rebuilds and compares the committed profile. These are confirmed potential failure conditions, not the identified cause of the failing Infernal record. No ledger changes made; do not reset balances or blindly substitute a new fingerprint. |
| EC-07 | Open | Prior live evidence shows fresh Infernal initialization and level-two synchronization/reload. No new positive level-three/level-five expenditure, depletion, rejection, or recovery acceptance was executed. Unpublished Rogue subclass blocks that advancement route; use an otherwise supported class for targeted future acceptance. |
| EC-08 | Open | Existing ledger and projection paths can collapse specific rejection or missing input states to generic statuses. The obsolete defense diagnostic is removed but specific historical rejection reason and dependency-aware diagnostics are not comprehensively implemented. |

## 4. Implemented changes

### Historical Life Experiences

CharacterLifeExperienceDraftService.ReadSavedTrainingAsync accepts an ordinary persisted foundational selection with a real selection occurrence identity even when draft evidence is absent. It resolves the active native ruleset, checks any explicitly saved ruleset ID, uses the active fingerprint in the native request, and checks returned metadata and revision. Source IDs and selections are retained; missing choice data is not invented. This read-only calculation does not create grant receipts, replace persisted choices, or mutate a character.

HistoricalFoundationalSelectionWithoutDraftEvidenceUsesActiveNativeCatalog exercises a PostgreSQL persisted selection without draft evidence and checks the exact outgoing native request and unchanged state/receipt. The native response in this particular test is a synthetic gateway fixture, not direct evaluation of the historical live character.

### Custom Origin descriptions

EstablishedOriginFeatureReader.TryGetCommittedConstructionProfile reads the exact saved initial construction profile from server-owned evidence (including the nested Construct construction form) only when it matches the committed profile and revision is 1. CharacterPresentationService uses this for descriptive characteristics independently of active catalog fingerprint. It does not carry old numerical values into a new catalog or claim current native effect resolution. Unit coverage includes Biological and Construct fixtures and profile/revision mismatch rejection. A fixture with a descriptive fire/cone characteristic is not a browser acceptance of the actual Red/Bronze character.

### Ordinary defenses and native API

NativeCharacterProjector calculates existing normal, touch, flat-footed and touch flat-footed defenses from typed contributions and governing state. The unconditional equipment-grants-unverified diagnostic has been removed; the native API reference now documents ordinary typed input behavior. No formula or contribution stacking rule was changed.

The Sheet bridge consumes the existing native results without setting defenseBaseline merely because independently certified inputs are absent, an explicit manual contribution is present, or other routine state has manual adjudication requirements. Existing Origin numerical coverage, unknown size, invalid values, and native effect resolution checks remain. Known manual/unsupported effects still require appropriate adjudication; the change is not proof that every equipped item's effects are included. No additional equipment catalog interpretation has been introduced.

Native regression cases at Dexterity 14 and neutral size check:
| Typed contribution | Normal | Touch | Flat-footed | Touch flat-footed |
| --- | ---: | ---: | ---: | ---: |
| Unarmored | 12 | 12 | 10 | 10 |
| Armor +2 | 14 | 12 | 12 | 10 |
| Armor +2, shield +1 | 15 | 12 | 13 | 10 |

All require resolved native outputs with no obsolete equipment certification diagnostic. Sheet bridge regression assertions now expect ordinary unqualified defense presentation, including manual inputs, while still checking the native input request.

## 5. Remaining dependencies and limitations

- NativeVerifiedTrainingReader remains an authority-dependent reader; ordinary presentation does not call it to supply verifiedInputs. Its presence is not itself proof that every ordinary calculation requires certification. Existing snapshot checks remain for callers using those contracts.
- NativeCharacterPresentationBridge.TrainingDependency still applies collection-wide conditions: pending Life Experiences with unknown targets, missing Origin coverage, incomplete class evaluation, unavailable native Skill composition and manual/unmapped routine state. A genuinely pending Skill choice or unresolved duplicate may affect identified targets, but a global evaluation failure does not justify pretending all rows have actual unknown contributions. These qualifications remain and have **not** been accepted as correct on every row.
- Pending ASI remains a legitimate dependency where the selected improvement changes a calculated value. Missing class proficiency progression may affect a trained Skill; an absent class/source is not itself a failed source. Unsupported effects must not be assigned invented numeric values.
- Native competency rank/proficiency remain separate and activity ability modifiers remain outside persistent rank state. The approved 81 Skill identities/governing abilities and 26 Competency identities were not redesigned. Existing source-local and effective native reducer paths require unification without changing duplicate policy.
- Numerical custom Origin projection remains coupled to the matching saved fingerprint and native intrinsic coverage. The construct preview exposes movement modes, not a complete numerical coverage contract. A descriptive characteristic is not a movement or numeric entitlement calculation. No new Construct operating/fuel mechanics were introduced.
- Historical ledger compatibility must distinguish changed mechanical content from fingerprint-only changes and preserve legitimate balances, state revisions and transaction integrity. The live failing Infernal record was not available for comparison. No speculative migration was applied.
- Unpublished Rogue subclass content is a genuine ruleset limitation, not justification for bypassing advancement. Use a supported Infernal progression to exercise limited-use entitlements.
- No persistence schema, data migration, authentication, ownership, or concurrency changes. No new native formula or authority infrastructure.

## 6. Validation

Tests executed remotely by GitHub Actions. The source pair was validated by the integrated workflow with exact Sheet code candidate, Core e299dcf43df284d7a5d026889f936d6ccc778f92 and unchanged Site aa15e85c5edf032275320b20442fe6c09501be5f. Other workflows retain their own dependency pinning; they should not all be represented as exact new-pair runs.

| Workflow | Run | Result |
| --- | --- | --- |
| Core rewrite structure | [46240210774](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46240210774) | Success |
| Core public native API CI | [46240210769](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46240210769) | Success |
| Validate Character Sheet | [46240265066](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46240265066) | Success |
| Real Native Core / Sheet Contract Smoke | [46240264968](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46240264968) | Success |
| Pillar 2 Pinned Current Core / Sheet Integration | [46240264969](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46240264969) | Success |
| Pillar 2 Isolated Three-Service Browser Acceptance | [46240264976](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46240264976) | Success |
| Integrated Functional Completion / Exact Candidate Validation | [46240264979](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46240264979) | Success |

Three superseded/specialized Sheet workflows skipped; their skipped status is not a pass. On intermediate Sheet 8aa116d the five applicable workflows also passed, using the earlier integrated Core pin. The latest exact-pair workflow runs the actual native kernel through the Sheet bridge, PostgreSQL establishment tests, and automated isolated three-service browser acceptance.

Representative exact-pair workflow commands (see .github/workflows/functional-completion-integrated.yml for full environment setup, filters and flags):
- `dotnet run --project tests/NativeCoreContractProbe/NativeCoreContractProbe.csproj -p:RulesCoreCheckout="$GITHUB_WORKSPACE/rules-core" -p:DefineConstants=FUNCTIONAL_A_PROJECTION -- "$GITHUB_WORKSPACE/rules-core/data/rulesets"`
- `dotnet test tests/CharacterSheet.IntegrationTests/CharacterSheet.IntegrationTests.csproj` (workflow filter and PostgreSQL setup apply).
- `npm run build` in the client.
- `dotnet build site/dorks-and-dice-site.slnx -c Release`, `dotnet build rules-core/RulesCore.slnx -c Release`, `dotnet build dorks-and-dice-character-sheet.slnx -c Release -p:BuildClient=false` (workflow additional flags apply).
- `python tests/browser/functional_e_guided_acceptance.py` after isolated service initialization.

The workflow successes establish the existing automated acceptance and regression coverage, not the unimplemented EC-01/02/04/05/06/07/08 scope. No new authenticated live browser session was performed. Independent targeted historical character acceptance, supported custom Origin numerical checks, complete training configuration matrix, innate resource tests, and targeted Harvesting/Manufacturing rechecks were not independently executed for this pass.

## 7. Deployment and merge recommendation

Hold both draft PRs. Complete unified native training composition, historical failure capture and compatibility, custom numerical projection, and targeted diagnostics and resource validation. Re-run exact candidate validation and targeted acceptance after further changes. If approved for deployment after acceptance, coordinate Core and Sheet revisions; Site remains unchanged. No database schema migration is introduced by this partial candidate.

The defense result is a native calculation correction, not merely a display-label change. However, the continued incomplete mechanics elsewhere mean the assignment's overall completion criteria are not met.


## 8. Continuation — 2026-11-29

This section supersedes the preceding disposition where explicitly stated. Both development branches and draft pull requests remain unmerged. No deployment or live character mutation was performed.

### Implemented since the initial report

- Core 05270a6: optional earned Competency occurrence input and explicit proficiency suppression, with one native reduction followed by allocated ranks; valid Class Skill choices reserve targets before cross-source duplicate replacements. Invalid/overflow composition remains unresolved rather than producing a fabricated value.
- Sheet bd95272: ordinary native projection now submits raw earned Competency occurrences separately from manual allocations. No local sum of the source aggregate. Manual routine/condition records and missing Origin Skill coverage do not automatically qualify independent persistent Competency ranks; genuine source/choice dependencies remain. The existing capability negotiation prevents an old Core from silently accepting unsupported composition.
- Sheet c32282a: historical uninitialized innate ledger bootstrap uses the active catalog and unchanged saved proposal/profile. Core must reconstruct and match the entire committed profile. The ledger calculation fingerprint is separate from the immutable Origin fingerprint; the latter remains a CAS guard alongside revision and profile identity. An initialized ledger is not automatically rebased/reset when its calculation catalog changes. PostgreSQL regression with a synthetic native gateway covers the changed fingerprint, unchanged Origin, rejected mismatch, and balance preservation. The actual failing saved Infernal character remains inaccessible.
- Core 7731735: the native-only mixed Biological endpoint now evaluates primary numeric coverage from freshly authorized mixed construction rather than the direct-only coverage check. Recognized scoped attack fields do not suppress independent primary totals, and the endpoint returns supported Skill proficiency evidence.
- Sheet fcc2a7e: committed native-only Biological constructions are freshly evaluated against the active catalog from their immutable saved proposal. The response must match ruleset, catalog, character, contract, preview status, parent scope and the complete established profile. Only then are current numeric coverage and intrinsic/vision/Skill evidence consumed. The real Red/Bronze PostgreSQL establishment test now also asserts fresh primary ability, training and defense coverage. Historical descriptive features remain independent of current numeric verification.

### Current disposition

| ID | Status after continuation |
| --- | --- |
| EC-01 | Partial: removed further blanket training dependencies and automatic committed-Origin partial classification; genuine unknown sources and other unsupported contributions remain. |
| EC-02 | Partial: native Competency occurrence composition and Class Skill reservation implemented and regression-tested. Complete cross-source/feature matrix and all Origin Skill bonus paths are not established. |
| EC-03 | Prior ordinary typed defense correction remains validated; native equipment interpretation and complete live matrix remain unverified. |
| EC-04 | Prior historical foundational selection correction remains validated; actual historical Conventional Warlock not inspected. |
| EC-05 | Partial: real Red/Bronze fresh numerical coverage now passes exact-pair integration. Construct descriptive characteristics remain readable; static numerical coverage and operating movement integration remain incomplete. |
| EC-06 | Partial: one verified historical bootstrap failure condition corrected with CAS and balance protections. Actual historical Infernal failure not reproduced; initialized-ledger catalog reconciliation remains unresolved rather than resetting balances. |
| EC-07 | Open: fresh level-one initialization remains covered; expanded level-three/five Infernal Warlock end-to-end test was not committed because the tool rejected the attempted write. Existing Core ledger tests do not replace that acceptance case. |
| EC-08 | Partial: additional specific historical ledger/projection diagnostics; complete dependency-level UI and error classification not validated. |

### Exact code candidates and validation

Core `7731735e28f16d3c03427b7865461a730d9010ed`; Sheet `fcc2a7ec618f6352c47e12d18cf597c9249ac40a`; Site unchanged `aa15e85c5edf032275320b20442fe6c09501be5f`. The integrated workflow is pinned to this exact Core and Site. The following seven applicable workflows completed successfully on the respective code candidates; other workflows retain their own historical pins.

| Workflow | Run |
| --- | --- |
| Core rewrite structure | [46242412333](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46242412333) |
| Core public native API CI | [46242412331](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46242412331) |
| Sheet validation | [46242696954](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46242696954) |
| Native contract smoke | [46242696941](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46242696941) |
| Pinned Pillar 2 integration | [46242696906](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46242696906) |
| Isolated Pillar 2 browser | [46242696878](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46242696878) |
| Integrated exact candidate validation | [46242696944](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46242696944) |

Intermediate ledger candidate c32282a passed all five applicable Sheet workflows, including exact-pair integrated run 46242057677. No local .NET or authenticated development browser execution; the remote CI results and disposable fixtures are not evidence about the actual historical records. This documentation-only follow-up is distinct from the validated source revision.

**Recommendation:** hold both drafts. Remaining scope includes Construct static/operating projection, complete training-source acceptance, initialized ledger reconciliation if necessary, targeted limited-use Infernal Warlock end-to-end validation, and live historical character acceptance. No schema migration or new game-mechanical formula introduced.


## 9. Continuation — Construct, limited-use ledger, and fixed Skill modifiers

### Implementation

- Core 5cfb17b and Sheet 5e423bd: static Construct type, size, and primary numerical coverage are projected from the freshly evaluated, matched committed assembly. Known installation traits no longer require operating certification to establish independent numerical coverage. The native reference Medium Construct passes ability, training, HP, and defense coverage checks. Movement remains unavailable pending actual operating state; the nominal installed locomotion speed is not an effective walking speed. Protective surfaces without an applicable native defense calculation remain a genuine unresolved contribution. Real PostgreSQL establishment/reload checks exercise the static projection path.
- Core fc10dc0 and Sheet 44708ad: native innate-resource failures retain a bounded reason code through the host, Sheet operation, and user-visible ledger error. No failed operation is treated as a committed result.
- The real Infernal Warlock PostgreSQL integration case now establishes a level-two character, exercises a historical committed catalog fingerprint, initializes under the current native catalog without altering the immutable profile, advances to levels three and five, spends Hellish Rebuke and Darkness, rejects an exhausted use without revision change, preserves expended uses on Short Rest and advancement, restores both pools on Long Rest, reloads the balances, and confirms Pact Magic remains independent. The fixture supplies Class history through the real store, not through the player advancement UI. The actual historical live Infernal record was not accessible.
- Core 4ff7516 / f9c7ce6 and Sheet 8234b21: fixed numerical Skill modifiers from the native passive Origin projection enter the ordinary effective calculation as distinct earned occurrences. Core validates source occurrence identity and target, composes a supported fixed modifier before leaf and composite Skill evaluation, and reports a specific unsupported dependency for unresolved overlaps rather than inventing a stacking rule. Elf rest/sleep traits do not suppress unrelated numerical coverage. The Sheet consumes native typed modifiers from the matched profile, preserves source attribution, and does not add the same modifier to separately supplied complete verified inputs. Native tests exercise fixed bonuses, composites, duplicate rejection, overlap rejection, and genuine Elf coverage; the Sheet test exercises the typed request boundary.

### Current disposition

| ID | Status |
| --- | --- |
| EC-01 | Partial: ordinary numeric inputs and several independent source paths corrected. Remaining broad coverage/unavailable-source conditions need review, including genuinely pending choices versus current-state inputs. |
| EC-02 | Partial: Competency grants, Class Skill reservation, and fixed Origin Skill modifiers are natively composed. Full ordinary source/configuration matrix and other supported feature-grant/choice paths are not exhaustively accepted. An early empty-build shortcut also warrants review for Upbringing-only and manual-training-only state. |
| EC-03 | Ordinary typed defense correction implemented and regression-tested. Unpublished/unsupported equipment and protective-surface effects remain unresolved; live historical matrix unverified. |
| EC-04 | Historical foundational-selection compatibility correction implemented and tested with fixtures; original affected live record unavailable. |
| EC-05 | Biological and Construct static projection implemented and exact-pair tested. Operating movement and mechanically unresolved physical protection are not fabricated. Independent live acceptance remains outstanding. |
| EC-06 | Historical uninitialized Infernal ledger correction now verified with real Core HTTP and PostgreSQL. Original affected record unavailable. Initialized historical ledger reconciliation still requires appropriate historical evidence rather than automatic reset. |
| EC-07 | Real positive limited-use ledger expenditure, exhaustion rejection, advancement, recovery and reload integration passed. Actual player-UI level-three/five end-to-end interaction has not been independently exercised. |
| EC-08 | Partial: bounded ledger failure reasons, modifier overlap/duplicate and Construct movement diagnostics added; broader dependency-level UI review remains. |

### Exact candidate validation

Core `f9c7ce6d33ab7f2739ddee217f6d2b1f4c3d32c4`; Sheet `8234b216bf7a5781b6374b693ef022cdf9ec68bd`; Site unchanged `aa15e85c5edf032275320b20442fe6c09501be5f`.

| Workflow | Run | Result |
| --- | --- | --- |
| Core structure | [46244846122](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46244846122) | Success |
| Core native API CI | [46244846115](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46244846115) | Success |
| Sheet validation | [46244918321](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46244918321) | Success |
| Native contract smoke | [46244918219](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46244918219) | Success |
| Pinned Pillar 2 integration | [46244918234](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46244918234) | Success |
| Isolated Pillar 2 browser | [46244918270](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46244918270) | Success |
| Integrated exact candidate validation | [46244918240](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46244918240) | Success |

All seven applicable workflows completed successfully on the code candidates; three specialized Sheet workflows skipped. Only the integrated workflow is represented as the exact new-pair and Site validation; other workflows retain their respective pins.

Intermediate static Construct exact-pair run [46244191108](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46244191108) passed. Intermediate ledger exact-pair run [46244476813](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46244476813) passed native projection and establishment, including the new real Infernal ledger case, but failed guided browser acceptance on the Wisdom ability-save Replace-button wait (45-second timeout). The failure did not recur on the latest exact candidate. Its cause was not independently established; do not describe the intermediate workflow as a pass.

### Remaining work and disposition

The changes materially extend the native data path, rather than simply suppressing presentation labels. The complete training-source configuration matrix, remaining collection-wide dependency logic, live historical character acceptance, and full UI resource/diagnostic acceptance remain outstanding. No authenticated development browser or production database was used. GitHub Actions executed tests on disposable fixtures. No main merge, deployment, schema migration, or new Construct power/fuel rule was performed. Both PRs remain drafts. Hold merge pending remaining implementation and acceptance; the documentation-only report commit is distinct from the tested code candidate.


## 10. Continuation — Ordinary saved training and current-state dependencies

### Corrections

- Core `08550006a93231f677a8c62d348a4024ce3556e5`, Sheet `e66e92d5be34d8e4cf3b4571ac71db5533504805`: distinguish prospective unselected Life Experience training choices from unresolved submitted or authored current contributions. The existing native response retains the prospective target list and adds `unresolvedAppliedTrainingTargetIds`; explicit null still indicates unknown coverage. Unselected Class Skill and duplicate replacement choices remain visible, but no longer qualify every potential recipient's current value. Invalid submitted targets, unknown actual coverage, and real unavailable contributions remain explicit. Removed the obsolete provisional training flag initialized from manual or committed-Origin state and subsequently overwritten.
- Ordinary empty-build detection now includes saved Upbringing and manually allocated ranks/proficiency. No Class, absent Life Experience sources, and unresolved unrelated choices no longer prevent independently available training state. Unmapped saved training identities receive their own diagnostic instead of a blanket dependency.
- Native ordinary Competency projection checks occurrence reuse across the entire request before applying the approved AddRank reducer per discipline. An invalid Smithing occurrence does not erase a valid independent Cooking grant. Cross-target reuse is rejected for both affected targets. No duplicate proficiency policy, rank progression rule or governing ability changed.
- Core `acdb9fb206af11f4c62b496afb0fde2dde1e2ba3`: Guild Artisan previously failed its ordinary finite craft choice because the saved-source context always rejected the narrative constraint. The authenticated saved craft selection declares the character's guild trade. Validate the exact authored choice, crafting-method category and selection count, then grant the existing one rank with no automatic proficiency. No separate employment certificate, equipment acquisition or language authorization is implied.
- Sheet `fe6182efd0813f9dd89853c3b77f25d7d988e929`: preserve independent abilities when a historical base-score identity is unrecognized or duplicated. Ambiguous duplicate abilities are omitted from the native request rather than silently choosing an arbitrary score. Core calculates independent inputs; diagnose the invalid identities. Added real HTTP/PostgreSQL save/reload regression for Guild Artisan Smithing: earned rank 1 + manual allocation 2 = persistent level 3, not proficient, no inventory granted, no mutation during read.

### Ordinary source matrix

Actual native catalog, native Life Experience resolver and native character kernel through the ordinary Sheet bridge, not synthetic numerical totals or a complete-character certification provider. All twelve combinations passed:

| Sources | Class absent | Class partial | Class configured |
| --- | --- | --- | --- |
| Neither selected | Pass | Pass | Pass |
| Aristocratic Upbringing only | Pass | Pass | Pass |
| Soldier Background only | Pass | Pass | Pass |
| Both | Pass | Pass | Pass |

Each case checks independent Cooking level and proficiency, allocated Hide rank and governing-ability total, and Arcana before and after the Class choice. Applicable source proficiencies are asserted. Core unit tests separately cover duplicate replacement, affected competency isolation and invalid cross-target reuse. The matrix is not a live UI interaction test; the existing separate browser acceptance and earlier native/custom Origin tests also ran. Full Origin × Life Experiences × Class × feature Cartesian coverage was not attempted.

### Current exact validation

The first pair (Core 0855000; Sheet e66e92d) passed both Core workflows and all five applicable Sheet workflows. Exact-pair integrated run [46246059767](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46246059767) logged all twelve matrix cases and passed native projection, establishment and browser acceptance.

The second source pair (Core acdb9fb; Sheet fe6182e; unchanged Site aa15e85c5edf032275320b20442fe6c09501be5f) passed all five applicable Sheet workflows:

| Workflow | Run | Result |
| --- | --- | --- |
| Sheet validation | [46246477723](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46246477723) | Success |
| Native contract smoke | [46246477719](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46246477719) | Success |
| Pinned Pillar 2 integration | [46246477611](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46246477611) | Success |
| Isolated Pillar 2 browser | [46246477687](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46246477687) | Success |
| Integrated exact candidate validation | [46246477715](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46246477715) | Success |

Integrated establishment passed 23 tests, including the new real persisted Guild trade test; all twelve source matrix cases passed again. Other historical-pin workflows are not represented as exact new-pair validation. Three specialized workflows skipped.

Core acdb9fb structure validation passed ([46246257322](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46246257322)); native API CI [46246257324](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46246257324) failed only the new Guild HTTP test at authentication (fixture actor was a non-GUID). Core `a4bfb94494e066b0f178bdc27def9297fb45d06f` corrects **only** the test fixture to use a valid ordinary non-DM identity. No production source changes between acdb9fb and a4bfb94. The corrected Core structure run [46246558746](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46246558746) passed; corrected native API run [46246558693](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46246558693) was completed with conclusion success. The integrated workflow pin is updated to the corrected Core revision in this documentation/pin-only commit; the exact new revision pair requires its own workflow result. The prior exact code-pair evidence remains valid for the unchanged production code.

### Remaining disposition

| ID | Status |
| --- | --- |
| EC-01 | Ordinary projection and pending-choice gates substantially corrected; unknown actual source coverage and unsupported effects remain genuine dependencies. Remaining reviewed special authorization paths are not all ordinary projection paths. |
| EC-02 | Twelve-case ordinary training matrix passed; fixed Origin modifier, Class/source duplicate, native Competency, and Guild Artisan rank paths implemented. Full gameplay roll acceptance and applicable supported feature combinations still require targeted verification. |
| EC-03 | Ordinary typed defenses implemented and tested; unsupported equipment/protection and live manual-item/condition sequence remain unverified. |
| EC-04 | Historical foundational selection compatibility implemented and fixture-tested; actual historical Conventional Warlock record unavailable, precise original failure not established. |
| EC-05 | Supported Biological and static Construct projection implemented and integration-tested. Live operating movement remains explicitly unresolved; other supported Origin numerical contributions (including existing level-derived HP trait integration) warrant further work. |
| EC-06 | Historical uninitialized ledger compatibility tested; actual historical Infernal record and request/response unavailable. Initialized-ledger catalog changes remain explicit rather than resetting balances. |
| EC-07 | Native expenditure, depletion, advancement, recovery and persisted independence passed; complete targeted player UI threshold verification outstanding. |
| EC-08 | Source/choice/invalid-identity and ledger diagnostic improvements implemented; broad actual source-read failure still needs specific historical inspection and UI acceptance. |

Remaining baseline qualifications are limited to actual unavailable source coverage, unresolved applied Life Experience targets, invalid saved Class/duplicate choices that lack an independently established proficiency, unsupported Origin training coverage, old-Core composition limitations, actual failed native values, and explicitly provisional ability improvements. A pending unselected finite choice on the new contract does not itself generate a row baseline. The legacy compatibility paths remain until the coordinated native contract is deployed; remove them only when safe for supported versions.

No main branch, deployment, live character, persistence schema, new rule formula, or Construct fuel/operating policy was modified. GitHub Actions ran the tests in disposable environments. The original two historical live records and targeted complete gameplay/browser scenario matrix remain inaccessible here. Hold both drafts pending remaining review/implementation and exact final candidate acceptance.
