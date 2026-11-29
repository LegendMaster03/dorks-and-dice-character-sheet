# Character Sheet final stabilization — 2026-11-28

**Current disposition: READY for independent WorkChat review; HOLD merge and deployment.** The exact code pair passed all applicable automated validation. The historical checkpoints and previous review handoff below are superseded by the self-review handoff at the end of this report. Independent visual and gameplay acceptance has not yet occurred.

## Initial implementation checkpoint

The following sections preserve the initial implementation record. See the continuation below for superseding changes and exact current candidate revisions.

### Revisions and scope

| Repository | Starting main | Implementation candidate |
| --- | --- | --- |
| Character Sheet | be5a70a82a03ee367508f6c80ebf701652674d97 | 09758f75d1845a150a6ae93f582d56474f893fd4 |
| Rules Core | dbd4b926a87bd5cd7a629e2896e014772a9fe288 | 09128ed914214f618eb473c46faf827041bb28ff |
| Site | aa15e85c5edf032275320b20442fe6c09501be5f | unchanged |

Both implementation branches are named `fix/character-sheet-final-stabilization-20261128`. Draft PRs: Character Sheet #95; Rules Core #228. This report is a documentation-only descendant of the Sheet implementation candidate. The compare API confirmed that the Sheet implementation is 19 commits ahead, zero behind, with 10 files changed; Core is four ahead, zero behind, with four files changed. Neither main nor deployed data was modified.

Source examination included the native projection bridge, ordinary-check renderer, sheet and procedure rendering, native projector and contracts, associated tests, workflow definitions, and relevant implementation/acceptance report excerpts. This was not an exhaustive reread of all referenced historical reports.

## Defect dispositions

| Finding | Disposition | Implemented change / outstanding work |
| --- | --- | --- |
| FU-01: ASI | Partial | Core exposes an opt-in provisional native projection while an earned improvement remains pending; unsupported values remain unsupported. Sheet requests this path, displays a pending-improvement warning and the existing native ASI choice control directly on the sheet. Fresh advancement and persisted allocation/recalculation require independent verification; the advancement workflow itself was not redesigned. |
| FU-02: equipment | Partial | Equipped/attuned custom items without a native rule key no longer invalidate independent primary values. Native rule-keyed equipment still enters the preexisting conservative gate; actual supported item effects, unavailable native definitions and manual contributions need scoped integration. |
| FU-03: conditions | Partial | Custom conditions without a native rule key no longer invalidate independent values. Manual adjudication warning and existing declared roll mode remain; native condition handling is retained. Poisoned and mixed-condition browser scenarios have not been rerun on the exact candidate. |
| FU-04: ordinary checks | Partial | The panel remains present during unavailable/loading states; unresolved entries are not assigned invented modifiers. Numeric zero remains valid. Manual roll controls remain for supported targets. Specific per-target unavailable reasons and full execution/roll-mode acceptance remain outstanding. |
| FU-05: training | Partial | Native baseline totals can appear when Origin coverage permits and training IDs are known; baseline totals are explicitly labeled in the sheet and roll targets when composition is unverified. Verified composition still replaces raw inputs rather than double counting. Independent one-source loading, complete source grant composition, duplicate choices and qualification effects remain open. Unknown training identities or missing relevant Origin coverage may still suppress training. |
| FU-06: defense | Open | Bridge still requires verified defense contributions with Dexterity and size; ordinary workflow does not supply the complete map. Native contract accepts typed contributions. No invented AC formula or zero-size assumption was introduced. |
| FU-07: subclass / Evasion | Open | Generic subclass workflow not implemented; reported Rogue progression/Evasion failure not independently resolved or traced to a specific native content defect. |
| FU-08: resource recovery | Partial | Both Short Rest and Long Rest controls are available for short-or-long recovery. Missing balances can be initialized explicitly to a valid native maximum using the existing setter; stored zero is not treated as missing. Persistence, advancement capacity, resource recovery and innate usage tracking still require verification. |
| Low-Light Vision | Implemented, unverified visually | Scoped sense-description wrapping avoids the fixed multi-column layout for sense rows. Browser width, clipping and theme acceptance are still required. |

## Native contracts and implementation decisions

- The native request adds optional `IncludeProvisionalAbilityValues` (default false). For pending ability improvements, already resolved dependent values retain their calculated numbers with a provisional status only on opted-in requests. Unknown/unsupported values are not replaced by invented totals; existing non-opted-in consumers retain their prior contract behavior.
- The Sheet uses Core output for provisional ability values, not a second rules engine. The pending native ASI choice control is reused rather than a new persistence path.
- Custom equipment and custom conditions without a native rule key are considered manually adjudicated rather than automated effects; the sheet identifies that limitation. This does not implement their mechanical bonuses.
- Incomplete source training is explicitly presented as a baseline, not a verified complete composition. The existing two-source loading constraint remains.
- Resource initialization uses an explicit player action rather than automatically replenishing missing or depleted balances. This avoids silently changing character state.
- No authentication, campaign authorization, database migration or Site changes are included.
- Additional global projection gates remain for unsupported progression, unknown foundational selections, unrecognized rule inputs/options, condition isolation compatibility and some ability-input coverage. They were not all decomposed in this increment.

## Validation evidence

No local checkout/build was possible: Git transport could not resolve GitHub in the execution environment, and the .NET CLI was unavailable. Changes were published using authenticated repository contents operations. Related changes are recorded as individual file commits rather than a locally batched commit. CI was used for validation; no interactive signed-in browser session was performed here.

### Exact implementation candidates

Rules Core `09128ed914214f618eb473c46faf827041bb28ff`:
- [Validate Rules Core Rewrite Structure](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46221375973): success.
- [Rules Core Phase 3B Public Native API CI](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46221375989): success.

Character Sheet `09758f75d1845a150a6ae93f582d56474f893fd4`:
- [Real Native Core / Character Sheet Contract Smoke](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46221534821): success; historical smoke dependency pin, not the full cross-repository acceptance claim.
- [Validate Character Sheet](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46221534849): in progress at observation.
- [Pillar 2 / Isolated Three-Service Browser Acceptance](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46221534842): in progress.
- [Pillar 2 / Pinned Current Core and Sheet Integration](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46221534889): in progress.
- [Integrated Remediation / Exact-Pin Advancement Validation](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46221534827): in progress.
- [Integrated Functional Completion / Exact Candidate Validation](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46221534851): in progress.
- Workstreams B and E dedicated workflows skipped under their existing conditions; skipped is not a pass.

The integrated functional completion and advancement workflows were updated to pin the new Core revision and the unchanged Site revision. Historical workflows retain their separate pins. The native probe tests the new provisional contract when available while retaining old-pin expectations otherwise.

### Earlier intermediate evidence (not final candidate)

Sheet `a874a57f9fec71c401754edfb6dc84f920bec3fa`: smoke run 46221115996, pinned integration run 46221116015 and isolated browser run 46221115946 succeeded. Standard validation 46221116003 was cancelled. Integrated exact validation 46221115962 failed in browser acceptance at “Exercise existing guided functionality”; native projection and establishment jobs succeeded. The specific failure cause was not resolved in this session.

### Regression coverage and gaps

Added/updated automated assertions cover opted-in versus legacy native ASI results, custom equipment/condition projection, incomplete training baselines, the ordinary-check panel and zero modifier, and both resource-rest actions. These are not equivalent to browser proof of persisted behavior.

| Required acceptance scenario | Status |
| --- | --- |
| A — fresh and existing character ASI | Native assertions and direct sheet choice control implemented; complete UI/persistence scenario not established. |
| B — equipment | Custom-state projection covered; native item behavior and full edit/reload not established. |
| C — conditions and checks | Custom baseline and ordinary-check controls covered; complete Poisoned/manual roll execution matrix not established. |
| D — training | Baseline projection covered; independent source combinations and effective composition not established. |
| E — defense | Not implemented or accepted. |
| F — class progression and resources | Recovery controls and initialization implemented; subclass and persisted progression/resource tests incomplete. |
| G — visual and previously accepted workflows | Sense wrapping implemented; exact-candidate visual and full regression acceptance not established. |

## Recommendation

Keep both PRs draft and do not merge. Finish the open source training, scoped item projection, defense contribution and generic advancement paths, then run the complete requested validation matrix against the exact paired implementation revisions. Investigate the earlier integrated browser failure rather than treating successful smoke tests as a substitute for the acceptance scenario. Core should precede Sheet if this paired change is eventually approved for deployment; old Core remains conservative but does not supply the new provisional calculation path.


## Continuation — source-local calculation, defense and advancement

**Disposition remains HOLD pending exact paired validation and the outstanding targeted acceptance cases.** The previous integrated browser failure was traced to clicking the ordinary-check disclosure while the loading panel was being replaced. The test now waits for the actual selection control to attach, opens the disclosure idempotently, and checks visibility. This correction does not weaken the roll assertions.

### Current implementation revisions

| Repository | Code and test candidate |
| --- | --- |
| Character Sheet | `f530322cf3c9247f93805d70e96e47ab88a2506a` |
| Rules Core | `378e29c6319618f1c8d48bbeb816bd265f2341a5` |
| Site | `aa15e85c5edf032275320b20442fe6c09501be5f` (unchanged) |

The final integrated and advancement workflows pin this exact Core revision. This report is a documentation-only descendant of the Sheet code/test candidate. Neither main nor deployed state was changed.

### Updated defect dispositions

| Finding | Current correction and residual boundary |
| --- | --- |
| FU-01 | Earned improvement choices are included in the advancement preview, with class occurrence and level-specific keys. Allocation submission is validated against Core's actual earned options; deferral remains possible and provisional values remain available. The ordinary sheet exposes the pending choice directly. The expanded isolated browser test exercises deferral from level four to five and direct recovery, recalculation and persistence; final result pending. |
| FU-02 | Removed the equipped/attuned inventory blanket gate, including items with unpublished native keys. The current ordinary projector does not consume item effects automatically; such inventory effects are explicitly manual. Manual typed defense contributions now have an existing-state persistence route. Automatic effects of equipment that do not have an executable native projection contract remain unavailable; do not invent them. Full inventory mutation/reload matrix remains unverified. |
| FU-03 | Custom/non-native conditions no longer gate otherwise supported values. Existing native effect processing remains intact. Isolated Poisoned and manual roll assertions passed on the intermediate candidate; final paired run pending. |
| FU-04 | Loading, unavailable and resolved ordinary check panel states are preserved; resolved targets are retained. Browser loading-state race corrected and integrated intermediate scenario passed. Complete per-target reason/action mapping and all requested roll-mode checks are not yet verified. |
| FU-05 | Saved Upbringing or Background can be loaded independently of the other. Native source-local competency results use the existing default duplicate-proficiency reducer; full verified composition replaces rather than adds raw grants. Incomplete native totals retain baseline labeling, including where an unrelated training key or Origin coverage is missing. Allocated ranks are exposed separately from granted/derived ranks so editing a value does not silently re-award a grant. Cross-source qualification, choices, unresolved or unsupported effects remain subject to the existing rules. Full no-source/one-source/both-source browser matrix and nested skill/competency acceptance remain outstanding. |
| FU-06 | Ordinary route supplies a native unarmored baseline when saved inputs identify Medium as the neutral size category and Dexterity is available. Typed manual defense contributions are editable and persisted in existing rules inputs; Core calculates the defenses, including native conditions. The displayed baseline does not imply all natural armor, equipment or other effects are represented. Unknown/non-Medium size modifiers require an explicit supported contribution. No historical size table or missing armor effects were invented. Added bridge tests; final paired validation and complete four-profile browser matrix pending. |
| FU-07 | Generic subclass discovery, eligibility, exclusive parent-specific selection, normalized milestone grants and explicit unpublished-content blocker are implemented. Requirements remain outstanding after the first earned milestone if not satisfied. Evasion and Trap Sense were already authored inline and referenced by Rogue progression; they are now standalone indexed class-feature records with unchanged IDs and mechanics. Working source remains unchanged. A controlled eligibility fixture checks parent milestone, competing choice and missing feature grant; final result pending. Rogue subclass content is still unpublished and not created here. |
| FU-08 | Existing explicit initialization and both permitted recovery triggers are retained. Full expenditure/zero/reload/capacity/rest and independent innate ledger acceptance is still outstanding; no claim that innate tracking was repaired by these changes. |
| Visual | Existing scoped wrapping correction retained; representative width/theme screenshots not independently verified. |

### Additional implementation decisions

- A linked but unpublished item is treated as a manual contribution boundary, rather than a global projection error. Supported native primary statistics remain visible; manual defense input is a declaration, not a certificate.
- Inspiration is not an independent-statistics dependency; it no longer triggers the generic unsupported routine-input gate.
- Native single-source Life Experience requests are opt-in; ordinary complete-composition semantics remain unchanged. Source IDs and saved occurrence IDs must correspond. Missing source selection is represented by an empty string only in the independent-source native contract.
- Added optional native `resolvedCompetencyTraining` output and optional Sheet `allocatedRanks` presentation field. These are additive. The current default duplicate-proficiency rank reducer is reused, not duplicated locally.
- Defense contributions use existing bounded integer facts `native-defense.<component>` and Core's existing defense component map; there is no schema change.
- Native subclass discovery adds parent-class identity; eligibility supports the normalized progression/feature-grant subset and leaves other unknown prerequisites/content unavailable. No new class or subclass rules were published. The Sheet reuses ordinary advancement choices and the existing transactional choice persistence path.
- The remaining unsupported progression, unresolved foundational ability inputs, or unmodeled native effects may still affect genuinely dependent values. Further blanket-gate and target-specific review is required before final acceptance.
- No database migrations, Site changes, or new authorization infrastructure. Core changes must be deployed before the paired Sheet if approved. Existing saved state is reused; no existing player characters were modified.

### Validation through continuation

- Sheet intermediate `b6c67f25e02795b0416f87b60a9dd860803618d2`: [standard validation](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222284248), [integrated completion](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222284262), [advancement](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222284296), [native smoke](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222284238), [pinned integration](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222284306), and [isolated browser](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222284251) all passed. These runs predate the final subclass/ASI advancement changes and do not establish the final paired revision.
- Core intermediate `8e94fdf2c374c53ddaebae2602dae6102a4b3e74`: [structure](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46222215711) and [native API](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46222215732) passed after the independent-source implementation.
- Core subsequent subclass compilation failed due to a C# local name collision, corrected in `378e29c`. [Exact Core structure](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46222830609) passed; [exact native API](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46222830661) still running at observation.
- Final Sheet candidate: [standard validation](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222959556), [integrated completion](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222959559), [exact advancement](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222959589), [native smoke](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222959545), [isolated browser](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222959574), and [pinned integration](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46222959594) pending/in progress at observation. The branch-specific Workstream B and E jobs skipped; not counted as passes.
- Test execution uses the repository CI workflows, including native Release build and complete C#/Python validation, Sheet tests and PostgreSQL integration, and Playwright browser fixtures. No local Git checkout or .NET CLI available, so no independent local or signed-in dev browser execution. Repository contents operations create separate file-level commits; no direct main edits.

### Next acceptance boundary

The intermediate regression failure is resolved and most formerly open implementation paths are now present. This is not full functional acceptance. Exact paired CI must pass, followed by the remaining targeted browser cases for training, defense, manual inventory, all supported rolls, resource persistence/innate usage, and vision layout. Do not merge or deploy this candidate based on historical green checks alone.


## Final review handoff — exact validated pair

**Ready for targeted independent review.** This is not authorization to merge or deploy. All six applicable Character Sheet workflows and both Rules Core workflows passed. The previous integrated browser and compilation failures were corrected. Workstream-specific B/E workflows skipped by their existing branch conditions; the applicable integrated workflow explicitly exercises the native projection, PostgreSQL establishment and guided browser paths.

| Repository | Starting revision | Final code/test revision |
| --- | --- | --- |
| Character Sheet | `be5a70a82a03ee367508f6c80ebf701652674d97` | `c0e1b2230fef2f3b89aee57251e5350312dac5b7` |
| Rules Core | `dbd4b926a87bd5cd7a629e2896e014772a9fe288` | `a34f8cf438b98e487cd3f27504b4f8947b452129` |
| Site | `aa15e85c5edf032275320b20442fe6c09501be5f` | unchanged |

Both feature branches: `fix/character-sheet-final-stabilization-20261128`. Character Sheet PR #95; Rules Core PR #228. The report-only Sheet commit following the code/test revision changes no implementation. Compare with the starting revisions: 30 Sheet files including this report; 18 Core files. Both integrated workflow dependency pins use the final Core revision and unchanged Site revision. The older independent regression workflows retain their historical pins as designed.

### Superseding defect disposition

| Finding | Final implementation and evidence | Independent review boundary |
| --- | --- | --- |
| FU-01 | Earned ASI exposed in advancement; pending allocation remains visible on the ordinary sheet; opt-in native provisional totals. Exact-pin browser advances Orc Warlock to level 5 with level-four choice deferred, recovers it on sheet, recalculates HP and persists after reload. | Inspect visibility and clarity on an equivalent existing fixture; do not alter real player characters. |
| FU-02 | Carried/equipped/attuned/manual records no longer broadly suppress independently supported values; typed manual defense components are native inputs. Exact integrated browser exercises manual item add, equip, attune, unequip, unattune and remove via real authenticated state endpoints and compares primary calculations. | Verify actual player-facing inventory controls and HP, movement, training, defense and roll continuity beyond the primary comparison. Automatic unpublished item effects remain unsupported. |
| FU-03 | Custom conditions remain manual, with warning; Poisoned retains native roll resolution. Browser verifies Poisoned disadvantage and custom reminder addition/removal without primary projection changes. | Inspect manual-mode accessibility, remove Poisoned, repeat full stat comparison. |
| FU-04 | Persistent loading/unresolved/partial/usable check panel, per-target reasons from Core where available, native modifiers, declared Normal/Advantage/Disadvantage and table-approved Take 10/20; exact browser checks ability, save, initiative, condition mode and deterministic take totals. | Exercise all available save types and training roll targets; inspect fully unresolved panel and task configuration controls. No invented modifiers or automatic Take eligibility. |
| FU-05 | One-source read-only discovery and saved-source training evaluation; no-source, Upbringing-only, Background-only, both-source tests use real persisted proposals and check Intimidation proficiency without double-counting. Allocated ranks separate from derived ranks; explicit task ability choice forwards native inputs for otherwise unresolved skill/competency facets. Hide, Move Silently and Cooking numeric totals verified. | Test actual guided source choice UI, duplicate replacement and independently allocated ranks; inspect source attribution. Full cross-source composition, unresolved source effects and undefined skill profiles remain bounded by native rules. |
| FU-06 | Native Medium unarmored baseline and manual typed AC components. Browser verifies Normal/Touch AC 12/12, then 16/12 with armor contribution 4. Core's existing profile formulas, not local substitutes. | Inspect four profiles, applicable condition effects, natural armor and non-Medium declared size. No assumed non-Medium modifier. |
| FU-07 | Generic eligible subclass discovery and saved selection with prerequisite/missing-content diagnostics. Previously inline Evasion and Trap Sense now independently indexed without rewriting definitions. Controlled Core fixture and native catalog tests pass. | Verify player-facing Rogue level-two feature display and explicit level-three blocker. Rogue subclass content and its missing proficiency progression are not authored here. |
| FU-08 | Explicit Pact Magic initialization, zero preserved, short/long recovery. Browser uses real state and resource endpoints to spend, reload zero and recover separately under both rest policies. Independent native Infernal/Rogue HTTP ledger test passes initialization, level-dependent pool creation, expenditure and long-rest recovery with incomplete abilities and missing Rogue proficiency. | Verify actual resource/innate controls and persistence end to end in independent browser; separately exercise innate advancement, depleted balance and stale snapshot behavior. No invented spell catalog. |
| Visual | Scoped label/description wrapping in shared sense presentation; no unrelated redesign. | Inspect Low-Light Vision at normal and narrow desktop widths and both themes. Screenshots not independently inspected in this environment. |

### Final continuation changes and rationale

- Fixed an additional unrelated innate dependency: fixed-use Origin pools no longer require a resolved proficiency bonus or all six base ability scores. Core still requires a valid positive total level, actual Origin grant and valid native history; proficiency-scaled pools require proficiency. Missing spell automation is not a reason to deny an independently supported usage ledger.
- Native Life Experience preview accepts a single selected source with an empty ID only for the absent source; no acquisition is implied. Empty-both remains invalid for Core and is not submitted by the client. Complete composition semantics are preserved.
- Ordinary target diagnostics are additive presentation information; task abilities persist through existing ordinary choices (`native-skill-ability.<skill-id>`, `native-competency-ability.<competency-id>`). The task may change; the player can edit the declaration. Core computes the resulting modifier. No universal default ability is invented for an unassigned nested facet.
- The final integrated browser expands the real service fixture with manual state transitions, deterministic declared take checks, independent source training, AC contributions and resource persistence. It uses disposable characters and the authenticated Sheet route. The earlier intermittent ability-input rendering assertion now waits for the saved control rather than timing out at five seconds. Functional assertions remain intact.

### Final validation (completed successfully)

| Workflow | Evidence |
| --- | --- |
| Core rewrite structure | [46224034329](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46224034329) |
| Core Phase 3B public native API CI | [46224034327](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46224034327) |
| Standard Sheet validation | [46224593986](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46224593986) |
| Real Native Core / Sheet smoke | [46224593965](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46224593965) |
| Pinned Core / Sheet integration | [46224594002](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46224594002) |
| Isolated three-service browser | [46224593987](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46224593987) |
| Exact-pin advancement browser | [46224593978](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46224593978) |
| Exact-pair integrated completion (all three jobs) | [46224594042](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46224594042) |

The integrated run publishes [functional-e-isolated-browser-evidence](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46224594042/artifacts/15294784984), including isolated fixture screenshots and test evidence. Run definitions execute repository Release builds, native and Sheet tests, PostgreSQL integration and the Playwright browser tests `functional_a_advancement_acceptance.py`, `functional_e_guided_acceptance.py` and `pillar2_acceptance.py`. These are CI results, not independently executed local commands. Historical workflows using other pins are regression evidence, not proof of the final Core pair; the exact-pinned advancement and integrated runs establish the pair.

### Compatibility, remaining limitations, and review recommendation

No database migration, Site edit, or deployed character mutation was introduced. Existing ordinary records are preserved; new declarations use existing rules-input storage. Deferred ASI recovery is tested on a disposable equivalent of the reported existing character. Stale Origin/catalog snapshots may still need native revalidation; do not reset spent innate resources to address that. Unsupported origin effects, class training composition, unknown native options, unpublished equipment/spell/subclass definitions and undefined numeric policies must remain explicit limitations rather than fabricated totals. Whole-source proof mechanisms for complete composition remain outside this focused change.

Local Git/.NET execution was unavailable; changes were made through the authenticated repository contents interface, producing multiple file-level commits. CI provides the actual build/test evidence. Independent WorkChat should inspect the precise final pair, not the earlier checkpoint or currently deployed main, and perform the targeted player-facing and visual checks in the disposition table. The appropriate next step is independent review, not a new implementation cycle or unconditional deployment. Keep both PRs unmerged pending that review and explicit owner approval; if approved, Core precedes Sheet. No main branch was changed.


## Pre-WorkChat self-review — superseding candidate

**Disposition: READY for independent WorkChat review; HOLD merge/deployment.** All eight applicable workflows completed successfully after the self-review corrections.

| Repository | Exact code/test revision |
| --- | --- |
| Character Sheet | `58e55aef6d4a1d1a777c5afd3b41f0e18c26e349` |
| Rules Core | `1592f1d52101b8e51befbcc1d45c28d3d5d1339c` |
| Site | `aa15e85c5edf032275320b20442fe6c09501be5f` (unchanged) |

The original baseline revisions and branches remain unchanged. Compared with the previous reviewed pair, this pass changed nine Sheet files (including test/workflow files) and five Core files, before this documentation-only update. The full branch diffs remain available in Sheet PR #95 and Core PR #228.

### Confirmed additional defects and corrections

| Finding | Correction and regression evidence |
| --- | --- |
| Unmapped routine facts and malformed native option slots still suppress all primary values | Removed them from the broad invalidation predicate. Invalid class configuration remains unavailable; unknown routine effects are explicit manual omissions and do not alter independent native calculations. Added focused Sheet tests, replacing the obsolete assertion that malformed choices must erase independent statistics. |
| Unpublished linked conditions still trigger blanket invalidation | Additive `includeManualConditionBaselines` character projection input, default false for existing consumers. Only unavailable condition identities are excluded from the opt-in baseline; all published conditions, including unresolved typed effects, retain native evaluation. Core reports `condition-manual-adjudication`; Sheet exposes the manual-effects message. Automatic roll mode remains unresolved for missing condition effects. Tested a known condition plus an absent ID in Core, and a persisted absent condition in the isolated Sheet browser. |
| Invalid/stale Life Experience choice globally erases valid source training | Derive local grants only after validated source identities/occurrences. An invalid choice contributes no grant, but independently validated fixed benefits survive. Whole proposal remains invalid, candidate grants remain withheld and no acquisition is authorized. Added native and browser stale-choice cases. |
| Task ability overrides were offered for composite Skills | Restrict editor to individual tasks; composite parents retain native child-derived governing context. Allow a declaration to be cleared through the existing choice operation; honor the native effective governing ability when supplied. Added frontend control regression. |
| Short-rest-only recovery policy lost in Sheet projection | Preserve all three existing supported recovery policy keys; parameterized bridge test. |
| Pact Magic slot-level display used the wrong wire property | Read the native resource's `spellLevel` field in the advancement preview. |

### Expanded integrated acceptance

The exact-pair guided browser fixture now checks all four AC profiles before and after a manual armor contribution, compares ability/save/initiative/movement/HP presentation and numeric training/defense values throughout manual inventory and condition transitions, verifies declared roll fallback with a custom condition, verifies Poisoned removal and automatic Normal roll recovery, checks unpublished linked conditions and tests stale Life Experience selection evidence without removing valid training. Existing level-five ASI, Pact Magic zero/reload/recovery, source combination, guided and isolated native tests remain in place. These are real isolated-service browser and authenticated API checks, not production character edits.

### Final successful validation

| Workflow | Run |
| --- | --- |
| Core structure | [46226265772](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46226265772) |
| Core full native API | [46226265768](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46226265768) |
| Sheet standard validation | [46226324426](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46226324426) |
| Native contract smoke | [46226324462](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46226324462) |
| Pinned integration regression | [46226324430](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46226324430) |
| Isolated Origin browser regression | [46226324452](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46226324452) |
| Exact-pair advancement | [46226324485](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46226324485) |
| Exact-pair integrated acceptance | [46226324427](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46226324427) |

[Exact-pair browser evidence](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46226324427/artifacts/15296306685). The branch-specific B/E jobs skipped by their existing conditions; not counted as passes. The two exact-pair workflows pin the revised Core and Site; historical-pin workflows are additional regression evidence.

### Outstanding review boundaries

No new class, subclass, spell, item, or stacking policies were authored. Unmapped Origin-dependent calculations and published-but-unimplemented condition effects remain genuinely unresolved; the new opt-in only isolates absent linked condition identities. Complete cross-source training composition, contextual/scoped effects, supported equipment effects and unknown non-Medium size contributions remain bounded by existing native contracts. Full end-to-end innate ledger controls, representative visual inspection of Low-Light Vision across both themes and widths, and independent player-facing checks remain WorkChat review targets; do not confuse Core HTTP and isolated API assertions with visual or manual acceptance. The implementation pass did not perform a local Git/.NET checkout or inspect a live dev browser. No database migrations, Site changes, deployed data changes, or main-branch modifications. Both PRs remain drafts. Do not merge without explicit approval.
