# Workstream D — gameplay operations handoff (2026-11-28)

## Status and exact revisions

Partial implementation; not an acceptance-complete candidate. No merge or deployment authorized or performed.

- Character Sheet baseline: `afe1e3395adef65914817d3fdcf2ffbdddcd5a29`.
- Branch: `feature/functional-d-gameplay-20261128`.
- Harvesting/Manufacturing implementation: `16dbe70cc28c4257d404d75bc42e0785a73a1259`.
- Innate entitlement presentation implementation: `a943a64a7c89705861d4c9cc2586df5c133beda2`.
- Rules Core baseline consumed: `b1def19cdd83c2014e705f59a1b5fd8b6c5e7cbc`; unchanged.
- Site baseline specified: `aa15e85c5edf032275320b20442fe6c09501be5f`; unchanged.
- This documentation commit follows the two implementation commits above; its exact revision is the published branch head at handoff.

## Implemented operations and root-cause investigation

Harvesting F-08: Existing draft editing and native request construction already preserve manual edits when the UI commits them. The Character Sheet proxy forwards the nested table request; the pinned Core resolver applies manual quantity edits and copies the quantity into the outcome. The exact browser failure has not been reproduced. A concrete client-side vulnerability was identified: quantity/DC fields used change-only events while other controls can rerender the workspace. Valid edits now commit on input and change. Intermediate invalid edits wait for validation; fractional numeric input is no longer silently truncated at the affected controls. Outcome presentation identifies the returned quantity or its absence.

Award guards reject concurrent or already completed submissions in the active workspace and invalid award quantities. Successful transactions mark completion before asynchronous presentation refresh. Ordinary inventory remains the destination. This is not durable exactly-once award enforcement: the ordinary inventory transaction endpoint has no operation receipt or persisted harvesting attempt identity. Retries after an ambiguous network response, reload, or independent session remain unverified and require a durable idempotency contract.

Manufacturing: text/time draft controls also used change-only events. Input handlers now retain the values before rerender, and entered-roll submission and completion no longer depend on stale button state captured before the draft changed. The workflow retains its validation and native resolution gates. Duplicate completion is guarded within the active workspace. Exact live root cause and end-to-end calculation/award still need browser and native integration verification.

Innate magic F-07: the committed-character presentation now obtains native total character level from the existing character projector, reuses the owner-authorized direct-Origin review with that level, checks exact committed revision/ruleset and the active native fingerprint, and consumes the returned native innate spell course. Spell profiles expose separate source, grant identity, configured casting ability, current or future level entitlement, and authored usage/recovery information. Fixed-spell definitions are not prerequisites to entitlement presentation. No resource editor, cast action, invented effect, or assumed current balance is emitted. The presentation does not distinguish individual missing spell definitions from other unavailable execution; all cards explicitly label execution unavailable.

This slice supports initial direct first-party Origins recognized by the existing review. Mixed Origins and revised profiles are not treated as direct verified grants. The native ledger architecture is unchanged. `CharacterInnateSpellLedgerService` and `NativeDirectInnateSpellLedgerEvaluator` already provide the authorization/initial-bootstrap/CAS boundary, but no user-facing initialization or subsequent trusted transitions are wired by this increment.

## Native contracts consumed and blocked

- Character projection: `advancement.total-level` with resolved status and matching ruleset fingerprint.
- Existing `/origins/preview`: source-verified direct reconstruction, now with server-derived characterLevel; `innateSpells` status, level, grant/source ID, spell ID, ability, availability, unlock level, usage, recovery.
- Existing `/harvesting/resolve` and `/harvesting/outcome`: table manualEdits, component quantities and native awarded outcome; assessment, carving, helper and cumulative DC calculations remain Core-owned.
- Existing Manufacturing resolver and ordinary `/state/inventory/transaction`: unchanged calculation and persistence interfaces.
- Existing `/api/mechanics/v1/origins/innate-spells/ledger/initialize-preview`: source-matched initial candidate only. No general trusted transition endpoint is available at the pinned baseline. Core's internal ledger Apply/Advance logic is not an authorization to expose arbitrary spend/rest/advance from Sheet. A server-owned action/recovery/advancement event contract and exact persisted revision checks are needed. Missing published executable Fire Bolt, Hellish Rebuke, Darkness definitions remain outside this workstream.
- Dynamic native class resources already use projected resource IDs and capacity. Existing resource-only recovery and Pact Magic progression were reported in the baseline acceptance, not newly end-to-end verified here. Initialization, general feature action execution, capacity migration and rest-event replay prevention are not completed by this increment.
- Full HP recovery, condition roll effects, ability/skill/save/initiative correctness depend on authoritative projection; no substitute calculations added. Native equipment, recipe catalogs and unfinished combat systems are outside scope.

## Integration with A, B and C

A: integrate the bridge's additive Outcome.VerifiedTotalLevel and NativeFingerprint fields with the effective projection changes; retain independent level verification and active catalog checks. Preserve projected spellcasting/resource profiles when appending the read-only Origin cards. A remains responsible for effective statistics, not this workstream. Gameplay operations must use the integrated authoritative values.

B: only committed authoritative Origin, matching initial source draft and receipt qualify for direct review; no guided proposal is itself entitlement evidence. New establishment/Origin revision pathways require corresponding verified entitlement/ledger evidence. Starting grants must remain ordinary inventory.

C: scoped upbringing/background and training effects must enter native check evaluation via C's verified interfaces and A's effective projection. This branch does not calculate or duplicate them. No new C interface was established by this increment.

## Changed files

Harvesting and Manufacturing:
- src/CharacterSheet.Web/Client/src/features/harvesting/harvesting-workspace.ts
- src/CharacterSheet.Web/Client/src/features/harvesting/harvesting-workflow-core.ts
- src/CharacterSheet.Web/Client/test/workspace-mechanics.test.mjs

Innate presentation (shared with A/B):
- src/CharacterSheet.Application/Characters/CharacterOriginParentNativeReviewService.cs (optional server-only level, private verified course)
- src/CharacterSheet.Application/Characters/CharacterPresentationService.cs (additive read-only course presentation)
- src/CharacterSheet.Application/Characters/Projection/NativeCharacterPresentationBridge.cs (additive level/fingerprint outcome)
- src/CharacterSheet.Application/Characters/Projection/NativeInnateSpellPresentation.cs
- tests/CharacterSheet.UnitTests/NativeInnateSpellPresentationTests.cs

## Tests and observed results

- Harvesting/Manufacturing commit: [Validate Character Sheet run 46195391576](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195391576) completed successfully. Existing workflow runs frontend tests/build, .NET tests including disposable PostgreSQL, compose and container smoke checks. Added fake-DOM input regressions for Antenna and Manufacturing text/time/die retention and enabled submission. This is not live browser or native HTTP acceptance.
- Innate presentation commit: [Validate Character Sheet run 46195871095](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195871095) in progress when checked. Added mapped Infernal course fixture at levels 1, 3 and 5 with Charisma and separate source IDs; verifies no executable resources, rejects level mismatch and unresolved course. Fixture is synthetic native response, not the committed live Rogue.
- Local checkout and .NET execution unavailable in this session (GitHub clone DNS failure and no dotnet executable). Remote connector allowed pinned source review and publishing; GitHub Actions supplies executable validation.

### Required acceptance still outstanding

1. Committed Infernal Tiefling Rogue browser presentation and reload/advancement; mapping test added, integration not yet proven.
2. Innate ledger user-facing initialization, spend, recovery, reload; blocked by missing integration and trusted transition contract.
3. Warlock levels 1–5 capacity progression and operations; baseline observed, not rerun.
4. Independent class and innate usage pools; read-only entitlement separate, runtime ledger separation not exercised.
5. Aberration 3 + 3, one Antenna, exact native evaluation to ordinary inventory; input regression only.
6. Successful multi-component native harvest, not rerun.
7. Durable exactly-once award across reload/ambiguous retry, not implemented.
8. Manufacturing input retention tested at DOM boundary; calculation and inventory transfer not newly verified.
9. Checks and save modes, not newly verified.
10. Condition application/removal and dependent rolls, not newly verified.
11. Damage/healing against authoritative HP, dependent on A, not newly verified.
12. Rest/recovery, not newly verified.
13. Reload/advancement persistence across all supported operations, not newly verified.

## Integration instructions

Keep the branch isolated. Integrate the two commits onto the combined workstream candidate, reconciling the shared presentation and review files with A and B. Retain the existing native preview and state boundaries. Re-run full validation after integration against exact Core/Site revisions and perform the requested browser scenarios before declaring F-07 or F-08 closed. Durable award receipt and trusted ledger runtime integration remain implementation tasks, not merely acceptance tests. Do not merge or deploy this branch as an acceptance-complete candidate.
