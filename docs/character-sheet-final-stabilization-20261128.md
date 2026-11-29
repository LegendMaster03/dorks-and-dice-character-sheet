# Character Sheet final stabilization — 2026-11-28

**Disposition: incomplete; HOLD merge and independent acceptance.** This is an implementation and validation record, not a successful final acceptance report.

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
