# Functional Workstream A — effective character projection handoff

Date: 2026-11-28

**Status: partial implementation; not accepted for merge or deployment.** F-02 remains open.

## Repository revisions

| Repository | Pinned baseline | Implementation candidate |
|---|---|---|
| Character Sheet | `afe1e3395adef65914817d3fdcf2ffbdddcd5a29` | `150e1d2d8ac3a86e9e731ca582f6f325a6c9b6e3` (this handoff is a subsequent documentation commit) |
| Rules Core | `b1def19cdd83c2014e705f59a1b5fd8b6c5e7cbc` | `9fc7a870cf4265e3de63a691807a6fd93d076e55` |
| Site | `aa15e85c5edf032275320b20442fe6c09501be5f` | Unchanged; pinned reference only |

Both implementation branches are `feature/functional-a-projection-20261128`. Core draft PR #221 was opened solely to enable PR-triggered CI; no merge or deployment authorized.

## Changes

- Character Sheet consumes a request-local Origin numeric-coverage result from the existing direct Origin re-evaluation. The entire saved profile, source draft, event and committed revision must match. Recheck the catalog fingerprint at projection time. An older Core or absent coverage fails closed.
- Separate ability, save, initiative, HP, training and defense dependency gates replace the unconditional committed-Origin blocker. Independent class proficiency is retained. Unestablished native Life Experience choices are not interpreted as grants. Unknown equipped or attuned effects still withhold values that may depend on them.
- Validate each stored hit die against the exact class occurrence, level and current native die faces; require complete nonduplicated history before sending gains. Preserve separately stored current HP.
- Introduce request-local `VerifiedPrimaryProjectionInputs` for authoritative composed training and typed defense contributions. The bridge checks exact build/state instances, character ID, Origin revision and fingerprint. Do not add independently persisted grants a second time. Native AC profiles are rendered only with complete typed contributions including dexterity and size. No producer is registered yet; the fixture is not a production authority.
- Core exposes `primaryProjectionCoverage` on direct Origin review and `hitDieFaces` on native class option summaries. Coverage uses existing native source-occurrence/passive verification and bounded characteristic shapes; it does not authorize other grants, interpret arbitrary traits or calculate numbers locally.
- Core requires a Dexterity contribution to project defenses, invalidates extended saves and AC with unresolved governing ability effects, and isolates initiative from conditions that do not affect it.
- Diagnostics distinguish missing inputs, unverified authority, stale fingerprint, and categorized gateway failures. Native issue codes are retained. Complete player-facing per-value diagnostic presentation is not implemented.

## Native contracts

- `/characters/project`: numerical kernel remains in production use; no retired API or parallel local calculation.
- `/origins/preview`: new coverage is used only following full server-side committed direct Origin verification; a preview itself is not authority.
- `/catalog/options`: revision-matched class hit-die metadata.
- `/characters/effective-state-baseline`: gateway operation added. Evaluated but not used for production presentation. It accepts only a primary-only state and explicitly empty revision-zero manifestation ledger, then calls the existing native projector. It reports `effectiveMechanicsReady: false`; it does not certify source inputs. Do not fabricate an empty ledger to bypass authority.
- `/characters/effective-state` and `/characters/training/resolve`: delegated gateway operations added, not invoked in production. At the pinned Core revision their production authority providers are not configured. These routes require verified source state and revision evidence; fixture inputs cannot substitute for them.

## Integration boundaries for B, C and D

B: provide committed, verified Origin state and current-profile applicability, including exact revision and native fingerprint. Direct Origin uses existing full-profile review; mixed, biological custom and Construct composition need their own native authority adapter. No establishment or grant persistence changes in A.

C: supply authoritative earned Life Experience, Class and other training results, composed exactly once and scoped to the same snapshots. `VerifiedPrimaryProjectionInputs.Skills` and `.Competencies` are complete final input maps, not previews. Null means unresolved; an empty verified map is not the same as null. Production wiring of the authority provider and application of native training response remain outstanding.

D: provide complete typed AC contributions from verified equipped items and applicable Origin/Class effects, including Dexterity and size. Missing contributions remain unresolved. No equipment catalog reconciliation or new combat rules were added. Additional independently verified equipment-effect coverage is needed to avoid withholding unrelated totals when equipped effects are unknown.

## Shared files changed

Character Sheet:
- `src/CharacterSheet.Application/Characters/CharacterPresentationService.cs`
- `src/CharacterSheet.Application/Characters/CharacterOriginParentNativeReviewService.cs`
- `src/CharacterSheet.Application/Characters/VerifiedOriginIntrinsicReader.cs`
- `src/CharacterSheet.Application/Characters/Projection/NativeCharacterPresentationBridge.cs`
- `src/CharacterSheet.Application/Characters/Projection/VerifiedPrimaryProjectionInputs.cs` (new)
- `src/CharacterSheet.Application/RulesCore/INativeRulesCoreGateway.cs`
- `src/CharacterSheet.Web/DelegatedRulesCoreGateway.cs`
- `tests/CharacterSheet.UnitTests/NativeCharacterPresentationBridgeTests.cs`

Rules Core:
- `src/RulesCore.Mechanics/NativeOriginPrimaryProjectionCoverage.cs` (new)
- `src/RulesCore.Mechanics/NativeCharacterProjector.cs`
- `src/RulesCore.Mechanics/NativeConditionEffects.cs`
- `src/RulesCore.Host/NativeOriginApiEndpoints.cs`
- `src/RulesCore.Host/NativeMechanicsEndpoints.cs`
- `tests/RulesCore.Mechanics.Tests/NativeOriginPassiveEntitlementProjectorTests.cs`
- `docs/native-mechanics-api.md`

## Validation

Local .NET SDK and direct Git remote access were unavailable in the execution environment. Repository changes were made through the authenticated GitHub API. No locally executed automated test result is claimed. Character Sheet Validate Character Sheet workflow for implementation candidate: https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195690371 (**passed** for implementation commit `150e1d2d8ac3a86e9e731ca582f6f325a6c9b6e3`). Rules Core structure validation passed for `9fc7a870cf4265e3de63a691807a6fd93d076e55`: https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46195880687. Native API CI was in progress for that revision: https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46195880665. The subsequent documentation-only Sheet revision has its own validation run. Verify exact head results before acceptance.

Test commands to run in checked-out candidate repositories:

```sh
dotnet test tests/CharacterSheet.UnitTests/CharacterSheet.UnitTests.csproj -c Release
dotnet test tests/RulesCore.Mechanics.Tests/RulesCore.Mechanics.Tests.csproj -c Release
```

Run repository-wide CI and integration tests as well. Tests added for verified direct-Origin coverage, forged manifestations, class occurrence and hit-die history, verified training and four AC profiles, stale fingerprint. Fixture projection values are not a real Orc/Tiefling end-to-end calculation. Real level 1/5 Orc Warlock and level 1 Infernal Tiefling Rogue acceptance, supported/unsupported conditions, incomplete Life Experience, missing equipment, valid training, reload and advancement must still be executed. Do not treat fixture case names as acceptance evidence.

## Remaining limitations and risks

- No production verified training or defense provider is wired. Native training totals and AC remain unresolved for committed Origins without those producers.
- Coverage is conservative, bounded to direct first-party Origin traits; biological and Construct state, active manifestations, HP bonuses and broader passive entitlements are not yet composed. Unknown characteristic shapes fail closed. Passive senses already supported remain.
- Class feature effects, including unestablished ability-score increases, may require further source composition. Base-score-only projection must not be mistaken for fully composed effective mechanics. Audit actual level-5 Warlock grant coverage before playtest acceptance.
- Warlock lacks executable extended-save progression in the pinned catalog; Rogue lacks explicit proficiency progression in its native rows. Do not synthesize either. Native Core still needs to handle missing class training, unsupported effects and form applicability explicitly.
- Unknown equipped/attuned effects are not yet isolated by dependency. This is an incomplete part of requirement B, not a reason to invent a verified zero.
- Verify coverage of actual direct Orc and Infernal Tiefling characteristics and hit-die option metadata through native integration. No real browser test or persisted advancement/reload acceptance was performed.
- Check the shared-file changes for conflicts with other parallel workstreams. Consume new Core and Sheet together; do not merge either independently as a claim of F-02 closure.
- Static self-review is not a substitute for compilation, automated regression testing, or independent live acceptance.

No main branch modifications, merges or deployment performed.
