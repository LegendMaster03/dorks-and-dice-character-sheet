# Workstream E — Guided Creator functional usability handoff

Date: 2026-11-28

Status: implementation candidate published; acceptance incomplete. Do not merge or deploy on the strength of this handoff.

## Revision and scope

- Character Sheet base: `afe1e3395adef65914817d3fdcf2ffbdddcd5a29`
- Character Sheet development branch: `feature/functional-e-guided-creator-20261128`
- Exact implementation revision before this documentation-only commit: `c44375227613c482d7f69f708b195bcadb6c0bb0`
- Rules Core reference: `b1def19cdd83c2014e705f59a1b5fd8b6c5e7cbc`
- Site reference: `aa15e85c5edf032275320b20442fe6c09501be5f`
- No dependency changes, main changes, merge, or deployment requested or performed.
- GitHub comparison verified 42 commits (including the earlier handoff), 29 changed files, and the exact pinned merge base. Draft PR [#88](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/pull/88) exists for validation only. The connector writes one file per commit; intermediate commits are not independent build candidates.

## Functional changes and root cause

F-06: the existing guided model treated a non-null mechanics projection as class verification, but the native bridge dropped mandatory requiredChoices and class issues. A partial projection could therefore mark a Warlock resolved while mandatory choices remained. The bridge now publishes a distinct nativeClassConfiguration view and checks saved native selections against authoritative eligibility, excluding the selected option from its own prospective comparison. The Class step and Review consume the same result. Missing evidence is not success. The older non-native projection route is retained for compatibility.

The advancement preview annotates each native option with eligibility status and requirement details using the proposed character, including other choices and the option being replaced. The UI displays the details and disables options explicitly reported as ineligible or unavailable. A fresh preview clears the preceding plan, and Apply requires a ready current preview. Existing selectedOptions request merging remains in place. No native mechanics or catalog content changed.

The reported Devil's Sight rejection is consistent with the pinned native definition: minimum Warlock level 2, cost 1, no required Pact. Eldritch Mind has minimum level 1, cost 1, no required Pact. These are source observations, not an end-to-end eligibility execution. Do not infer all level-one invocations are invalid; other prerequisites and budget remain authoritative.

F-09: a fresh Biological workspace now says no saved draft and provides a start action rather than reporting the empty draft as unavailable. Conventional Origin activation is visible at the existing authorized activation gate. Construct category expansion and component evidence/removal, wiring, physical evidence, quotation/recipe, power and validation disclosures are retained across rerenders in the character workspace, not in the persisted model. Biological/Construct validation includes the native affected requirement path when supplied. Native item empty-result messaging differentiates an empty search from a request failure; the existing spell picker already has distinct error and empty states.

Review retains its configuration-step links and explicitly distinguishes returning to the sheet from establishing a character. The read-only B receipt contract is now consumed via GET /api/characters/{id}/establishment. Receipt, NotRecorded, unavailable or blocked status, deferred content, and gameplay verification are separate. A missing endpoint is not interpreted as an unestablished character. No POST is exposed: B does not yet have a production aggregate verification provider. No establishment service, finalization operation, persistent model, or fake authorization was introduced. No broad visual redesign.

Ability Score text drafts are retained in memory per character until an authoritative save matches them or the player explicitly clears them. A changed server score leaves a distinct unsaved input and a review warning. Draft text is never persisted as a score without the normal save. Guided Setup stores only the last visited step in sessionStorage and restores it when reopened after reload. Acknowledged structural saves invalidate prior guided projection request IDs before the new evaluation begins; while saving the Class step cannot claim completion.

## Readiness contract

CharacterMechanicsPresentationView.NativeClassConfiguration / nativeClassConfiguration:

| Status | Meaning |
|---|---|
| absent | No native class verification; never assume native class resolved |
| incomplete | Core reports mandatory choices outstanding |
| invalid | Core reports conflicting/ineligible saved configuration |
| unavailable | Native class identity, requirement evidence, or eligibility could not be verified |
| resolved | Current native configuration checks report no remaining mandatory requirements or invalid choices |

The view carries requirements (native requirement keys) and issues (native diagnostic messages). The guided step keeps its existing navigation state vocabulary; unresolved native statuses are presented as incomplete with distinguishing detail. No starting class is independently shown as not selected. Native invocation remaining budget is presented as points, not a fabricated number of choices.

Option DTO additions: eligibilityStatus and eligibilityRequirements are optional additive fields. The caller uses Core's native eligibility route and validates ruleset, fingerprint, candidate identity and response status. Results are cached only within a single preview for identical prospective candidate/replacement pairs. No cross-revision eligibility cache. The number of per-option requests may be significant; measure before acceptance.

## Workstream integration boundary

Workstream A: retain the additive class-configuration view when merging CharacterPresentationContracts.cs, NativeCharacterPresentationBridge.cs and ui/character-mechanics.ts. Effective projection is separate from readiness; do not replace the class status with a global projection flag. Ensure presentation refreshes when relevant saved configuration changes.

Workstream B: existing Origin activation remains unchanged in authority, only exposed in the UI. Merge presentation-only edits to biological/editor.ts, biological/model.ts, construct/editor.ts, construct/model.ts, custom-workspace.ts and ui/sheet.ts with B's lifecycle. The eventual authoritative establishment result should supply current configuration/revision, completed and outstanding requirements with guided step identifiers, native limitations, establishment authorization/availability, established state, and gameplay readiness. Review must consume that result directly and link requirements to their owning steps. This is the outstanding portion of the interface boundary. The existing GET receipt contract documented in B's handoff is implemented and consumed; the remaining mandatory requirement-to-step, current authorization and revision-pinned POST flow require B's aggregate verifier and a review contract. Do not infer them from the existing receipt or local step badges. The consumer is intentionally read-only.

Workstream C: coordinate shared ui/sheet.ts and ui/sheet-model.ts; leave Life Experiences persistence and specialized workspace to C. Workstream D: coordinate inventory-section.ts empty-result wording; no inventory behavior or resource changes.

## Changed files

Application:
- Characters/CharacterAdvancementService.cs
- Characters/NativeCharacterOptionSelections.cs
- Characters/Presentation/CharacterPresentationContracts.cs
- Characters/Projection/NativeCharacterPresentationBridge.cs
- RulesCore/RulesCoreCharacterProjectionContracts.cs

Client src:
- features/advancement/advancement-api.ts, advancement-panel.ts, advancement-workflow.ts
- features/inventory/inventory-section.ts
- features/origin/biological/editor.ts, model.ts
- features/origin/construct/editor.ts, model.ts
- features/origin/custom-workspace.ts
- ui/character-mechanics.ts, sheet-model.ts, sheet.ts, sheet-contracts.ts
- app.ts, app-state.ts
- features/abilities/ability-stats.ts
- features/guided/establishment-review.ts (new receipt reader and presentation)

Tests:
- Client/test/guided-builder-routing.test.mjs (native readiness, draft retention, receipt decoding)
- Client/test/app-state.test.mjs (reject prior projection after acknowledged guided save)
- tests/browser/functional_e_guided_acceptance.py (exact-pin guided browser test)
- tests/browser/guided_custom_origin_acceptance.py (single click for deliberately aborted save; retry assertions retained)
- .github/workflows/functional-e-isolated-browser-acceptance.yml (temporary branch-specific PR validation; remove or generalize after integration)
- tests/CharacterSheet.UnitTests/NativeCharacterPresentationBridgeTests.cs (eligibility fixture adapted to additional authoritative checks)

## Acceptance and test evidence

Local GitHub DNS access and .NET SDK remain unavailable. GitHub Actions was enabled through the validation-only draft PR. The following runs completed on intermediate code revision `6f8506840f347043b51b1051755e560a5f592083`:

- [Validate Character Sheet 46197607924](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46197607924): passed.
- [Native Core contract smoke 46197607947](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46197607947): passed.
- [Existing pinned integration 46197607990](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46197607990): passed, with its own Core pin.
- [Existing isolated browser 46197607922](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46197607922): failed at Locator.check() during the intentionally aborted Biological Constitution draft save. The click was sent and the replacement control became disabled. The test incorrectly waited for checked state on a failed save. Changed it to a single click, preserving the exact pending proposal, unchanged server draft and successful retry assertions. No passing rerun claimed yet.

Code checkpoint `c44375227613c482d7f69f708b195bcadb6c0bb0` has the following actual runs in progress at this handoff:

- [Validate Character Sheet 46198026675](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198026675)
- [Native smoke 46198026678](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198026678)
- [Existing pinned integration 46198026659](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198026659)
- [Existing isolated browser 46198026745](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198026745)
- [Workstream E exact-pin isolated browser 46198026740](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198026740)

The exact-pin test uses disposable Site accounts, local PostgreSQL and pinned Core/Site service binaries, not a deployed Site. Its screenshot artifacts and scenario evidence must be examined; no visual inspection or exact-pin pass is yet claimed. The earlier passing automated suite does not certify the subsequent source changes.

| Required scenario | Current evidence |
|---|---|
| New character without selections | Automated model fixture passed at intermediate revision; exact-pin browser scenario added |
| Incomplete Warlock mandatory choices | Model fixture passed; exact-pin browser scenario added |
| Ineligible/eligible Warlock choices | Native definition inspected; exact-pin browser tests Devil's Sight vs Eldritch Mind at level one |
| Valid choice retention across previews | Exact-pin browser scenario checks Patron/Pact retention |
| Conventional activation | Exact-pin browser scenario added |
| Fresh Biological draft | Existing browser reached fresh draft and later Biological operations before its failure; exact-pin initial status scenario added |
| Construct group retention | All explicit Construct editor disclosures now retain in-memory state; exact-pin category save scenario added |
| Missing-characteristic messages | Native issue paths included; specific human-readable characteristic acceptance outstanding |
| Cross-step navigation | Exact-pin browser scenario added; Life Experiences source workspace remains C's responsibility |
| Reload and resume | Exact-pin browser scenario added; unsaved inputs intentionally not persisted across reload |
| Unsupported spell/item content | Empty and error states inspected; browser content checks outstanding |
| Established and incomplete readiness | Controlled receipt and readiness fixture passed at intermediate revision; B authority and integrated established state unavailable |
| Asynchronous save/rerender | Draft retention fixture passed; stale structural projection regression added in final code checkpoint; injected failure/retry browser rerun outstanding |

Before integration, verify latest CI results, including exact-pin browser evidence; independently inspect screenshots. Test actual level-two Warlock eligibility, unavailable catalogs, pending and failed saves, specific missing characteristic labels, and the integrated B establishment result. Measure native preview latency. Coordinate Workstreams A through D and repeat acceptance on integrated exact revisions.

## Remaining limitations and decisions

- Partial implementation; not accepted completion of all Workstream E requirements. No merge or deploy.
- Guided navigation resumes the last step in the same browser session; unsaved ability text is in-memory only, not persisted or silently committed. No persisted UI preference schema was added.
- Construct editor disclosure state is session-local to its workspace, not saved in the assembly or retained across page reload. Browser verification of all disclosures is outstanding.
- Full arbitrary control-state retention and asynchronous gameplay saves are not comprehensively proven; class request state and ability text are explicitly covered.
- Native requirement paths can contain technical identifiers; human-readable labels depend on native data and need visual review.
- B's GET receipt is consumed, but mandatory requirements and authorization for final establishment remain dependent on B's production verifier. No fabricated readiness or fake finalization.
- No new spells, equipment, classes or mechanics. Catalog gaps remain ruleset limitations.
- The original approved design and acceptance findings were inspected; earlier handoffs were consulted through available excerpts. B's current service, DTO, endpoint and handoff were inspected directly; A's handoff was reviewed for overlap.
- Temporary exact-pin PR workflow is limited to this branch. Coordinate retention or removal at integration; do not confuse the old Pillar 2 workflow's pin with this assignment's.
