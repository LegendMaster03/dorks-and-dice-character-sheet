# Effective Character State Completion — 2026-11-29

**Disposition: current-character implementation and subsequent self-review corrections accepted by automated validation; ready for independent development acceptance review.** See §10 for the superseding exact validated code revisions and tests. Both development PRs remain drafts. Merge and deployment require explicit approval.

## 1. Scope and revisions

The assignment originally included compatibility with historical saved characters. The project owner subsequently clarified that the ruleset and tools remain in active development and do not require support for existing characters. EC-04 and the backward-compatibility portion of EC-06 are removed from acceptance scope. No migration, legacy record repair, or historical-character recreation is required. Persistence, reload, resource preservation, native validation, authorization and transaction integrity remain required for current characters.

| Repository | Verified starting and unchanged main | Exact validated code candidate |
| --- | --- | --- |
| Character Sheet | 111e7e1e6ec52a083470ee1650135830bdd42c59 | 09e7de62a2f72f022023e90e05d4695a2a187304 |
| Rules Core | f9a6762cee5f299d1e97e0a4c2b92d9e3c4235bf | 2f425ba5e7d01af7178e61d7336c8a30f7a73367 |
| Site | aa15e85c5edf032275320b20442fe6c09501be5f | unchanged |

Development branch in each modified repository: `fix/effective-character-state-completion-20261129`. Draft PRs: [Character Sheet #97](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/pull/97), [Rules Core #230](https://github.com/LegendMaster03/dorks-and-dice-rules-core/pull/230). This report is a documentation-only descendant of the validated Sheet code candidate; Git history retains the preceding incremental reports and intermediate validation evidence.

No main modification, deployment, live character mutation, database schema migration or new game-mechanical policy was performed. All three main revisions were verified again before this report.

## 2. Defect disposition

| ID | Disposition | Confirmed cause and correction |
| --- | --- | --- |
| EC-01 | Implemented for ordinary supported state | Blanket certification, manual-state and prospective-choice gates were qualifying independently calculable values. Ordinary owned saved inputs now feed native projection. Unselected choices remain visible without generating missing contributions; actual missing or rejected effects remain explicit. |
| EC-02 | Implemented for supported native training; acceptance matrix passed | Source-local Competency aggregates were added in Sheet, Class selections were evaluated after cross-source replacement, and fixed Origin Skill bonuses were not consumed. Core composes distinct raw grants, manual allocations and selected Class Skills, validates occurrence reuse, and applies fixed modifiers before composite totals. |
| EC-03 | Implemented; browser acceptance passed | Unconditional equipment-verification diagnostic and defense baseline flag incorrectly qualified sufficient ordinary typed contributions. Both removed. Four native profiles use existing formula; manual armor/shield, unarmored, equipment state and conditions tested. |
| EC-04 | Out of scope | Historical compatibility requirement withdrawn. The ordinary saved foundational-selection path remains valid without a separate choice record for fixed benefits. No legacy migration or investigation required. |
| EC-05 | Implemented for supported static and numerical Origin characteristics | Custom description was coupled to numerical evidence, and mixed/Construct numerical coverage was incomplete. Exact saved configuration, configured parameter provenance, current native reconstruction and typed supported contributions are consumed. Operating movement and physical protective effects without approved calculations remain explicitly unresolved. |
| EC-06 | Current initialization implemented; historical portion out of scope | Cross-catalog bootstrap migration was prototyped then removed after scope clarification. Current ledger uses matching ruleset and committed profile, checks revisions, and reports bounded native rejection reasons. No silent balance reset. |
| EC-07 | Implemented and accepted in integration and isolated browser | Real Infernal Warlock from level one through five using normal player advancement service, not direct store bypass in browser. Independent innate free-cast pools, exhaustion, recovery and persistence verified. |
| EC-08 | Improved for identified current failures | Specific applied training, unknown identities, native coverage and ledger rejection reasons replace generic certification and collection-wide warnings where dependencies are known. Actual source unavailability and unsupported mechanics remain explicit. Not an exhaustive redesign of all diagnostic UI. |

## 3. Effective training

- Core receives distinct earned Skill proficiency, fixed Skill modifier and Competency training occurrences. Manual allocated ranks and binary proficiency inputs remain separate. No source aggregate is added a second time in Sheet.
- Core reserves valid selected Class Skill targets before resolving cross-source replacements. Native duplicate occurrence protection remains; an invalid Competency grant cannot erase valid unrelated disciplines. Explicit proficiency suppression does not remove earned ranks.
- The approved Competency duplicate-proficiency conversion and default level-zero behavior remain unchanged. Persistent levels do not depend on an ability; task abilities are activity-check inputs only. No Skill governing ability changes, Skill catalog redesign or new rank budget/stacking policy.
- Saved-source Life Experiences distinguish prospective choices (`unresolvedTrainingTargetIds`) from actual unresolved current contributions (`unresolvedAppliedTrainingTargetIds`). Explicit null still means unknown coverage. An unselected replacement or Class choice is not an earned modifier. Current training-only or Upbringing-only characters reach projection.
- A saved Guild Artisan craft choice is an ordinary declaration of the character's trade, not a separately certified fictional event. Validate the native crafting-method category and count. Real HTTP/PostgreSQL regression verifies one earned Smithing rank plus two allocated ranks gives level 3, not proficient, with unchanged inventory and no write during projection.
- Fixed Origin bonuses reach leaf and composite native Skills. Duplicate occurrence and ambiguous overlap without approved stacking rules remain explicit. An ambiguous saved ability identity does not remove unrelated valid scores.

Actual native kernel and ordinary Sheet bridge matrix, all twelve cases passed:

| Life Experiences | Class absent | Class partial | Class configured |
| --- | --- | --- | --- |
| None | Pass | Pass | Pass |
| Aristocratic Upbringing only | Pass | Pass | Pass |
| Soldier Background only | Pass | Pass | Pass |
| Both | Pass | Pass | Pass |

Assertions include allocated Hide, Arcana before/after Class selections, Cooking level/proficiency, source-specific training, and applicable native duplicate handling. Separate browser test verifies Street Raised/Sage/Criminal choices and actual roll controls, nested Skills, and task-specific Competency activity modifiers.

## 4. Ordinary defenses

Native typed contributions require governing ability and applicable size, not independently certified equipment. The browser uses a current Medium Orc Warlock, Dexterity 14, with no extra defense effects.

| State | Normal | Touch | Flat-footed | Touch flat-footed |
| --- | ---: | ---: | ---: | ---: |
| Unarmored | 12 | 12 | 10 | 10 |
| Manual armor +2 | 14 | 12 | 12 | 10 |
| Armor +2, shield +1 | 15 | 12 | 13 | 10 |
| Shield removed | 14 | 12 | 12 | 10 |
| Armor removed | 12 | 12 | 10 | 10 |

All four ordinary labels are unqualified when sufficient inputs exist. Equipped/attuned manual item permutations, custom condition, applicable native condition and removal preserve independent primary numbers. Manual entries are valid inputs, not proof of undefined automatic item effects. The incomplete native ordinary item catalog and unmodeled protective surfaces are not fabricated into AC.

## 5. Origin projection

Established custom descriptions come from the exact committed profile, not draft offers or a generic source description. Biological and initial Construct numerical projection freshly reconstruct the saved proposal against the active catalog and require the complete matched profile. Read-only evaluation is not a new creation receipt.

- Real Red/Bronze Biological persistence test establishes the actual native recombined Breath Weapon. Feature projection uses fire damage and cone geometry, including authored dimensions. Configured parameter provenance resolves through contributing candidate and ancestry identity; the canonical trait source remains Dragonborn while the damage type is attributed to Red and the area to Bronze. Unselected offers are never additional grants.
- Real Medium Construct persistence test consumes static creature type, size and independent numerical coverage. Nominal installed movement is not current walking speed. Physical protective surfaces without an approved native formula remain separate. No fuel, contextual power or operating policy was invented.
- Canonical fixed Origin Skill modifiers and selected Skill proficiency enter ordinary native training.
- Existing native Level-Based Vitality and Abyssal Fortitude formulas now enter maximum HP once, evaluated at the native resolved total character level. The existing per-level class Hit Die gains remain unchanged. The separate training preview rejects a precomposed Origin HP input to prevent double award. Scoped Dwarven healing/Tremorsense, Potent Venom and Chthonic Life Siphon do not withhold unrelated static primary values.

Native exact-pair fixture HP, with identical ordinary class history and ability inputs:

| Origin, Warlock | Level 1 | Level 5 |
| --- | ---: | ---: |
| Orc | 10 | 34 |
| Dwarf | 11 | 39 |
| Abyssal Tiefling | 11 | 36 |

Chthonic Warlock level one remains 10. Missing/invalid die history still withholds maximum HP without erasing independent values.

## 6. Innate resources and historical-scope removal

The cross-catalog initialization branch, separate ledger-versus-Origin fingerprint persistence fields and historical compatibility-only test were removed. Ordinary matching current-catalog ledger operations retain authenticated actor and character ownership, exact Origin/profile/source-draft identity, root mutation CAS and ledger revision CAS, create-once and event checks. Mismatched catalog state is rejected without automatically resetting balances. No migration is introduced.

Real Core HTTP/PostgreSQL current Infernal Warlock fixture initializes at level one, synchronizes each level to five, depletes Hellish Rebuke and Darkness, rejects exhausted use without revision mutation, preserves expended use through Short Rest and advancement, recovers both on Long Rest and reloads balances. Pact Magic is unchanged. The isolated browser also follows the normal player advancement preview/apply path with eligible selected Patron, Pact and Invocation options; checks configured Charisma, Fire Bolt, Thaumaturgy, Hellish Rebuke and Darkness availability, and uses the actual ledger synchronization, free-cast and rest controls. The exhausted direct API request verifies the specific reason. This is entitlement/usage acceptance, not executable spell effects.

## 7. Native contract changes and retained boundaries

Ordinary character request adds optional `earnedCompetencyTraining`, `suppressedCompetencyProficiencies`, `earnedSkillModifiers` and `originHitPointContribution`; capabilities advertise supported composition. Existing Skill composition and duplicate contracts remain. Native Life Experience response adds the applied-dependency target list. Biological previews expose fixed modifier/HP coverage and typed evidence; Construct previews expose partial static intrinsics and coverage. Ledger host returns bounded rejection reasons.

Retired unconditional defense certification and blanket prospective-training qualification. Legacy fallback behavior for older Core capability negotiation is conservative, not a requirement to migrate existing characters. No ordinary projection invokes a whole-character certified training provider. Existing separate authority-sensitive operations, scope checks, authentication, item acquisition validation and concurrency protections are not removed. Character Sheet still owns persistent state and presentation; Core owns formulas.

Remaining genuine limitations:
- Unpublished classes/subclasses, feats, spell execution, and item definitions are not invented. Human Adaptable Learning rank allocation history/rank caps and Origin Feat catalog are separate unfinished rules; no speculative automatic allocation.
- Explicitly unresolved Origin characteristics/overlapping modifiers, unknown native source evaluation, invalid submitted choices and unavailable mechanical effects can still qualify the specifically dependent result. Pending ASI values may be provisional where applicable; unrelated unselected choices do not invalidate current values. Unsupported actual effects may require table adjudication.
- Construct operating movement/power/fuel/load effects and unmodeled physical protection remain unresolved, not assumed zero or available.
- The configuration matrix covers representative supported current sources and Class states, not an exhaustive Cartesian product of every Origin, feature, class, campaign ruling or unpublished mechanic.
- No authenticated live development acceptance or production data inspection was performed. Isolated browser jobs ran real pinned Site/Core/Sheet against disposable records. Full targeted live Red/Bronze/Construct feature inspection and Harvesting/Manufacturing gameplay walkthroughs are appropriate independent acceptance checks; no claim of a separate manual live retest. Historical characters are explicitly not required.

## 8. Final automated validation

Exact validated production code revisions in §1. Both Core workflows and all five applicable Sheet workflows succeeded. Three specialized Sheet workflows skipped; skipped is not passed. Only the integrated workflow is explicitly pinned to the exact new Core and unchanged Site candidate; other workflows retain their respective pins.

| Workflow | Run | Result |
| --- | --- | --- |
| Validate Rules Core Rewrite Structure | [46248249517](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46248249517) | Success |
| Rules Core Phase 3B Public Native API CI | [46248249447](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46248249447) | Success |
| Real Native Core / Character Sheet Contract Smoke | [46248791298](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46248791298) | Success |
| Pillar 2 / Pinned Current Core and Sheet Integration | [46248791401](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46248791401) | Success |
| Integrated Functional Completion / Exact Candidate Validation | [46248791295](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46248791295) | Success |
| Validate Character Sheet | [46248791300](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46248791300) | Success |
| Pillar 2 / Isolated Three-Service Browser Acceptance | [46248791324](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46248791324) | Success |

Core full suite: 1,084 Mechanics tests, 206 Host tests and 857 Python tests passed (run 46248249447), plus structure, image and public API checks in the workflow. Exact Sheet integrated workflow [46248791295](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46248791295) passed native projection, PostgreSQL establishment and isolated browser acceptance, including the real source-attribution regression and expanded Infernal/defense scenarios.

Intermediate validation findings retained for transparency: the earlier guided Wisdom save timed out once and did not recur on subsequent complete candidates; cause not established. Guild Artisan HTTP fixture initially used an invalid actor identity, corrected to a valid ordinary non-DM actor. Initial Origin HP test exposed Dwarven unrelated scoped fields; corrected with targeted coverage and verified real native HP. The first attribution integration exposed the distinction between canonical Dragonborn occurrence and ancestry contributor identity; corrected and revalidated. No failed intermediate run is counted as a successful final run.

Representative workflow commands (full flags, database and service setup in the workflow files):
- Core: `dotnet restore RulesCore.slnx`, `dotnet build RulesCore.slnx -c Release --no-restore`, `dotnet test RulesCore.slnx -c Release --no-build`, `python3 -m unittest discover -s tests -p 'test_*.py' -v`.
- Sheet: `npm run build` in the client; `dotnet test dorks-and-dice-character-sheet.slnx --configuration Release --no-restore -p:BuildClient=false`.
- Integrated native: `dotnet run --project tests/NativeCoreContractProbe/NativeCoreContractProbe.csproj -p:RulesCoreCheckout="$GITHUB_WORKSPACE/rules-core" -p:DefineConstants=FUNCTIONAL_A_PROJECTION -- "$GITHUB_WORKSPACE/rules-core/data/rulesets"`.
- Integrated establishment: `dotnet test tests/CharacterSheet.IntegrationTests/CharacterSheet.IntegrationTests.csproj` with the exact workflow filter, constants and disposable PostgreSQL.
- Integrated browser: build pinned Site/Core/Sheet, then `python tests/browser/functional_e_guided_acceptance.py` with isolated services and Chromium. Evidence artifacts retained with the run.

## 9. Recommendation and deployment

Ready for independent current-character review of the coordinated candidate, not automatic production approval. The previous compatibility blockers are retired. Remaining unpublished/undefined game mechanics are scope limitations, not grounds to invent substitutes or block independently supported ordinary calculations. The final assessment should concentrate on fresh current Orc Warlock, training composition and rolls, Red/Bronze/Construct feature presentation, Infernal limited-use resources, and representative Harvesting/Manufacturing operation.

Keep both PRs unmerged until explicit approval. If approved, coordinate Rules Core before Character Sheet because the new Sheet consumes the new typed capabilities. Site is unchanged. Main deploys to development; no migration required by these changes. No production or historical character mutation performed.


## 10. Self-review and corrections — superseding candidate

The user requested a self-review and correction pass before independent acceptance. The revised code pair below supersedes the earlier candidate in §1; §8 records the previous successful validation, not the latest run.

| Repository | Reviewed and validated code revision |
| --- | --- |
| Rules Core | `0183641162002580367ef5075e26a2296f78d250` |
| Character Sheet | `82775d53eb271aff923059b49e9bb8b14478df05` |
| Site | Unchanged, `aa15e85c5edf032275320b20442fe6c09501be5f` |

### Findings and fixes

1. The ordinary cross-source Skill duplicate replacement composer discarded all submitted replacements after any rejection and rediscovered the whole choice set. This removed independently valid saved training. Ordinary projection now retains independent valid alternatives, reports rejected selections on their actual slots, and rejects simultaneous otherwise-eligible replacements for the same target together. An ineligible singleton or excess selection cannot block an unrelated valid replacement. Strict complete composition retains its previous rejection contract.
2. A malformed earned Skill occurrence previously caused all source Skill composition to fail, including valid independent grants. Validate occurrences before reserving Class choices; reject all reuse of a grant occurrence across targets; withhold identified affected proficiency and total where no independent valid proficiency exists. Composite checks inherit unavailable child totals. Valid unrelated grants and ordinary numeric values remain available. Explicit proficiency suppression does not turn an earned original into a free Class choice.
3. The effective grant list included pending duplicate occurrences as though each were a composed proficiency. It now excludes pending replacement occurrences; the original proficiency is still applied exactly once. Sheet exposes the native reason when an earned proficiency is unresolved. No new rank or proficiency combination policy.
4. Valid current Halfling and Gnome profiles still withheld primary calculations because the coverage classifier treated scoped rerolls, fear-related advantage, traversal and temporary invisibility as unknown static numeric effects. Reviewed recognized native trait fields and separated these from primary numeric dependencies. Also classified authored natural-weapon and limited wing movement fields as scoped rather than unconditional primary modifiers. No automatic reroll, contextual advantage, invisibility, flight execution or size modifier is implied. Real Halfling and Gnome native and Sheet projection tests prove static Strength and Listen remain available, with Keen Hearing adding +2 to Listen and unknown Small size defense contribution not invented.
5. Removed the compatibility-only historical Class Skill row qualification. Non-native input remains unmapped rather than automatically interpreted as proficiency. This is consistent with the owner's current-character-only requirement; existing general validation and diagnostic behavior remain.

These changes are deliberately bounded to ordinary calculation and the existing recognized Origin trait shapes. The strict acquisition/authority-sensitive composition path remains distinct. The source-local authored duplicate-selection ordering was not redesigned. Undefined current mechanical effects remain unresolved; no historical migration or obsolete-record repair is required.

### Validation

| Workflow | Exact run | Result |
| --- | --- | --- |
| Validate Rules Core Rewrite Structure | [46249702920](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46249702920) | Success |
| Rules Core Phase 3B Public Native API CI | [46249702935](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46249702935) | Success |
| Real Native Core / Character Sheet Contract Smoke | [46249819375](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46249819375) | Success |
| Pillar 2 / Pinned Current Core and Sheet Integration | [46249819405](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46249819405) | Success |
| Validate Character Sheet | [46249819399](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46249819399) | Success |
| Integrated Functional Completion / Exact Candidate Validation | [46249819318](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46249819318) | Success |
| Pillar 2 / Isolated Three-Service Browser Acceptance | [46249819384](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46249819384) | Success |

Latest Core suite: 1,088 Mechanics, 206 Host, 857 Python tests passed (2,151 total). Latest integrated Sheet run [46249819318](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46249819318): native projection (12 ordinary training configurations and new Halfling/Gnome static projection), all 23 PostgreSQL establishment tests, and isolated browser acceptance passed. The prior current Infernal Warlock and defense browser coverage was rerun. Other workflows retain their own dependency pins. Three specialized workflows skipped. Four code commits changed six Core files and three Sheet files relative to the prior reviewed heads. The report commit is documentation only.

**Recommendation:** ready for independent current-character acceptance review on the revised code pair. This is a self-review, not independent live acceptance. No separate authenticated live browser or Harvesting/Manufacturing gameplay walkthrough was performed; existing real-kernel crafting/harvesting contract checks passed. Scoped effects and unfinished rules still require manual adjudication where no approved native execution exists. Historical compatibility remains out of scope. No main branch modification, deployment, live record mutation or database schema migration.
