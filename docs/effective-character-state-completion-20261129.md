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
