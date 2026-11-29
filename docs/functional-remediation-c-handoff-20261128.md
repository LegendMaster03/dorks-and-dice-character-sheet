# Workstream C — Executable Gameplay and Runtime State
**Date:** 2026-11-28 (America/New_York)
**Disposition:** Partial implementation; not merge-ready or acceptance-complete.

## Exact revisions

| Repository | Verified main baseline | Implementation candidate |
| --- | --- | --- |
| Character Sheet | `145f2962eb1262e9e5a888c5dc02252431fa60cb` | `534e3444b7341668055b3f48b3af29fa8637b565` |
| Rules Core | `ce5d59cf730cbcf4d53fd2442a858b91dc460f80` | Unchanged |
| Site | `aa15e85c5edf032275320b20442fe6c09501be5f` | Unchanged |

All three main refs matched the assignment; comparisons were identical. Sheet branch: `fix/functional-remediation-c-gameplay-20261128`. [Draft PR #90](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/pull/90) was opened solely for CI and review; no deployment or merge. This handoff is a documentation-only descendant of the implementation candidate.

## Implemented increment

1. Shared spellcasting resource editor: prevent invalid negative, fractional, empty and over-cap values from reaching the mutation handler; restore the displayed saved value and expose a specific accessible range/error message. A subsequent valid input clears feedback and submits the original backend resource key. This addresses the integrated Warlock over-cap reproduction; backend resource resolution was not changed.
2. Harvesting: use the existing ordinary inventory transaction `operationId` and preserve the exact ordered additions payload. A browser-retained pending record is saved before submitting. A lost or unconfirmed response leaves the same record available for an explicit retry, including after reload. The confirmed record remains visible until the player starts a new harvest, which clears the completed record and resets check inputs. No automatic retry or award occurs on reload. Existing native calculation and quantity handling are retained.
3. New regression coverage exercises rejected resource values, valid subsequent submission, a simulated lost Harvesting response, identical request/ID replay through a fresh workflow, completion retention and explicit new-attempt reset. It is a mocked client interaction test, not a live HTTP/database/browser acceptance test.

## Native contracts and safeguards

- Existing `POST /api/characters/{characterId}/state/inventory/transaction` accepts optional GUID `OperationId`. Client now passes it for Harvesting awards. Existing PostgreSQL transaction locks the character root, binds the key to a hash of ordered consumptions/additions, writes the receipt atomically with inventory, and returns state on identical retry. Different payloads with the same key are rejected. Authentication, character permissions, validation and ordinary inventory ownership remain unchanged.
- Existing `/harvesting/outcome` and Manufacturing calculation are untouched. The client does not invent quantities or calculations.
- Existing resource editor uses projected maximum and current; `/resources/resolve` is unchanged. Rejected client drafts do not invoke persistence.
- No cryptographic mechanical grant or fictional-event certification was added. Existing unnecessary mechanical authority requirements for scoped checks, innate runtime and general recovery have not yet been removed by this increment.

## Validation

Local Git clone failed (DNS resolution of github.com unavailable); no local .NET SDK. Source review and publishing used the GitHub connector. Remote CI results observed on exact implementation candidate `534e3444b7341668055b3f48b3af29fa8637b565`:

| CI | Observed result |
| --- | --- |
| [Validate Character Sheet](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46205292846) | Frontend build (including client tests, type check and Vite build), lifecycle guard, PostgreSQL startup, .NET restore/test, cleanup and Compose validation passed. Container build in progress at handoff. |
| [Real Native Core contract smoke](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46205292819) | Success |
| [Pinned current Core/Sheet integration](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46205292873) | Success; historical workflow pin does not imply exact current gameplay acceptance. |
| [Historical isolated browser](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46205292842) | In progress at handoff |
| [Integrated exact candidate workflow](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46205292889) | In progress at handoff |

Branch-specific E and B workflows skipped; not passes. Commands executed by standard CI include:

```sh
cd src/CharacterSheet.Web/Client
npm install --no-audit --no-fund
npm run build
# From repository root, against disposable PostgreSQL:
dotnet restore dorks-and-dice-character-sheet.slnx
dotnet test dorks-and-dice-character-sheet.slnx --configuration Release --no-restore -p:BuildClient=false
docker compose -f docker-compose.yml config >/dev/null
```

No direct browser session or deployment was available. The original and integrated acceptance report excerpts were retrieved from the Library and corroborate the baseline resource and Harvesting observations; the evidence ZIP was not retrieved/inspected. Do not treat the new fixture as a repeat of the live Aberration or Warlock scenario. No new browser screenshots or real acceptance characters were created.

## Acceptance matrix

| # | Operation | Status at this checkpoint |
| --- | --- | --- |
| 1 | Ordinary Orc Warlock ability checks | Open; ordinary roll UI remains unavailable |
| 2 | Initiative | Open |
| 3 | Ability saves | Open |
| 4 | Fortitude, Reflex, Will | Open |
| 5 | Skill/competency checks | Open; training composition integration with B |
| 6 | Normal, Advantage, Disadvantage, Take 10, Take 20 | Open; shared selector currently exposes Normal/Advantage/Disadvantage/Emphasis; verify Take eligibility in native rules before adding |
| 7 | Condition roll effects | Open; native `/conditions/roll-mode` exists |
| 8 | Scoped Upbringing | Open; existing scoped-check route requires independent event provider; simplify to ordinary applicable task/state inputs |
| 9 | Origin/class features | Open |
| 10 | Independent Infernal innate entitlements and usage | Existing read-only presentation; runtime not implemented |
| 11 | Pact Magic expenditure/recovery | Existing baseline live success; not rerun here |
| 12 | Independent resource pools | Existing projection; innate runtime separation unverified |
| 13 | Maximum feedback | Implemented and client CI passed; live browser reproduction outstanding |
| 14 | Short and Long Rest | Existing resource-only recovery; general rest open |
| 15 | Damage/healing | Existing baseline live success; not rerun here |
| 16 | Harvesting quantity and awards | Prior live success retained; new client receipt path not yet verified in browser |
| 17 | Duplicate Harvesting prevention | Client stable replay implemented; real server/browser replay and multi-session acceptance outstanding |
| 18 | Manufacturing | Existing manual calculation retained; output completion not verified |
| 19 | Reload persistence | Client fresh-workflow replay covered; browser/database acceptance outstanding |
| 20 | After advancement | Open; integrate A |
| 21 | Despite unrelated unpublished content | Open; no new global gating added |

## Changed files and integration

- `src/CharacterSheet.Web/Client/src/app-state.ts` (shared state, coordinate integration with A/B).
- `src/CharacterSheet.Web/Client/src/character-state-api.ts` (additive transaction input field).
- `src/CharacterSheet.Web/Client/src/features/harvesting/harvesting-award-receipt.ts` (new browser retry helper).
- `src/CharacterSheet.Web/Client/src/features/harvesting/harvesting-workflow-core.ts`.
- `src/CharacterSheet.Web/Client/src/features/harvesting/harvesting-workspace.ts`.
- `src/CharacterSheet.Web/Client/src/ui/procedure-components.ts`.
- `src/CharacterSheet.Web/Client/test/interaction-regressions.test.mjs`.
- `src/CharacterSheet.Web/Client/test/workspace-mechanics.test.mjs`.

No database migration, gateway, progression, Origin creation, or native ruleset changes. Preserve Workstream A's ownership of advancement and capacity and Workstream B's ownership of establishment/training composition. Reconcile shared state/API/UI changes rather than reverting either side.

## Remaining defects, decisions and limits

- Browser local storage was chosen as a bounded client retry journal to reuse the already durable server receipt without inventing a new mechanical authority system. It is not canonical gameplay state. Same-browser reload recovery is supported by the implementation; clearing storage, cross-device use, concurrent tabs creating separate IDs, failed storage access, and corrupted records are not fully handled by a durable server attempt identity. Storage failure prevents a new unjournaled award. A definitive permanent failure may leave the pending record requiring manual recovery. Test concurrent tabs and navigation during an in-flight award; do not claim full exactly-once semantics across distinct operation IDs.
- The completion card and explicit Start New Harvest control are a narrow UX decision made to distinguish legitimate identical new harvests from replays. This alters the post-award flow and needs player/browser review.
- Core's native condition resolver and resource spend/recover are implemented. Scoped Upbringing currently accepts only a check-event ID and requires an independent provider. Innate ledger initialization/advancement and replacement paths have provider requirements; simplify ordinary runtime inputs without bypassing account/character access or database validation. These are integration gaps, not proof that the rules are unpublished.
- Ordinary rolls, feature actions, passive contributions, runtime innate usage, general recovery and independent defense projection remain unimplemented in this branch. Do not treat them as blocked solely by content or claim this workstream complete.
- The reviewed API does not advertise a general ordinary roll endpoint, and the existing Sheet selector does not include Take 10/20. Inspect the current native eligibility/selection implementation before adding rules; do not infer missing rule details or copy calculations into Sheet.
- Unpublished executable Fire Bolt, Hellish Rebuke, Darkness, ordinary equipment/learned spells and some feature definitions are genuine content boundaries reported by prior reviews. Do not invent spell effects, gear definitions, or feature automation. Source entitlement tracking is independently implementable. Manufacturing output and manual defense contributions need separate contract review.

**Next required work:** implement sections A–E and remaining F–I of the assignment, then run the exact integrated 21-scenario acceptance matrix with A/B, including real persisted Harvesting lost-response retry, reload, distinct legitimate repeated attempt, resource maximum feedback, and the original single/multiple component reproductions. Keep the draft PR open and do not merge or deploy until independent acceptance supports it.
