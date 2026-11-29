# Workstream B — Functional remediation handoff (2026-11-28)

**Disposition: PARTIAL; not ready for merge or deployment.** F-01 and F-03 are open. Source changes are published on the designated development branch, but end-to-end acceptance is not established.

## Revisions

| Repository | Baseline main | Code candidate |
| --- | --- | --- |
| Character Sheet | 145f2962eb1262e9e5a888c5dc02252431fa60cb | 253dcc0795b3f5637663486b6e2ef85c6dd36820 |
| Rules Core | ce5d59cf730cbcf4d53fd2442a858b91dc460f80 | 959aeab459510bdec1dec9cd71b90a0061ba00fb |
| Site | aa15e85c5edf032275320b20442fe6c09501be5f | unchanged |

All three main revisions matched the supplied baselines at start. Sheet and Core branch: `fix/functional-remediation-b-creation-20261128`. This handoff is a documentation-only commit following the Sheet code candidate. Rules Core draft PR #225 exists for CI, not merge approval. No Site changes, merges, or deployments.

## Implemented changes and decisions

- Reused the existing custom establishment verifier and transactional CAS store, rather than creating a competing creation state service. Added POST `/api/characters/{characterId}/origin/establish-custom-draft` accepting the exact saved draft revision, catalog, and request ID. The server obtains the current character revision after checking ownership and ordinary editing permission. Same initial applied draft is idempotent.
- Added Guided Setup Apply Origin actions on Biological and Construct review steps, with saved-preview checks, native issue reporting, and refresh of committed Origin and character state. These are new actionable paths, not proof that the required fixtures complete successfully.
- Authenticated native-only Biological evaluation no longer requires a configured independent signing provider when no legacy evidence is supplied. Native validation, allowance checks, contributor restrictions, and selected finite choices are retained. Existing-character donors still require authorized source resolution; Sheet currently rejects them on this establishment path.
- Core includes native mixed intrinsic, vision and numeric coverage results in the Biological evaluation envelope. Sheet persists those results within existing ConstructionEvidenceJson and reads the committed initial Biological projection at the matching ruleset fingerprint. It does not claim effective Construct operating speed from rated power or installation. Existing custom records without these projection fields remain unresolved.
- Core verified-plan accepts a savedSources pair of persisted selection row identities from the authenticated Sheet service. It derives stable occurrences from native source chains, evaluates authored choices, and returns resolvedTrainingGrants separately from the full earned/acquisition projection. Missing items or languages do not suppress independently resolved skill/competency grants. An unresolved duplicate skill replacement does not award a second proficiency. Invalid proposals still withhold grants. No signing key is needed on this path, and no acquisition plan or inventory is committed.
- Sheet reads saved source-local training after access and matching aggregate revision, exposes independent proficiency in presentation and native source attribution (including authored rank contributions). An explicit false training input is respected. Full effective rank aggregation, cross-source duplicate replacement, and numeric totals remain unresolved; existing whole-character training path is preserved rather than fabricating completeness.
- Guided Review wording distinguishes returning to the sheet from rules certification. Existing View Character Sheet navigation is retained. A whole-character establishment receipt is not required by the new independent Origin action or saved-source evaluation.
- No database schema or migration changes. Existing records and legacy APIs are preserved; legacy signing configuration remains optional for compatible callers, not globally removed. No new application authorization system or campaign settings.

## Security and integrity boundaries

Retained Site account identity, delegated tool authentication, ownership/access checks, ordinary editing lifecycle checks, bounded inputs, native rules validation, draft/root CAS, and existing atomic Origin persistence. The new saved-source native read is trusted input from authenticated Character Sheet, not a browser grant assertion. It never creates possessions or a history certificate. No changes to application authentication, campaign/DM permissions or access to private parent data. Existing acquisition transaction/receipt remains responsible for duplicate prevention. No full override system was added.

## Validation

- Sheet standard CI passed at intermediate code commit 758153005ca1dbc538461524d987223afd5a2bcb: https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46205466169 . This is not a pass for the later candidate.
- Sheet code candidate 253dcc0795b3f5637663486b6e2ef85c6dd36820: https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46205879287 — pending at handoff.
- Core candidate 959aeab459510bdec1dec9cd71b90a0061ba00fb: structure/JSON CI passed https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46205741189 ; native API CI in progress https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46205741163 .
- Added native tests for unsigned native-only Biological validation and independent Life Experiences training with an unresolved duplicate and unavailable items. No passing result claimed before native CI completes.
- No local .NET SDK, repository checkout/network transport, or authorized isolated browser environment in this session. Used connected GitHub interface to edit and publish. The prior full and integrated acceptance reports and repository handoffs informed the work; the referenced evidence ZIP was not retrieved. No new browser acceptance was performed. Earlier conventional Origin successes are baseline evidence only.
- Standard CI does not demonstrate the integrated candidate fixtures. Existing integrated workflow pins an older Core revision; any integrated validation must pin these exact candidates or their reconciled descendants. Do not treat earlier fixture passes as current acceptance.

## Acceptance checklist

| Requirement | Disposition |
| --- | --- |
| 1–2 conventional Orc and Infernal Tiefling | Existing implementation retained; baseline pass, not retested. |
| 3 Red/Bronze Biological recombination persisted | Apply action and independent native verification implemented; exact fixture not retested. |
| 4 Medium wheeled Construct persisted | Apply action implemented using existing native installation/CAS; exact fixture not retested. |
| 5 Effective characteristics after reload | Biological intrinsic read path implemented; Construct effective projection and custom historical compatibility incomplete. |
| 6–7 Street-Raised with Sage/Criminal | Saved-source training contract and presentation path implemented; fixtures not retested. |
| 8 Nested choices and duplicate replacement | Existing resolver/persistence reused; native duplicate isolation test added; integration unverified. |
| 9 Applied skill and competency benefits | Source-local proficiency and provenance implemented; full ranks/totals and runtime consumption incomplete. |
| 10 Unrelated unavailable items | Native independent training path implemented, not integrated-accepted. |
| 11 Unresolved requirements | Existing native issues preserved; complete per-benefit UI status not implemented. |
| 12 Usable Guided Review | Return-to-sheet and Apply paths present; integrated browser validation outstanding. |
| 13 Existing characters | No schema changes or required receipt migration; not retested. |
| 14 Ownership/access | Existing checks retained, new action checks access before read; new route acceptance outstanding. |
| 15 Duplicate grants | Existing CAS and initial draft replay handling retained/extended; transaction and retry tests outstanding. |

## Integration boundaries and remaining work

- Shared Sheet files: `CharacterPresentationService.cs`, `Projection/NativeCharacterPresentationBridge.cs`, `app.ts`, `ui/sheet.ts`. Coordinate changes with A/C when integrating, especially class advancement projection, routine operations, source training, refresh behavior and UI presentation. No competing state service was created.
- Core shared contracts: `NativeOriginVerifiedConstructionEndpoints.cs`, `NativeLifeExperienceEndpoints.cs`, `NativeLifeExperienceResolver.cs`. The new source-only contract is additive; C must consume actual composed training and scoped check inputs before gameplay can rely on them.
- Outstanding implementation, not missing rules: source composition across class/Origin/Life Experiences, effective skill/competency rank application and roll consumption, independent equipment qualification application, language entitlements and passive/scoped effects, existing-character Biological parent access, Construct effective projection of installed characteristics, current custom-Origin read compatibility, intentional override behavior and clear per-benefit status. Whole-character establishment and the legacy signed grant path still exist; removal of obsolete affected infrastructure/tests is incomplete.
- Genuine content/mechanics gaps to preserve: unavailable ordinary item definitions and their contextual constraints, incomplete language/spell references, unresolved vehicle qualification execution, and undefined Construct fuel/contextual operation/modification rules. Existing authorized manual state is not evidence of a rules-compliant configuration. No invented definitions or power/fuel semantics were added.
- Complete the remaining implementation and test against the two conventional, Red/Bronze, Medium wheeled, Street-Raised/Sage, and Street-Raised/Criminal fixtures with reload, access denial, duplicate retries and ordinary manual adjustments. Do not merge until the exact integrated candidate is accepted.

