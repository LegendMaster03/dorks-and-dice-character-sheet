# Workstream B — authoritative character establishment handoff

**Status: partial functional acceptance; integration candidate, not merge or deployment approval.** This continuation supersedes the earlier infrastructure checkpoint. Native-only Biological and initial Construct Origin establishment now operate on the server. Whole-character establishment is wired to a production verifier but remains fail-closed without the mandatory Life Experiences verification/writer. Existing-character Biological relationships and production Construct source authority remain unresolved. F-01 is not yet accepted in the live guided UI.

## Revisions

| Repository | Assigned baseline | Development candidate |
|---|---|---|
| Character Sheet | `afe1e3395adef65914817d3fdcf2ffbdddcd5a29` | `4342d90476dc65332b24d7d47202a2712351b3ae` (code revision before this documentation commit) |
| Rules Core | `b1def19cdd83c2014e705f59a1b5fd8b6c5e7cbc` | `c1f9e35874ac11a34c749ca0d47e1dd57b7e64c1` |
| Site | `aa15e85c5edf032275320b20442fe6c09501be5f` | unchanged |

Both development branches are `feature/functional-b-establishment-20261128`. Sheet [draft PR #86](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/pull/86) is for integration and validation only. Neither main nor deployment has been changed.

## Lifecycle, verification, and transactions

- New roots explicitly record `CreationCandidate=true`; migration defaults historical roots to false rather than silently reopening them. Roster Active/Archived, Origin authorization, historical establishment receipts, and current gameplay readiness are distinct.
- Conventional activation continues through the verified initial Origin command and existing CAS store. Existing authorized conventional Origins are not reissued. A detached initial command is usable in the encompassing establishment transaction.
- `GET/POST /api/characters/{id}/establishment` reads/commits historical establishment using exact request ID, aggregate/Origin/draft revisions, ruleset, fingerprint. A one-per-character receipt records the normalized request, revisions, deferred content and participant evidence. Exact retry returns the prior outcome; changed request conflicts; a different request after establishment cannot issue duplicate grants.
- `NativeCharacterEstablishmentPlanProvider` checks explicit creation eligibility, six base ability inputs, persisted class/level and mandatory class choices, native build projection requirements, committed Origin evidence or detached initial Origin command, and exact catalog fingerprint before and after evaluation. Missing movement and defense inputs are not interpreted as completed gameplay mechanics. Native item/spell categories with zero results are recorded as deferred publication; individual missing or mandatory choices are not blanket-waived.
- `IEstablishmentLifeExperienceVerifier` is the explicit mandatory C interface and receives current or planned initial Origin state. No implementation is registered yet. The verifier withholds a transaction plan without valid participant evidence. Existing C detached review currently requires an already committed Origin; adapt it to accept a verified planned revision as part of integrated establishment.
- `PostgresCharacterEstablishmentStore` locks the aggregate root, checks revisions and receipt, stages the Origin plus exact independently verified participant mutations under one database transaction, then records receipt and advances the aggregate revision. Each participant writer must check its own source revision under the transaction and never commit independently. Failure/exception rolls back; unrelated state is not replaced. Receipt is not a grant or projection.

## Biological and Construct initial Origin

`POST /api/characters/{id}/origin/establish-custom` uses the same request shape and a server-owned saved draft. It is an Origin-only operation, not whole-character establishment. A detached verification path is also available to the aggregate verifier. Both require owner/edit access, explicit creation eligibility, exact revisions and native authority. Existing Origin replay is idempotent; no browser-authored grant/profile is trusted.

### Biological

Core's verified-preview route applies actual native allocation enforcement. The Core candidate adds a request-aware authority-provider overload, optional signed creation evidence, and conditionally registers `SignedNativeOnlyBiologicalAuthorityProvider`. The Sheet candidate supplies a server-side issuer. The credential binds actor, character, exact saved proposal, character/draft revisions, fingerprint and short validity window (45 seconds), and is authenticated against the delegated Site actor. Configure the same independently generated base64 secret of at least 32 bytes at `OriginCreationAuthority:SharedKey` on the two servers (environment configuration `OriginCreationAuthority__SharedKey`). Never expose this key or credential to the browser, commit a key, or substitute fixture proof. No config was provisioned or deployed. This is a bounded verified snapshot with local CAS, not cross-service atomic revocation.

Only native donors are authorized by this provider. Existing-character manifested contributors require independent relationship authorization and exact source-profile revision checks through the host contract; ownership, parent inspection, or an asserted browser profile does not establish that relationship. These remain explicitly blocked. Optional character-specific choice authority is not inferred.

The saved profile and construction evidence retain complete exact native input/output, native occurrence/source IDs, inheritance/recombination, allocation and decision provenance. The real Red/Bronze test asserts fire + cone with both source candidate IDs.

### Construct

An explicit initial creation action commits the mechanically authorized saved assembly through the Origin transaction. Native cost, allowance, exact installed component identities, materials, connection data and effective characteristics are preserved in `ConstructionEvidenceJson`. It records installation authorization and `operatingState: "unverified"`; a native quote, rated generator output or saved installation is not proof of actual live power/fuel. No modification or fuel policy is invented.

`CharacterConstructOperatingService` and `IConstructOperatingStore` add revision-bound, preference-only operating transitions. The append-only event records exact installed preset, native transition, source evidence ID, reviewed character revision, Origin/operating revisions, ruleset/fingerprint and event ID. The store verifies installation identities and CAS under the root lock, then advances the root revision; exact replay is idempotent. Initial verified operating baseline (revision zero) is an internal server operation, not a public browser grant. Subsequent changes require one independent `IConstructOperatingSourceAuthority` and the native `INativeConstructHostOperatingAuthorityProvider`; both must bind evidence to exact current state. Native plan must verify before/after validity and no new shutdown consequences or interrupted continuous-power instances. The permanent Origin is unchanged. No production fuel/source provider is wired; D must supply authoritative actual source-event evidence, not inferred generator health. Native context-dependent power and modifications remain deferred.

## Persistence and shared-file integration

Migrations:
- `20261128221000_AddCharacterEstablishmentReceipts`: one-per-character receipt and participant evidence.
- `20261128224000_AddCustomOriginConstructionEvidence`: creation candidate marker (historical roots remain unclassified) and JSONB exact construction evidence.
- `20261128225000_AddConstructOperatingEvents`: append-only preference events with unique character/operating revision and event identity.

All are undeployed. Reconcile model snapshot, root, store and DI changes with A/C/D/E before integrating. Shared files include CharacterSheetDbContext, model snapshot, CharacterSheetRoot, CharacterAuthorizedOriginState, PostgresCharacterAuthorizedOriginStore, ICharacterAuthorizedOriginStore, initial activation and draft services, INativeRulesCoreGateway, DelegatedRulesCoreGateway, Web Program and endpoint registration, integration test project/workflows. Core shared files include RulesCoreApplication and NativeOriginVerifiedConstructionEndpoints.

Integration order: A consumes committed profile/evidence independently from historical receipts and evaluates current applicability; C supplies exact `IEstablishmentLifeExperienceVerifier` plan and `ICharacterEstablishmentParticipantWriter` (including initial planned Origin); D supplies verified operating source/host provider and any mandatory creation-time ledger participant in the root transaction; E consumes establishment GET/POST and Origin-only operation status without presenting them as current effective readiness. No integrated branches were merged here.

## Acceptance and validation

- Exact candidate CI introduced in `.github/workflows/functional-b-establishment.yml` checks out exact Core development candidate and assigned Site revision. Real Rules Core Host plus PostgreSQL Sheet; Site actor and source-authority test fixtures are controlled, not production Site deployment or production power authorization.
- [Exact acceptance 46198519540](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198519540) passed at `248ef784abdd53789350749caa92398ef1e66c47`, including actual Orc activation, Red/Bronze recombination and initial Medium reference Construct installation (163-point native cost), and fixture transaction rollback, replay, stale revisions and preservation checks. The Medium fixture uses the authored generic locomotion unit; no distinct wheel-specific configuration has been validated.
- [Full Validate 46198519523](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198519523), [native smoke 46198519552](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198519552), and [pinned current integration 46198519518](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198519518) passed at that revision.
- [Operating-transition extension / exact acceptance 46198816320](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198816320) tests a controlled independently verified operating baseline, real native preference plan, persisted drive-disabled transition, exact replay/conflicting replay, stale operating revision and unchanged permanent Origin. This run was still in progress at documentation preparation.
- [Isolated browser acceptance 46198519520](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46198519520) failed; earlier logs identified a disabled Constitution checkbox in the Biological guided editor. Do not assume the failure is pre-existing without baseline reproduction. No guided UI changes or live integrated acceptance were made here.
- Full integrated mandatory Life Experiences establishment, existing-character contributor authorization, production operating authority, wheel-specific configuration, and guided browser acceptance remain outstanding. A passing controlled fixture does not prove these production paths.
- Local checkout and .NET SDK were unavailable; validation used GitHub Actions. No direct main push, merge, or deployment.

