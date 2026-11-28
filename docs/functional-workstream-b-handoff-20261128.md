# Workstream B — authoritative character establishment checkpoint

**Status: incomplete. Do not merge or deploy.** F-01 is not resolved in the live guided workflow. This branch implements the transaction and integration boundaries, strengthens conventional activation, and adds the named native authority transports. It does not authorize or establish a custom Origin in production.

## Exact revisions

| Repository | Pinned baseline | Development revision |
|---|---|---|
| Character Sheet | `afe1e3395adef65914817d3fdcf2ffbdddcd5a29` | `cfe4d276953586e7c029e35bed036a47d1ee29c3` (code checkpoint; this handoff is a subsequent documentation-only commit) |
| Rules Core | `b1def19cdd83c2014e705f59a1b5fd8b6c5e7cbc` | unchanged |
| Site | `aa15e85c5edf032275320b20442fe6c09501be5f` | unchanged |

Branch: `feature/functional-b-establishment-20261128`. Draft PR [#86](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/pull/86) was opened to run validation, not to request merge approval.

## Implementation and lifecycle

- Site roster Active/Archived remains separate from Sheet creation eligibility. Existing conventional authorized Origins remain authoritative at their stored revision. The existing BuildInProgress marker is not proof of creation eligibility, and the new receipt does not reclassify old characters.
- `CharacterOriginInitialActivationService.VerifyAsync` derives a conventional initial Origin command from the server-owned saved draft, fresh native response and exact catalog fingerprint. It reports Verified, not Applied. Existing ApplyAsync delegates to this path and commits once using the existing CAS store. Unpinned/stale catalogs and a changed character aggregate revision now reject.
- `CharacterEstablishmentService.EstablishAsync` accepts a request ID, expected character/Origin/draft revisions, ruleset and fingerprint; checks Site owner and edit lifecycle; replays an existing receipt or invokes exactly one trusted aggregate verification provider. It checks matching character/request and Site access again before the persistence call. The second access check uses the existing request-scoped Site projection; it is not a distributed revocation guarantee.
- `GET /api/characters/{id}/establishment` reads the receipt or reports NotRecorded (not a claim that a legacy character is new). POST to the same path submits the exact revision-bound request. No proposal, grant, installation state or authorization assertion is accepted as a plan from the browser.
- No production aggregate verification provider is registered. The POST returns VerificationUnavailable, deliberately, until authoritative lifecycle eligibility and mandatory requirements are implemented. The endpoint is not a completed Guided Review feature.
- Supported build establishment and current gameplay readiness are different. The receipt records historical completion of a verified supported build, with explicit deferred unpublished nonmandatory content. Never waive a mandatory native requirement. The endpoint does not set effectiveMechanicsReady true. Actual equipment/spell publication classification is still a verifier responsibility; no blanket exemption has been implemented.

## Transaction and persistence

`PostgresCharacterEstablishmentStore.CommitVerifiedAsync` takes the root lock, checks the one-time receipt, aggregate revision, exact draft/Origin revisions and ruleset fingerprint, and matches the initial Origin command to the reviewed request. It reuses `PostgresCharacterAuthorizedOriginStore.ApplyWithinTransactionAsync`, which stages the authorized profile and immutable Origin event inside the encompassing database transaction. Existing committed Origins are not reissued. Each independently verified participant is resolved by exact participant ID to one transaction writer; the writer must verify its source revision and stage mutations in the supplied context without committing. Any false result or exception rolls back all changes. The store clears tracked writes on failure.

The transaction advances the aggregate revision and writes a one-per-character establishment receipt. The receipt retains the original normalized request, committed character and Origin revisions, deferred-content codes and participant IDs/source revisions. A matching request ID and matching request replay the durable outcome; same ID with changed parameters conflicts; another ID after establishment reports AlreadyEstablished. Existing inventory, notes, advancement, and other unrelated state are not replaced.

Migration: `20261128221000_AddCharacterEstablishmentReceipts`. New `character_establishment_receipts` table, primary key CharacterId, cascade FK to root, JSONB request/deferred/participant evidence. No historical reclassification or backfill. EF model snapshot updated. This migration has not been deployed; coordinate its ID and snapshot changes with concurrent workstreams.

Local PostgreSQL CAS is not a cross-service atomic transaction. A future authority provider must bind evidence to the current target, actor, source identities, catalog fingerprint and applicable revisions. For external parent sources, it must provide revision validation or a documented bounded-snapshot contract; never claim atomicity across Site, Core, and Sheet.

## Native method-specific authority remaining

### Biological

The pinned Core `/api/mechanics/v1/origins/biological/verified-preview` route invokes `INativeOriginHostBiologicalAuthorityProvider.VerifyAsync` even for native-only donors. It checks actor/target creation access and exact current manifested parent profile revisions, then `EvaluateVerifiedMixed` applies the actual required allocation policy. Optional character-specific choice authority is distinct. No provider is registered in the pinned host. Ordinary preview is not an allocation-gated establishment result. Site's delegated Rules Core context does not include target character ownership; Site's owner projection is restricted to the Character Sheet registration. Parent inspection and alignment on Sheet do not establish the parent relationship.

This branch adds `INativeRulesCoreGateway.PreviewVerifiedBiologicalOriginAsync` and its server-only delegated implementation. Still required: independently authenticate the Core host provider to Sheet's authoritative creation/parent records, verify parent relationship and exact revisions, preserve verified evaluated proposal/profile, contributor/inherited-expression/recombination/finite-choice occurrences and creation allocation evidence, and generate the initial Origin command from the native verified result. No fabricated parent profile or empty-provider fallback.

### Construct

The native `/origins/construct/preview` verifies exact catalog, the authored allowance, assembly/cost, and shared Origin mechanics. Native mechanically authorized initial construction is distinct from evidence that the installation is authorized on a particular character. Preserve the exact saved assembly, component identities and connections and verified allocation/cost/effective characteristics in an installation record bound to the committed Origin revision. Do not treat draft, quote, or preview as the installation event.

This branch adds `INativeRulesCoreGateway.PlanVerifiedConstructOperatingAsync` for `/api/mechanics/v1/origins/construct/operating/plan`. That route independently requires `INativeConstructHostOperatingAuthorityProvider`, exact Origin/operating revisions, current verified installed session, sufficient source evidence and a complete preset. There is no production provider or Sheet operating-state writer yet. The native planner must be used after actual installation authority is persisted; rated power is not fuel or operational evidence. Leave undefined fuel, contextual power, modifications and new balancing/presets deferred.

## Workstream interfaces and integration order

- A (projection): consume committed Origin and receipt independently; use exact committed revisions and current native evaluation. Never use a receipt as a grant or readiness assertion. Custom effective projection remains A's scope.
- C (Life Experiences): contribute a verified participant plan (exact participant ID, source revision, server-generated payload), and register one `ICharacterEstablishmentParticipantWriter` which checks that revision under the root transaction and stages exact authorized grants. Mandatory experience verification must be present in the aggregate verifier; missing integration is not an empty award.
- D (ledgers/gameplay): consume committed state only. Any required creation-time ledger participant must be staged in the same transaction; no independent mutation after a partial commit. Routine gameplay, spell reconciliation and ledger rules remain D's scope.
- E (guided review): use the GET/POST establishment contract, distinguish NotRecorded/VerificationUnavailable/Blocked/Conflict/Applied/AlreadyApplied/AlreadyEstablished, and show explicit mandatory requirement codes and deferred content once provider is available. Do not present legacy roots as editable creation merely because no receipt exists.

Before integrating: establish explicit creation eligibility (including safe legacy migration/assessment), compose and register one `ICharacterEstablishmentPlanProvider` with native mandatory verification and verified Life Experiences and relevant build plans, implement method-specific native authority and installation evidence, then enable the guided action. Revalidate all local and source revisions; ensure missing providers and participant writers remain fail-closed. Avoid independently committing origin activation or C/D writes while composing an initial transaction. Integrate shared-file changes manually; no branch merges have been performed here.

## Changed shared files

`src/CharacterSheet.Application/Characters/CharacterOriginInitialActivationService.cs`,
`src/CharacterSheet.Application/Persistence/ICharacterAuthorizedOriginStore.cs`,
`src/CharacterSheet.Application/RulesCore/INativeRulesCoreGateway.cs`,
`src/CharacterSheet.Infrastructure/Persistence/PostgresCharacterAuthorizedOriginStore.cs`,
`src/CharacterSheet.Infrastructure/Persistence/CharacterSheetDbContext.cs`,
`src/CharacterSheet.Infrastructure/Persistence/Migrations/CharacterSheetDbContextModelSnapshot.cs`,
`src/CharacterSheet.Web/CharacterOriginDraftEndpoints.cs`,
`src/CharacterSheet.Web/DelegatedRulesCoreGateway.cs`, and
`src/CharacterSheet.Web/Program.cs`.
The other application/store/receipt/endpoint/migration files are new. Existing conventional activation tests are modified and `CharacterEstablishmentPersistenceTests.cs` is added.

## Validation and outstanding acceptance

Local Git checkout and .NET SDK were unavailable in this session. GitHub Actions runs were triggered through the branch and draft PR.

- Code `d87df6f7b19c06ccb0f0cba6121dc4e50ee6cfc8`: Validate Character Sheet [46195202024](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195202024), Core contract smoke [46195201974](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195201974), pinned current integration [46195202042](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195202042) passed.
- Code `e8bddcfd0c2182c53e7de755a3c3ca14d9691e2b`: Validate [46195595726](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195595726), smoke [46195595800](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195595800), pinned integration [46195595750](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195595750) passed.
- Code `b203eda6fc11d69d554bc9a057e65589d04ca702`: smoke [46195907986](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195907986) and pinned integration [46195907994](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195907994) passed; Validate [46195907958](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195907958) was canceled by a subsequent revision.
- Three-service browser acceptance failed on each of the first three code revisions. Logs for [46195595766](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195595766) show a Playwright Locator.check timeout selecting Constitution in trait.ancestral-aptitude; input became disabled after click. The branch does not change the guided editor. Baseline reproduction was not established; do not assert the failure is pre-existing.
- At handoff preparation, final code revision `cfe4d276953586e7c029e35bed036a47d1ee29c3` runs [Validate 46196202293](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46196202293), [Core smoke 46196202320](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46196202320), [pinned integration 46196202335](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46196202335) and [browser 46196202269](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46196202269) had not finished. The existing pinned workflow uses its own older Core revision; its pass is not proof of validation against the assignment's exact Core/Site pins.

New tests exercise conventional fingerprint/root revision rejection, verified-plan noncommit, initial fixture establishment, previously committed Origin, replay, stale inputs, missing providers/writers, rollback, deferred-content receipt, reload, and preservation of inventory/notes/advancement. These tests are controlled persistence/application fixtures, not proof of real native Red/Bronze or medium wheeled Construct establishment. Real Orc, Red/Bronze, wheeled Construct, existing-character contributor authorization, operating transitions, complete mandatory build verification and live Guided Review acceptance are outstanding. Run the full suite on the integrated exact revisions and independently exercise the live native authorization path before requesting review/merge.
