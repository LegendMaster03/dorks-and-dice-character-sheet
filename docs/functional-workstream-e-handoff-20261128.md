# Workstream E — Guided Creator functional usability handoff

Date: 2026-11-28

Status: implementation candidate published; acceptance incomplete. Do not merge or deploy on the strength of this handoff.

## Revision and scope

- Character Sheet base: `afe1e3395adef65914817d3fdcf2ffbdddcd5a29`
- Character Sheet development branch: `feature/functional-e-guided-creator-20261128`
- Exact implementation revision before this documentation-only commit: `c598feafcef37db1c5591ba5f3eb00ba8c0e8e6a`
- Rules Core reference: `b1def19cdd83c2014e705f59a1b5fd8b6c5e7cbc`
- Site reference: `aa15e85c5edf032275320b20442fe6c09501be5f`
- No dependency changes, main changes, merge, or deployment requested or performed.
- GitHub comparison verified 24 implementation commits, 19 changed files, and the exact pinned merge base. The connector writes one file per commit; intermediate commits are not independent build candidates.

## Functional changes and root cause

F-06: the existing guided model treated a non-null mechanics projection as class verification, but the native bridge dropped mandatory requiredChoices and class issues. A partial projection could therefore mark a Warlock resolved while mandatory choices remained. The bridge now publishes a distinct nativeClassConfiguration view and checks saved native selections against authoritative eligibility, excluding the selected option from its own prospective comparison. The Class step and Review consume the same result. Missing evidence is not success. The older non-native projection route is retained for compatibility.

The advancement preview annotates each native option with eligibility status and requirement details using the proposed character, including other choices and the option being replaced. The UI displays the details and disables options explicitly reported as ineligible or unavailable. A fresh preview clears the preceding plan, and Apply requires a ready current preview. Existing selectedOptions request merging remains in place. No native mechanics or catalog content changed.

The reported Devil's Sight rejection is consistent with the pinned native definition: minimum Warlock level 2, cost 1, no required Pact. Eldritch Mind has minimum level 1, cost 1, no required Pact. These are source observations, not an end-to-end eligibility execution. Do not infer all level-one invocations are invalid; other prerequisites and budget remain authoritative.

F-09: a fresh Biological workspace now says no saved draft and provides a start action rather than reporting the empty draft as unavailable. Conventional Origin activation is visible at the existing authorized activation gate. Construct category expansion is retained across rerenders in the character workspace, not in the persisted model. Biological/Construct validation includes the native affected requirement path when supplied. Native item empty-result messaging differentiates an empty search from a request failure; the existing spell picker already has distinct error and empty states.

Review retains its configuration-step links and explicitly distinguishes returning to the sheet from establishing a character. No establishment service, finalization operation, persistent model, or fake authorization was introduced. No broad visual redesign.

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

Workstream B: existing Origin activation remains unchanged in authority, only exposed in the UI. Merge presentation-only edits to biological/editor.ts, biological/model.ts, construct/editor.ts, construct/model.ts, custom-workspace.ts and ui/sheet.ts with B's lifecycle. The eventual authoritative establishment result should supply current configuration/revision, completed and outstanding requirements with guided step identifiers, native limitations, establishment authorization/availability, established state, and gameplay readiness. Review must consume that result directly and link requirements to their owning steps. This is a proposed interface boundary, not an implemented or approved B DTO. Until B supplies it, Review is not an establishment or gameplay-readiness verdict.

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
- ui/character-mechanics.ts, sheet-model.ts, sheet.ts

Tests:
- Client/test/guided-builder-routing.test.mjs (native readiness states and missing evidence)
- tests/CharacterSheet.UnitTests/NativeCharacterPresentationBridgeTests.cs (eligibility fixture adapted to additional authoritative checks)

## Acceptance and test evidence

Source review and remote diff inspection were performed. No automated suite was executed successfully: this session could not clone the repository (GitHub DNS/network access unavailable in the local container), had no .NET SDK, and had no usable cloud browser or isolated running candidate. GitHub combined status for the exact implementation SHA returned no statuses; this is not a CI pass. No visual inspection performed. The existing branch push validation workflow may run separately; inspect its actual conclusion rather than assuming success.

| Required scenario | Current evidence |
|---|---|
| New character without selections | Regression fixture added; not run |
| Incomplete Warlock mandatory choices | Regression fixture added; not run |
| Ineligible/eligible Warlock choices | Native definitions and eligibility route inspected; no executed end-to-end test |
| Valid selection retention on refresh | Request merge and stale-preview guard inspected; not executed |
| Conventional activation | Presentation change; not visually tested |
| Fresh Biological draft | Empty-state change; not executed |
| Construct group retention | Category expansion state added; not executed |
| Missing-characteristic messages | Native issue path included; verify human-readable specificity against actual result |
| Cross-step navigation | Existing route controls retained; not executed |
| Reload and resume | Existing persisted data model untouched; not executed |
| Unsupported spell and item content | Empty/error states inspected; not executed |
| Established and incomplete readiness | Class fixture added; establishment integration blocked by B |
| Async save/rerender | Stale-preview guard added; broader async saves not validated |

Before integration, run the normal Character Sheet validation suite with its actual dependency configuration; exercise the thirteen scenarios above on the integrated candidate through an isolated browser. Specifically test a Warlock at level one selecting Eldritch Mind and attempting Devil's Sight, then at level two. Confirm saved valid choices after preview refresh and reload, and reject stale Apply. Measure preview request latency. Verify B's lifecycle remains authoritative after merging.

## Remaining limitations and decisions

- This is a partial implementation, not accepted completion of all Workstream E requirements.
- General navigation, draft resume after reload, unrelated selection retention and asynchronous save/rerender behavior are not comprehensively remediated or proven.
- Construct retention covers catalog/category groups, not all possible disclosures, nor persistence across reload.
- Unavailable saved or unsaved option states need further browser verification, including whether dismissal discards an uncommitted selection as intended.
- Native requirement paths may be technical identifiers; human-readable names depend on native data and still require visual review.
- Review's full established/incomplete readiness interface remains dependent on B. No competing establishment implementation.
- No new spells, equipment, classes or mechanics. Catalog gaps remain ruleset limitations.
- The original approved design and acceptance findings were inspected; previous handoffs were consulted through available excerpts rather than every handoff being independently reread in full.
