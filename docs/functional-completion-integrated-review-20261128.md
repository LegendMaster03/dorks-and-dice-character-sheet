# Integrated functional completion review — 2026-11-28

## 1. Exact input revisions

Disposition: **partial integration and remediation; acceptance incomplete. Do not merge or deploy.** The five Character Sheet branches and their handoffs were inspected, along with the original functional acceptance findings, architecture/design material, relevant source changes, dependency branches and test evidence. This is a checkpoint, not an exhaustive independent line-by-line review or a complete acceptance execution.

All three main branches matched the assigned baselines when checked:
- Character Sheet: afe1e3395adef65914817d3fdcf2ffbdddcd5a29
- Rules Core: b1def19cdd83c2014e705f59a1b5fd8b6c5e7cbc
- Site: aa15e85c5edf032275320b20442fe6c09501be5f

| Workstream | Exact Character Sheet tip | Exact Rules Core tip (if modified) |
|---|---|---|
| A — Projection | 0e2aedd49bd6a9b387958d8c4bf1f365d62ae9d1 | e31bd9823df3e1e968574c05cbd7ca4d8032aa5e |
| B — Establishment | 81eab186d789a92afd88c950a4a5f754b59890fc | c1f9e35874ac11a34c749ca0d47e1dd57b7e64c1 |
| C — Life Experiences | 25d255f3d76a29babd923c3e0a7cc33b06de33f7 | dca683bdfa461d0960338747b4b28d56182fd591 |
| D — Gameplay | f7cc4f9f9f1736238895bd72b1102b634b75915d | Baseline |
| E — Guided Creator | ed46eca5489bfa6fcb587b695b561d18f60afdee | Baseline |

The actual merge bases of all five Sheet branches and all three changed Core branches were the assigned baselines. No Site dependency branch was required. D's actual tip includes inventory transaction receipt changes after the earlier handoff description; those changes were included.

## 2. Integrated candidate revisions

Integration branch in both modified repositories: feature/functional-completion-20261128.

- Core: 367b4f1cd0c5410f9dc0221e4e89703e970f25d9 — [draft PR #223](https://github.com/LegendMaster03/dorks-and-dice-rules-core/pull/223).
- Sheet source integration: 22c7d1aca7037f4460a9eb12e93619c92b0c595f.
- Exact candidate CI configuration: 2bdd731ef3560c1aa6b75afdb4268d6607a1e41a.
- B/C transaction bridge: 68335762155dc47933fc2f014eb6fb316b60a237.
- Sheet code candidate: ba13ac5a74c7e101114260b0c9ff2ad0c695a470 — [draft PR #89](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/pull/89). This report is a documentation-only descendant of that code candidate.
- Site: aa15e85c5edf032275320b20442fe6c09501be5f, unchanged.

No main branch modifications, merge to main, or deployment were performed.

## 3. Integration and architectural changes

Core: combined 16 distinct changed files from A/B/C. Reconciled shared service registration so that separate Biological and Life Experiences signed authority providers remain independently configured.

Sheet: 105 distinct workstream-changed files, of which 15 were shared. Nonoverlapping blobs were retained at their exact tips; overlapping changes were reconciled against the pinned baseline. Both effective projection and source-specific innate presentation remain present. Native class readiness is retained alongside defense/ability availability. Origin, aggregate, revision and fingerprint checks are performed after the combined projection reads. Gateway and DTO changes, endpoints, DI registrations, domain root, EF model and snapshot, client contracts and guided view were reconciled. The initial CI compiler failure revealed an independently introduced duplicate training gateway method; the consolidated gateway preserves structured rejection responses without treating them as verified authority.

Life Experiences establishment now uses the C verified-plan service through NativeLifeExperienceEstablishmentVerifier and PostgresLifeExperienceEstablishmentWriter, registered at the B establishment boundary. A verified participant is bound to character, root/Origin revisions, fingerprint and serialized source plan. The writer stages through the existing C grant stager under B's shared transaction and does not commit independently. Existing and planned initial Origin paths are distinguished; revision zero is not an assertion of an existing Origin. Rejected native responses retain diagnostic codes. A verified source plan alone is insufficient to establish a character: the adapter intentionally reports whole-character-training-composition-unverified pending a prospective whole-character authority provider. It does not silently mark the lifecycle complete.

An exact candidate workflow (.github/workflows/functional-completion-integrated.yml) pins Core and Site; it runs the native projection probe, establishment persistence tests and an isolated guided-browser scenario. Historic workstream-specific and Pillar 2 workflows are retained; their success is not evidence that all integrated scenarios have run. The integrated workflow should be reviewed for branch scoping and maintenance before merge.

## 4. Defects found and corrected

| Defect | Remediation / residual |
|---|---|
| Duplicate training gateway interface/implementation | Removed duplicate; preserved structured 422 result handling. Corrected candidate builds in native and establishment jobs. |
| B establishment had no C production participant | Registered verifier and transactional writer; reused existing stager. Synthetic verified fixture now exercises aggregate transaction, stale plan rejection and replay. Real full establishment remains blocked by missing cross-source authority. |
| Potential stale projection after innate reads | Reconciled final snapshot check after combined reads. |
| Conflicting model/registration/client edits | Combined both branches' fields and endpoints rather than selecting one side. |
| D handoff understated later receipt implementation | Included SQL receipt migration and transaction changes; client still does not supply durable per-attempt identity. |
| Earlier F-06/F-09 readiness/display defects | E fixes retained, browser acceptance not yet confirmed. |

No rule content was published or manufactured, no fixture-based evidence was installed as production authority.

## 5. Automated commands and results

Local Git checkout and .NET SDK execution were unavailable in the session (GitHub DNS failure and missing dotnet). Source integration used GitHub's Git object and repository APIs. Executable evidence is from GitHub Actions, not local tests.

Reproduction entry points:
- npm run build (Sheet client, working directory configured in CI).
- dotnet restore; dotnet test for the Sheet solution with BuildClient=false, as configured in Validate Character Sheet.
- Exact projection: dotnet run on the projection probe with -p:RulesCoreCheckout=<pinned Core checkout> -p:DefineConstants=FUNCTIONAL_A_PROJECTION.
- Exact establishment: dotnet test on CharacterSheet.IntegrationTests with the workflow's filtered establishment tests, -p:RulesCoreCheckout=<pinned Core checkout>, and -p:DefineConstants=PILLAR2_PHASE5_ORIGIN%3BPILLAR2_CURRENT_ORIGIN%3BFUNCTIONAL_B_ESTABLISHMENT.
- Exact browser: python tests/browser/functional_e_guided_acceptance.py in the isolated three-service harness.
- Core structure and native API test entry points: see linked exact-commit workflow logs for the executable commands and environment.

| Workflow | Result at review checkpoint |
|---|---|
| [Core structure 46200628512](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46200628512) | Success, integrated Core |
| [Core native API 46200628492](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46200628492) | Success, integrated Core |
| [Initial Sheet exact integration 46200987852](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46200987852) | Projection and establishment compilation failed CS0111; corrected in later commit |
| [Sheet native smoke 46201123908](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46201123908) | Success, corrected candidate |
| [Historical pinned integration 46201123914](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46201123914) | Success, corrected candidate; historical pin, not full exact acceptance |
| [Exact integrated 46201123904](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46201123904) | Projection success; establishment 21 passed, 0 failed, 0 skipped; browser failed: Warlock patron select_option timed out after 45 seconds |
| [Full Sheet validation 46201123933](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46201123933) | Success, corrected candidate |
| [Historical isolated browser 46201123928](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46201123928) | Success, corrected candidate; historical pin |

The exact browser failure occurred waiting for the patron select inside [data-player-advancement=true] / [data-advancement-choice=native-option.class.warlock.patron]. This is an observed failed acceptance step; the underlying application versus test-harness cause was not established. The earlier historical browser suite passed. The complete exact workflow therefore failed despite its two successful mechanical and persistence jobs.

Projection probe reported Warlock level 1 HP 10, level 5 HP 34, Rogue level 1 HP 10; fingerprint 319e88eaa691a9b59f76e4d66fd7bacc6c5757bd07a0b486761f50cd8034c478. This is fixture-level native mechanical validation, not sequential level advancement by a player. Establishment tests cover persistence and transaction scenarios under controlled authorities, not production signed end-to-end establishment. Branch-specific B/E jobs skipped in corrected candidate; not passes.

Test review: retained authorization, replay, stale-revision, fingerprint, migration and rollback coverage. Modified the C fixture to exercise the actual B/C adapter instead of only the independent persistence path. No general test-suite consolidation was performed; exhaustive redundancy review remains outstanding.

## 6. Integrated acceptance results

| Scenario | Evidence and disposition |
|---|---|
| Orc Warlock, level 1 to 5 | Native projection endpoints tested at levels 1 and 5; B prior isolated Orc Origin activation succeeded. No successful combined Life Experiences/full establishment or sequential level 1–5 guided/recovery/reload session confirmed. Partial. |
| Red/Bronze Biological | B prior isolated run 46198519540 verified native mixed-heritage/activation fixture; combined Breath Weapon, persisted custom grants and effective projection after reload still require full integrated browser/API proof. Partial. |
| Medium wheeled Construct | B prior isolated run 46198519540 tested 163-point reference Construct installation using generic locomotion; not proof of exact wheel-specific operating session. Production verified source/power and contextual operating authority remain unavailable. Partial. |
| Infernal Tiefling Rogue | Native Rogue projection fixture and D entitlement presentation code retained; no complete signed creation, finite choices, independent ledger progression/recovery or browser verification confirmed. Partial. |
| Gameplay | Projection/native smoke cover some mechanical contracts; complete ability/skill/competency/initiative/save roll modes, damage/healing, conditions/effects, resource recovery, Harvesting award, Manufacturing and inventory/currency session not executed end to end. Partial/unverified. |
| State integrity | Exact establishment suite passed 21 tests, including controlled persistence/transaction paths. Full interrupted operations, cross-session retry, concurrent edits, legacy records, ownership and browser reload matrix not independently executed in full. Partial. |

A historical or isolated fixture result is not counted as integrated end-to-end acceptance. The existing browser workflows are not a substitute for all scenarios above.

## 7. F-01 through F-09

| Finding | Status | Remaining acceptance or blocker |
|---|---|---|
| F-01 Guided establishment | Open, critical | B transaction and C participant exist; prospective cross-source training authority and complete actionable Review/POST UI still absent. Custom profile gameplay consumption not established. |
| F-02 Conventional gameplay projection | Partial, critical | Native primary statistics verified on corrected candidate. Real committed-character gameplay and custom-origin consumption not fully verified. Training/effect/defense evidence remains bounded. |
| F-03 Combined Life Experiences | Partial | Paired source choices and verified-plan/transaction bridge present. Whole-character training composition, legitimate content-block handling and real earned grants incomplete. |
| F-04 Starting equipment | Blocked by native content/contract | Authored but nonexecutable grants; no substitute item or currency award. Verify once executable definitions exist; preserve ordinary inventory independence. |
| F-05 Equipment and learned spell discovery | Native content blocked; UI verification open | Ordinary item and learned spell definitions not published in active catalog; distinguish empty native result from transport/eligibility failures. No invented entries. |
| F-06 Class false completion | Implemented, acceptance pending | E readiness and mandatory choice annotations retained. Integrated browser evidence and progression still required. |
| F-07 Innate spell use | Partial | Direct Origin source entitlement presentation retained; unpublished spell execution withheld; independent trusted runtime ledger/progression not verified. |
| F-08 Harvest quantity and inventory award | Partial | Quantity fix and keyed transaction receipt retained; durable attempt identity absent at client, exact award/reload/retry and Manufacturing browser scenario not verified. |
| F-09 Fresh Biological unavailable label | Implemented, acceptance pending | E distinguishes absence from failed read; integrated browser confirmation outstanding. |

## 8. Remaining Character Sheet defects / integration work

1. Complete production prospective training authority: authorize combined verified source grants, resolve approved overlap policies, preserve provenance and distinguish ranks/proficiency/qualifications/context; do not calculate them as interchangeable bonuses.
2. Connect complete authoritative establishment readiness and mutation to Guided Review. The current receipt GET is not a readiness/requirements contract and does not establish a character. Show actionable blockers for class, Origins, Life Experiences, scores and HP; do not offer a misleading finalization.
3. Project newly established Biological and Construct construction evidence into effective statistics through authorized native interfaces. Direct Origin and prior mixed-DM paths are not automatically valid for these new profiles.
4. Complete supported independent gameplay/resource state transitions and reload/advancement coverage. Resolve supported actions without global suppression for unrelated unavailable mechanics; current evidence is bounded.
5. Use durable Harvesting attempt IDs with the existing inventory transaction receipt; prove duplicate/ambiguous retry protection, quantity retention, award persistence and ordinary inventory behavior. Do not claim the SQL receipt alone is an end-to-end guarantee.
6. Validate current class choice and Life Experiences UI against native requirements and legitimate content blocks; verify stale/fingerprint/authorization failure messaging.
7. Execute complete integrated browser matrix and full test redundancy review, including existing records.

## 9. Remaining Rules Core / shared authority limitations

- Native training composer exists, but production prospective whole-character authorization is missing. This is a shared integration/authority gap, not a missing arithmetic rule. Do not infer a verified grant from a preview.
- Scoped check/effect and active manifestation providers and trusted runtime state transitions are not fully connected. Defense, class ASI allocation and supported operation authority require verified inputs. Distinguish unavailable evidence from missing rule implementation.
- Native-only Biological creation authority is bounded; existing-character contributors require independent relationship/source-revision authorization. No fixture actor may be substituted.
- Construct installation is not operating power. Production source/operating authority is not supplied; no fuel, contextual power or continuous operation may be invented from cost or assembly.
- Innate entitlement and published spell execution are distinct. Independent native resource ledger initialization, mutation, recovery and advancement need trusted runtime contracts and verified entitlements.
- Combat redesign, advanced spell effects, undefined multiclass/stacking policies remain outside this assignment. Do not expand the ruleset to pass acceptance.

## 10. Unpublished-content limitations

Ordinary equipment and learned-spell definitions, executable class starting equipment grants, some language/context choices, feats, presets and class content remain unavailable or incomplete. Fire Bolt, Hellish Rebuke and Darkness references may exist as source entitlements without executable spell definitions. C's verified-plan examples can reject unresolved starting-item, language or context grants; no earned projection is authorized by a rejected plan. A legitimate block must be precise and not suppress unrelated authorized statistics or operations. A missing required provider is not the same as unpublished content.

## 11. Deployment and migration dependencies

Do not deploy this checkpoint. Core and Sheet require coordinated compatible deployment following approval; Site remains pinned. Production secrets have not been provisioned. Biological signed authority uses OriginCreationAuthority__SharedKey (base64 >=32 bytes, short validity); Life Experiences uses CharacterAuthority__LifeExperiencesSigningKey (separate base64 32-byte key, short validity). Configure matching keys for each issuer/verifier pair via secret management, not source control. These signed snapshots do not replace cross-service authorization or distributed revocation guarantees.

New Sheet migration IDs:
- 20261128170100_AddInventoryTransactionReceipts
- 20261128170600_AddLifeExperienceDraft
- 20261128221000_AddCharacterEstablishmentReceipts
- 20261128224000_AddCustomOriginConstructionEvidence
- 20261128224000_AddLifeExperienceGrantReceipt
- 20261128225000_AddConstructOperatingEvents

The two 224000 migrations share a timestamp but have distinct complete EF identifiers. Retain them rather than rename blindly; check ordering/dependencies and upgrades from actual baseline records. The D receipt table is SQL-managed, keyed by character/operation ID with payload hash; not an EF entity requiring snapshot mapping. B/C snapshots combined. The existing root mutation-revision trigger provides concurrency protection on root updates. The establishment transaction locks the root, validates source/revision/fingerprint/ownership, stages initial Origin and participants, advances root revision and writes receipt before commit. Existing creation-candidate defaults preserve legacy records; test real legacy upgrade and rollback separately. Exact test fixture success is not evidence that a production database migration was executed.

## 12. Outstanding browser acceptance

Run all requested scenarios with the exact integrated Core, Sheet and Site revisions and isolated disposable records: complete Orc Warlock including levels 1–5, Red/Bronze Biological with combined Breath Weapon, exact wheeled Construct with operating-state checks, Infernal Tiefling Rogue including independent resources and progression, all supported gameplay operations and inventory awards, stale/duplicate/concurrent requests, reload, recovery, existing records and unauthorized/second-owner requests. Inspect browser network requests, response diagnostics, fingerprints and persisted state, not only screenshots. Record blocked cases separately from failures and successes. No direct cloud browser session or deployed acceptance was conducted in this integration checkpoint.

## 13. Merge recommendation

**Do not merge or deploy either draft PR at this checkpoint.** The dependency integration and corrected native/persistence tests are useful progress, but F-01 and F-02 remain critical lifecycle acceptance gates. Whole-character composition, actionable establishment and complete gameplay projection are not established. Complete the remaining implementation and acceptance; resolve the exact browser failure and verify full CI and exact browser results before proposing a limited human playtest. Facilitated developer exercises of isolated mechanics may be useful if explicitly labeled incomplete; this is not readiness for independent human playtesting. Unrestricted use is separately inappropriate while the ruleset itself is unfinished. Neither missing rule content nor an unimplemented authority provider may be bypassed to make a green test.

