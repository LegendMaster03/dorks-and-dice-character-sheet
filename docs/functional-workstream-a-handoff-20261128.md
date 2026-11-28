# Workstream A — Effective Character Projection
**Date:** 2026-11-28  
**Disposition:** Tested implementation increment; F-02 remains open. Do not merge or deploy as a completed acceptance candidate.

## Exact revisions
| Repository | Pinned starting revision | Implementation candidate |
|---|---|---|
| Character Sheet | `afe1e3395adef65914817d3fdcf2ffbdddcd5a29` | `a6d667c83d9fe1bae29db1dc10c1154bbfebe362` |
| Rules Core | `b1def19cdd83c2014e705f59a1b5fd8b6c5e7cbc` | `e31bd9823df3e1e968574c05cbd7ca4d8032aa5e` |
| Site | `aa15e85c5edf032275320b20442fe6c09501be5f` | Unchanged |

Both development branches are `feature/functional-a-projection-20261128`. This handoff is a subsequent documentation-only commit on the Sheet branch. Core draft PR #221 is for CI; no merge or deployment was performed.

## Implemented changes
- Direct Origin review supplies native primary projection coverage. The Sheet binds verified Origin evidence to the character, committed revision and ruleset fingerprint rather than treating the presence of an Origin as a reason to suppress all mechanics.
- Projection separates independent primary inputs from incomplete training, class ability allocation, conditions, hit-point history, equipment and defense contributions. Unknown effects are not interpreted as zero.
- Native class metadata supplies hit die faces. Saved HP gains are checked for the correct class occurrence, level, completeness and valid die range before passing to the native projector; current HP is not inferred from maximum HP.
- Native training is consumed in the production presentation path when verified Origin and aggregate revision and both Life Experience selections are present. `NativeVerifiedTrainingReader` validates the identity, revision, fingerprint, response scope, primary scores/advancements/choices and composed training maps. It rejects stale, rejected, malformed or inconsistent results. Native composition is consumed once; it is not added again locally. A failed training read does not erase unrelated statistics.
- Internal build/state views carry the aggregate mutation revision. The service checks the revision and committed Origin snapshot again before publishing calculated presentation. Revision changes fail closed.
- The Core request distinguishes raw creation ability inputs from already composed primary scores. An earned but unallocated native ASI-or-feat entitlement invalidates dependent effective scores, modifiers, saves, initiative, maximum HP, AC and training totals. Independent level, proficiency, movement and resource information remains available. No ASI choice is manufactured. The Sheet accepts a verified, complete effective score map through its typed integration boundary.
- Native conditions retain independently resolved values; Blinded does not suppress initiative merely by existing. Tests now assert the approved dependency behavior. Supported typed training and defense contributions flow to the native kernel, including all four AC profiles.
- Diagnostics distinguish missing inputs, unsupported mechanics, unverified authority, stale fingerprints, transport failures and invalid responses where encountered. The bridge outcome exposes `VerifiedTotalLevel` and `NativeFingerprint` for D.

## Native contracts and integration
- `/characters/project`: production kernel; native calculation is retained.
- `/characters/training/resolve`: production consumer now implemented; the Core's independently authorized production provider remains absent. Do not substitute fixture authority.
- `/characters/effective-state-baseline`: inspected and gateway surface available; primary-only result is not evidence of an authorized manifestation ledger. Do not invent an empty ledger to claim effective-state completeness.
- `/characters/effective-state`: full integration remains dependent on authoritative current manifestation and character state providers.
- Direct Origin review coverage and native catalog class metadata are additive native surfaces; older or incomplete responses must not certify unsupported values.

### Workstreams B, C and D
- B supplies established, revision-pinned authoritative Origin profiles and the evidence for custom Biological/Construct origins. A consumes those results; it does not persist establishment.
- C supplies verified training/grants and a production authority provider. A's reader accepts the native composed primary response and checks the saved revision; the C branch's detached training plan and A's gateway methods need reconciliation during integration. Do not add grants twice.
- The typed `VerifiedPrimaryProjectionInputs` boundary accepts independently verified training, effective ability scores and defense contributions, only when character/revision/fingerprint/primary inputs match. These fixture paths are tested; production providers for all such evidence are not complete.
- D uses the bridge's verified total level/fingerprint; preserve D's separate innate spell presentation. Reconcile shared bridge, review and presentation service changes. No resource, grant, or gameplay persistence workflows were implemented here.

## Changed files / integration conflicts
Character Sheet:
- `src/CharacterSheet.Application/Characters/CharacterBuildService.cs`
- `src/CharacterSheet.Application/Characters/CharacterStateService.cs`
- `src/CharacterSheet.Application/Characters/CharacterPresentationService.cs`
- `src/CharacterSheet.Application/Characters/CharacterOriginParentNativeReviewService.cs`
- `src/CharacterSheet.Application/Characters/VerifiedOriginIntrinsicReader.cs`
- `src/CharacterSheet.Application/Characters/Projection/NativeCharacterPresentationBridge.cs`
- `src/CharacterSheet.Application/Characters/Projection/VerifiedPrimaryProjectionInputs.cs`
- `src/CharacterSheet.Application/Characters/Projection/NativeVerifiedTrainingReader.cs`
- `src/CharacterSheet.Application/RulesCore/INativeRulesCoreGateway.cs`
- `src/CharacterSheet.Web/DelegatedRulesCoreGateway.cs`
- `tests/CharacterSheet.UnitTests/NativeCharacterPresentationBridgeTests.cs`
- `tests/NativeCoreContractProbe/Program.cs`
- `.github/workflows/functional-a-projection-contract.yml`

Rules Core changes encompass `NativeOriginPrimaryProjectionCoverage.cs`, `NativeMechanicsContracts.cs`, `NativeCharacterProjector.cs`, `NativeConditionEffects.cs`, `NativeOriginApiEndpoints.cs`, `NativeMechanicsEndpoints.cs`, `docs/native-mechanics-api.md` and the mechanics tests `NativeMechanicsTests.cs`, `NativeOriginInnateSpellProgressionTests.cs`, `NativeOriginPassiveEntitlementProjectorTests.cs`.

## Validation
Local .NET execution was unavailable; builds/tests were run in GitHub Actions. Latest Core implementation candidate:
- [Structure validation](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46198209915): passed.
- [Full native API CI](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46198209903): passed.

Latest Sheet implementation candidate:
- [Exact cross-repository native projection contract](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198278374): passed against Core `e31bd9823df3e1e968574c05cbd7ca4d8032aa5e`.
- [Full Sheet validation](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198278397): in progress when this handoff was prepared. The previous implementation candidate `b5ff7ed44c07f55aebad95367721ddeb987565c0` passed [full Sheet validation](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46197923874), including database/container smoke.

Commands for local reproduction with the exact checked-out repositories:
```sh
dotnet test tests/CharacterSheet.UnitTests/CharacterSheet.UnitTests.csproj -c Release
dotnet run --project tests/NativeCoreContractProbe/NativeCoreContractProbe.csproj -p:RulesCoreCheckout=/path/to/rules-core -p:DefineConstants=FUNCTIONAL_A_PROJECTION -- /path/to/rules-core/data/rulesets
```
Core mechanics tests and complete native API workflow are also required. See workflow run logs for the complete invoked commands.

The real-catalog probe uses native authorized Origin construction and the actual native projector through the Sheet bridge, with explicitly verified source fixtures for the authority-dependent paths. It covers Orc Warlock levels 1 and 5 and Infernal Tiefling Rogue level 1; incomplete Life Experiences; valid/invalid HP history; supported/unsupported conditions; missing equipment; typed skill/competency and defense inputs; stale fingerprint; different class levels and verified versus raw ability inputs. The level-five fixture supplies an already verified +2 Charisma allocation to exercise effective score composition; raw unallocated scores correctly remain unresolved. This is not proof of production grant persistence, actual browser acceptance, or database advancement/reload behavior.

## Remaining work and limitations
- Production authority providers for verified training, effective state, custom Origin establishment and Construct operating state are missing at the pinned/parallel candidates. Integrate rather than fabricate the authority or duplicate persistence.
- Production typed defense contributions and complete equipment effects remain unwired. Unknown equipped/attuned effects are still conservatively invalidated; more granular dependency isolation requires authoritative contributions. The four-profile fixture passes but live AC is not certified.
- Broader verified passive characteristics, other movement modes, custom-origin mechanics and active manifestation consumption are not complete.
- Native Rogue proficiency and Warlock extended saving-throw progression are not authored in the pinned native ruleset; leave them unresolved. Class ASI allocation needs authoritative input; an earned feature is not an applied allocation.
- The required persisted advancement/reload and live browser acceptance scenarios have not been completed.
- Parallel branches changed shared files, especially the review/presentation bridge and gateway. Resolve conflicts and rerun the exact-pinned probe, full suite and independent functional acceptance after integration. Do not report F-02 closed on the basis of fixtures alone.

No main branch changes, merges or deployments were performed.
