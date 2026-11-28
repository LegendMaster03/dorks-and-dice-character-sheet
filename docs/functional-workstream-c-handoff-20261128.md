# Workstream C — Life Experiences handoff (2026-11-28)

## Status

Partial implementation; **not ready for merge or deployment**. Guided proposal editing and native preview consumption are implemented. Independent production authority providers, verified grant persistence and integrated acceptance are not complete. No content or duplicate policies were invented.

## Revisions

- Sheet starting SHA: `afe1e3395adef65914817d3fdcf2ffbdddcd5a29`.
- Sheet branch: `feature/functional-c-life-experiences-20261128`.
- Implementation commits: `e2028f7d787ae142f8a978fc2799ce3244014582`, `5cc19e2ab7bcf22908f970f5e70a26e0f777e60d`, `3fc20d926d1f11a2157994c445ffaa233b984b26`; the commit containing this handoff also fixes the initial frontend syntax failure.
- Core pinned SHA: `b1def19cdd83c2014e705f59a1b5fd8b6c5e7cbc`, unchanged.
- Site pinned SHA: `aa15e85c5edf032275320b20442fe6c09501be5f`, unchanged.
- Draft PR [#87](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/pull/87) opened solely for isolated CI. Do not merge.

## Implementation

- Existing native preview bridge remains the only browser-accessible Life Experiences evaluation. The combined workspace is mounted in the guided Life Experiences section and ordinary edit mode. Upbringing and Background share a source picker, native cultural parent discovery, descriptions, choice review, recursive benefits, exact native offered Skill/Competency/tool/language paths, candidate provenance, and equipment intentions. Projected explicit child relationships provide optional training hierarchy; when unavailable, the UI uses exact native offered choices without claiming hierarchy. Dependent nested selections and item intentions are removed; unrelated choices are retained. Previously saved inactive choices remain subject to explicit review.
- Character-owned draft GET/PUT: `/api/characters/{characterId}/life-experiences/draft`. The server resolves Site owner authorization and archive state, validates native source identity/selectability at the exact fingerprint, and persists draft choices under the aggregate root lock and expected mutation revision. Upbringing and Background remain canonical foundational selections. JSONB `LifeExperienceDraftJson` stores ruleset, fingerprint and source-path choices, not grants. The PostgreSQL trigger owns mutation revision increment. Legacy source writes use the same root lock; legacy edits may leave stale draft choices requiring review.
- The pinned package has no ordinary-item authority: PUT rejects any submitted startingItemIds with HTTP 422, including invented inventory identities. Preview lists item names, quantities, choices and restrictions and never awards currency or inventory. This deliberate limitation must be replaced with independently verified item selection when the native catalog is published.
- Server-only `INativeRulesCoreGateway` methods now reach `/origins/life-experiences/verified-plan`, `/origins/life-experiences/scoped-check/resolve` and `/characters/training/resolve` using existing Site delegation. Structured HTTP 422 is preserved and marked rejected; it is never a successful plan. No public proxy for these routes was added.
- `CharacterLifeExperienceNativePlans` loads the saved source/choice proposal, existing authorized Origin and exact root revision; validates the response identity, status, uncommitted flag and operation-specific result; rereads state after native evaluation. It returns detached data only. It does not verify the host's evidence itself, create a receipt, apply a grant or initiate a transaction.

## Integration boundaries

| Workstream | Interface and responsibility |
|---|---|
| A | `CharacterLifeExperienceNativePlans.ResolveTrainingAsync(characterId, expectedCharacterRevision)`. Only a Ready detached result is eligible for composition. Use the native composed primary training and source-only Life Experiences evidence without readding those grants. Do not treat candidate preview or this result as effective mechanics readiness. |
| B | `VerifyPlanAsync(characterId, expectedCharacterRevision)` supplies a detached verified plan once the native provider exists and requirements are complete. B must revalidate both revision tokens under the shared root lock, bind grants and ordinary inventory materialization to one idempotent establishment receipt, enforce post-establishment editing policy, and handle planned Origin revision before an Origin exists. This implementation currently requires an already committed Origin; it is NOT an initial-establishment transaction. |
| D | `ResolveScopedCheckAsync(characterId, expectedCharacterRevision, checkEventId)`. D must supply an independently recorded event and ordinary total/proficiency contribution through the native provider, then verify consumption/freshness in its gameplay operation. Never write check-local effects as permanent ranks. |
| E | `renderLifeExperiences(mode?)` handler and specialized `createExperienceWorkflow`. E owns outer navigation/readiness; do not mark the character established from saved identities or a resolved preview. Explicit reload after external mutation is currently required; stale saves conflict rather than silently overwrite. |

## Remaining blockers

1. Core's production DI does not register `INativeLifeExperienceHostAuthorityProvider`, `INativeCharacterHostTrainingAuthorityProvider` or `INativeScopedSkillCheckHostAuthorityProvider`. These providers must independently reload actual Sheet state and actor entitlement, verify exact persisted occurrence IDs, choices and contexts, and independently verify inventory items and check events. Site delegation proves caller identity but not those assertions. Core and Sheet run separately; a shared authenticated authority transport or an agreed in-process authority integration is still required. This is an implementation gap, not a missing authored rule. No provider was faked, and a missing provider returns 422.
2. B must implement the atomic establishment/receipt and verified grant persistence; A must consume the approved training composer; D must implement verified event evidence. Stable earned occurrence identities, all-source overlap alternatives, applied grants and advancement receipt/replay remain incomplete. The native training contract already exists; whole-character implementation is blocked by authority/transaction integration, not by lack of a native composer.
3. Street-Raised requires independent formative community language context. Sage ordinary items: ink bottle, quill, small knife, scholarly correspondence, common clothes; 10 gp. Criminal ordinary items: crowbar, dark common clothes with hood, pouch; 15 gp. These are authored intentions, not native inventory identities. All-or-nothing verification must withhold even otherwise legitimate earned grants. Sage is the approved 2014-derived source (Arcana, History, one language, Researcher), not 2024 Magic Initiate. Criminal grants Deception/Stealth, Thieves' Tools and one gaming-set qualification, not the 2024 version. No synthetic item, spell or feat substitutions. Other source-specific ordinary item, learned spell and unpublished feat references remain unresolved when encountered.
4. Scoped cultural check execution requires authentic task evidence (e.g. Stonecunning/Artificer's Lore qualified History activity, Wood Elf/Drow qualified Survival activity). Location alone is insufficient. Contextual check execution is not implemented in the production workflow.
5. Source/title discovery does not provide full Skill/Competency hierarchy metadata independently of character presentation. UI falls back to exact native eligible IDs when hierarchy is absent. Full source-change and advancement browser acceptance is still required.

## Changes to shared files

`CharacterSheetRoot.cs`, `CharacterSheetDbContext.cs`, `CharacterSheetDbContextModelSnapshot.cs`, `PostgresCharacterBuildStore.cs`, `INativeRulesCoreGateway.cs`, `DelegatedRulesCoreGateway.cs`, `Program.cs`, client `app.ts`, `ui/sheet.ts`, `ui/sheet-contracts.ts`, `package.json`. New migration `20261128170600_AddLifeExperienceDraft`. Reconcile the aggregate model snapshot and migration ordering after integrating A/B/D; do not replace their concurrent changes. Feature-specific implementation lives in `features/life-experiences`, `CharacterLifeExperienceDraftService`, `CharacterLifeExperienceNativePlans`, draft store and endpoint.

## Validation

Existing tests exercise native preview replay, cultural parents, nested choices, duplicate review, rank/proficiency distinction and no earned projection. Added four tests for draft envelope integrity/stale fingerprint, exact CAS wire request/conflict, clearing a source, and nested item dependency invalidation. These are frontend model/transport tests, not proof of production grant authority.

Initial PR CI for SHA `3fc20d926d1f11a2157994c445ffaa233b984b26`: [Validate Character Sheet](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195924101) failed frontend TypeScript parsing (missing closing parenthesis in model.ts); fixed in the handoff commit. [Real Native Core contract smoke](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46195924137) passed at that prior SHA. The other integration workflows use historical Core pins and are not an exact acceptance of the requested Core baseline. Local checkout is blocked by DNS in the execution environment and .NET SDK is absent. Do not infer a passing build from a successful commit or the prior smoke run.

Required final acceptance (not completed): Street-Raised/Sage and Street-Raised/Criminal actual native runs; cultural parent chain; recursive choices; duplicate skill and tool replacement; competency grant/source attribution; qualifying/nonqualifying scoped checks; source changes and unrelated preservation; missing and unauthorized item definitions; concurrent stale revision and grant replay; reload and advancement. Verify expected blocked grant status until item/context authority exists. Run full frontend, unit, PostgreSQL and pinned three-service integration tests after authority and establishment implementation.

## Integration instructions

Integrate via a dedicated shared branch, retaining the existing root mutation lock, not separate grant transactions. Review the new JSONB migration against B's snapshot. Use the published exact code revision, not main. Complete independent authority provider design with A/B/D before enabling any verified acquisition or gameplay path. Run `npm run build` in Client, and `dotnet test dorks-and-dice-character-sheet.slnx --configuration Release -p:BuildClient=false` against disposable PostgreSQL. Re-pin cross-repo acceptance to the requested Core/Site revisions or explicit integration candidates. Do not merge or deploy based on this partial handoff.
