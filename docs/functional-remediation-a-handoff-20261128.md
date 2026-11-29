# Functional remediation A — advancement and class integration

## Status

Partial implementation; not accepted for merge or deployment. Both development branches are published. Site is unchanged. No main branch was modified. Draft PRs were opened solely to run repository validation.

## Exact revisions

| Repository | Starting main | Implementation candidate |
| --- | --- | --- |
| Character Sheet | 145f2962eb1262e9e5a888c5dc02252431fa60cb | 78d903ed04e1f28c83b11b89f582d4ba6d3a9c4f (code/test tip immediately before this handoff) |
| Rules Core | ce5d59cf730cbcf4d53fd2442a858b91dc460f80 | 337b9b8b7765e78b5122277ca97622fbe9f0f762 |
| Site | aa15e85c5edf032275320b20442fe6c09501be5f | unchanged |

No intervening main changes at initial verification. Branch: fix/functional-remediation-a-advancement-20261128 in both modified repositories. Sheet PR #91; Core PR #224. The handoff commit is a documentation descendant of the Sheet candidate.

## Investigation

Reviewed the original and integrated functional acceptance reports, the integrated repository review, A/E handoffs, native API and class implementation. The evidence ZIP was not retrievable in this session. The integrated report explicitly lacks HTTP response bodies, native errors and server timing; the earlier level-five success involved a different fixture and did not establish exact runtime images. The historical integrated browser run 46201123904 timed out waiting for the Patron selector.

Confirmed source regression: the earlier Sheet implementation returned native option catalog entries; the integrated pass added a separate sequential native eligibility HTTP request for every candidate/replacement pair. Each delegated request incurs host authentication and appends downstream/local Server-Timing metrics to the same response. This increases latency and response header size substantially. The generic browser failure does not identify which HTTP/native failure occurred. Latency/header overflow is a plausible failure mechanism, not a confirmed historical HTTP root cause. The current-level configuration also unnecessarily called the next-level class eligibility endpoint. No live reproduction with request traces was possible from this session.

## Implemented

- Authenticated native batch eligibility endpoint, evaluating the same existing native candidate rules in process (bounded 100 unique candidate IDs per batch). Snapshot identity, response order, contract and candidate IDs validated. No client-side mechanical substitute.
- Character Sheet groups display candidates by the saved selection being replaced, preserving the prospective state and other selections. Empty slots share a batch. Selected options are independently reevaluated on apply. Existing single-candidate gateway remains available; the default in-process/test gateway forwards each item to the original native operation.
- Current-level configuration no longer calls next-level eligibility; it still uses current-level native projection, required choices and actual option eligibility. Existing level and hit-die history remain unchanged for configuration. Ordinary advancement remains subject to native level and hit-die requirements.
- Preview/apply failure responses preserve the gateway error message; client fallback includes HTTP status and actionable retry/reload instructions.
- Advancement plan exposes resulting native feature IDs and resource maximums (not a grant delta or a new gameplay execution system). No current resource balance mutation was added.
- Rogue Trapfinding is an authored inline native class feature, not missing game design. Extracted the existing ID, name and mechanics into a standalone indexed classFeature, with class and level derived from the existing progression. Preserved working evidence verbatim. Added exact divergence ledger and source-equality regression checks. Other inline grants were not migrated.

## Mechanical authority and application permissions

Removed the redundant next-level eligibility call from current-level configuration. Authentication, ownership, archived-state restrictions, native prerequisite checks, optimistic expected level and persistent validation remain. No signing, receipt, proof or authority-provider requirements were added. No general authority rewrite. Existing unrelated projection/establishment gates were not changed.

## Native progression reference

From published Warlock progression, levels 1–5: elective invocation budget 1/2/2/3/4; proficiency +2/+2/+2/+2/+3; Pact slots 1/2/2/2/2; slot level 1/1/2/2/3. Level 1 fixture choices Fiend, Chain and Eldritch Mind; Devil's Sight requires level 2. This is source inspection, not evidence of successful advancement.

## Validation

Local git transport/DNS, .NET CLI and interactive browser were unavailable. Used authenticated GitHub contents operations on the requested branches; intermediate per-file commits are not standalone candidates. Added focused current-level configuration regression, native batch parity/limits and real host/catalog tests.

Core initial candidate 2d86fa30bb6d66555cce47050f27085b793e1f9a: structure run 46205423080 passed; run 46205423065 passed Release build and complete C# suite including actual HTTP integration. Python suite (857 tests) failed two assertions and one missing-source-file error arising from extraction of the inline feature. Corrected the provenance comparison and recorded the exact source divergence rather than rewriting the working source. Revised Core structure run 46205832535 passed; full API run 46205832543 was in progress at handoff preparation.

Sheet exact-pin validation workflow .github/workflows/functional-remediation-a.yml builds actual Sheet/Core/Site with disposable PostgreSQL and uses python tests/browser/functional_a_advancement_acceptance.py. It exercises fresh Orc activation, ability scores, first-level hit-die input, actual guided configuration, visible prerequisites and choice preservation, then levels 2–5 through authenticated browser-session Sheet API calls and reloads. It captures initial preview HTTP status/body/timing and screenshots. This is not yet executed acceptance evidence; no successful browser run has been observed. The earlier Sheet candidate 7634576e88849bb852aec659911738b04eee3228 had CI in progress (exact-pin workflow run 46205714002); superseded by the corrected Core pin and choice-state field.

Relevant commands:
- Core: dotnet test RulesCore.slnx -c Release; python -m unittest discover -s tests
- Sheet: dotnet test tests/CharacterSheet.IntegrationTests/CharacterSheet.IntegrationTests.csproj -c Release --filter FullyQualifiedName~CharacterAdvancementWorkflowTests
- Isolated browser: python tests/browser/functional_a_advancement_acceptance.py (requires the workflow's exact checkout, service setup, TLS certificate and fixture database).

## Remaining acceptance and integration

- Historical live root cause not conclusively established; run exact candidate and capture HTTP/native diagnostics. No live deployment requested or performed.
- First-level configuration, ordinary Advance Character UI, level 1–5 persistence, resource balances, readiness and other existing paths need verified browser results. The script drives the initial UI, but subsequent level-up requests are through the authenticated API, not every UI control.
- Proposed grant/capacity presentation shows totals and IDs, not a human-readable grant delta. Workstream C owns runtime feature execution and resource operations.
- Current native effective projection withholds ability-dependent values/HP when level-four ASI allocation is unresolved. This branch does not implement ASI selection, and can not claim correct level-four/five max HP. Native proficiency and capacity progression still require runtime verification. No new class/spell/equipment content.
- Guided readiness already separates incomplete/invalid/unavailable/resolved; exact browser state and distinction between missing content and request failure remain unverified.
- Shared Sheet files: INativeRulesCoreGateway, DelegatedRulesCoreGateway, NativeCharacterOptionSelections, Program.cs. Coordinate with B/C; retain existing projection and persistence interfaces. No Origin/Life Experience or gameplay execution edits.
- Integrate the companion Core batch endpoint before or together with the Sheet HTTP consumer. No Site changes anticipated; exact pin tests must establish delegation routing. Catalog fingerprint changes due to Trapfinding extraction.
- Do not merge solely on infrastructure or partial CI. Complete real native/browser evidence and remaining functional requirements before acceptance.
