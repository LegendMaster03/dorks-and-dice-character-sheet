# Integrated functional remediation review — 2026-11-28

**Disposition: Integrated automated and selected browser workflows pass; NOT READY for unrestricted human playtesting or merge approval.** Section 8 records the latest implementation and exact-candidate validation. Earlier sections retain historical integration evidence. The three workstreams were reported done externally but each repository handoff explicitly identifies unfinished implementation.

## 1. Exact starting and workstream revisions

| Repository | Main at verification |
| --- | --- |
| Character Sheet | 145f2962eb1262e9e5a888c5dc02252431fa60cb |
| Rules Core | ce5d59cf730cbcf4d53fd2442a858b91dc460f80 |
| Site | aa15e85c5edf032275320b20442fe6c09501be5f |

| Workstream | Character Sheet tip | Rules Core tip |
| --- | --- | --- |
| A | 570008469c34917f372e4d1bf716c757c5362d5d | 337b9b8b7765e78b5122277ca97622fbe9f0f762 |
| B | 7a8d3faade3034c029516f9e7da2cb3d03578b2d | 959aeab459510bdec1dec9cd71b90a0061ba00fb |
| C | 5361c8e506c1aaf41cb415bf5bcc6bc0050a4e79 | No branch |

All five branches descend from their respective unchanged main baselines. Site has no applicable workstream changes.

## 2. Source integration and validation revisions

Branch in both modified repositories: `fix/functional-remediation-integrated-20261128`.

- Core source: fa75b3784abc2755b1cc79940aa40c13e57e2b6e (internal integration PR #226).
- Sheet source: 45338d09e1eb905bbcc47e8eb28f220bd6cfc8da (internal integration PRs #92 and #93).
- Sheet exact-pin validation: 6650e22b180ca66f68d2efc9cc7258aebdbe83b8 (this report is a documentation-only descendant).
- Site unchanged.

Created integration branches from A tips and merged B and C into those branches, not main. Sheet workstreams changed 31 distinct files with no overlaps. Core workstreams changed 15 distinct files; the API reference and NativeMechanicsApiTests.cs had non-overlapping additions. Checked both added test methods and documentation sections in the combined result. No source conflict occurred. No new database migrations are present. No main modifications or deployment.

## 3. Scope of review and actual changes

Read original and integrated acceptance reports from the Library, the earlier integrated review, the three branch handoffs, relevant API/design excerpts and source patches. The referenced evidence ZIP was not retrievable. This is not an exhaustive line-by-line code audit.

A: Batch candidate eligibility reuses native evaluation, validates bounded unique IDs and response identity, avoids unnecessary next-level eligibility on current-level configuration, displays native resulting feature IDs/capacities, improves errors, and promotes the authored inline Rogue Trapfinding. B: independent custom Origin application from saved draft with ordinary access/CAS, native-only Biological evaluation without a signing provider, persistence of intrinsic coverage, saved-source Life Experiences training. C: client resource range validation and same-browser Harvesting retry journal using the existing transaction ID and atomic server receipt.

No additional mechanical certification architecture was introduced. B preserves native validation, source occurrence and fingerprint checks while permitting ordinary authenticated service inputs for the new paths. C uses ordinary transaction integrity. A removes unrelated next-level eligibility from current-level configuration. Existing account/character access, archive restrictions, optimistic revisions, transaction/duplicate safeguards and input validation remain in the reviewed paths; end-to-end ownership/campaign tests are still required. Legacy signed whole-character, scoped-check and innate runtime paths remain. No general security regression review has been completed.

Integration-specific correction: both `.github/workflows/functional-remediation-a.yml` and `.github/workflows/functional-completion-integrated.yml` previously pinned non-integrated Core revisions. Updated both to the exact combined Core SHA. Changed A workflow branch condition to the integration branch. Kept historical guided-browser scenario alongside the dedicated A advancement scenario; neither is a substitute for the full matrix.

## 4. Observed automated evidence (not integrated candidate passes)

| Exact isolated revision | Workflow | Result |
| --- | --- | --- |
| Core A 337b9b8b7765e78b5122277ca97622fbe9f0f762 | Structure 46205832535; API 46205832543 | Success |
| Core B 959aeab459510bdec1dec9cd71b90a0061ba00fb | Structure 46205741189; API 46205741163 | Success |
| Sheet A 78d903ed04e1f28c83b11b89f582d4ba6d3a9c4f | Exact A browser 46205856736 | Success |
| Sheet A same | Validate 46205856888 | Cancelled |
| Sheet A same | Integrated older-pin 46205856842 | Projection and establishment passed; browser failed |
| Sheet C 534e3444b7341668055b3f48b3af29fa8637b565 | Validate 46205292846; native smoke 46205292819 | Success |
| Sheet C same | Integrated older-pin 46205292889 | Projection and establishment passed; browser failed |
| Sheet B 253dcc0795b3f5637663486b6e2ef85c6dd36820 | Exact commit workflow lookup | No PR-triggered runs returned; earlier intermediate CI pass is not exact-candidate evidence |

The A older-pin failure log directly confirms a 45-second wait for the Warlock Patron selector. A dedicated exact-pin browser success is encouraging: initial guided UI and subsequent authenticated API progression were exercised by that workflow, not all level-up UI controls or ASI/HP. The historical live root cause is not conclusively established.

Commands configured in CI: Core `dotnet test RulesCore.slnx -c Release` and `python -m unittest discover -s tests`; Sheet client `npm run build`, Sheet solution `dotnet test dorks-and-dice-character-sheet.slnx --configuration Release --no-restore -p:BuildClient=false`; exact native projection probe and PostgreSQL establishment tests in functional-completion-integrated.yml; browser scripts `python tests/browser/functional_e_guided_acceptance.py` and `python tests/browser/functional_a_advancement_acceptance.py` in the isolated three-service harness. These commands were not executed locally: GitHub DNS/network checkout failed and .NET/Docker are unavailable in this environment. No interactive browser or isolated live service session available. Exact integrated CI has not yet passed or been observed. No obsolete certification tests were removed in this integration checkpoint.

## 5. Acceptance and finding dispositions

| Finding | Current assessment (source integration, not live acceptance) |
| --- | --- |
| F-01 | Partial. Custom Apply Origin and CAS path implemented; Red/Bronze and Medium wheeled Construct persistence, historical projection and real browser acceptance outstanding. |
| F-02 | Partial. Conventional primary stats were verified at baseline, but ordinary ability/save/initiative/skill controls, independent training composition, passive/conditional effects and defense values remain incomplete. Source inspection of Sheet ability/save UI confirms no executable roll handler. |
| F-03 | Partial. Independent source-local training available; cross-source duplicate handling and effective ranks, scoped checks, equipment qualifications, language/passive entitlements and consumption not complete. |
| F-04 | Content/contract limited. Do not fabricate starting inventory or block manual inventory. |
| F-05 | Catalog publication limited, prior empty-state UI passed; current catalog and runtime verification pending. |
| F-06 | Improved in A; dedicated exact-A browser passed, combined positive completion and level 4–5 effective ASI/HP remain unverified. |
| F-07 | Source-specific entitlement presentation works at baseline; independent usage/progression/recovery not implemented. Executable spell definitions separate. |
| F-08 | Baseline quantity/award success retained; C introduces stable retry ID, same-browser retention and explicit new attempt. Real ambiguous-response/DB replay, distinct operations and Manufacturing output still unverified. |
| F-09 | Passed in previous live acceptance; retained, not retested on integrated candidate. |

## 6. Remaining implementation requirements and scope

- Fresh Orc Warlock: verify level-one configuration and all level-up UI controls; implement existing authored ASI allocation and correct level 4–5 HP; verify resource capacity/remaining balance through reload.
- Red/Bronze: exercise exact recombined Fire Breath Weapon using Bronze cone, apply persisted native Origin and verify effective coverage/provenance after reload. Existing saved custom profile compatibility is incomplete.
- Medium wheeled Construct: apply and reload installed assembly; consume independently supported installation characteristics. Do not invent contextual power/fuel rules or report rated movement as effective operating speed.
- Infernal Tiefling Rogue: complete current Origin and Life Experiences; initialize and use independent innate resources from source entitlements, including future unlock and supported recovery. Do not require certified gameplay events.
- Native effective training composition and ordinary roll controls for resolved ability, initiative, ability saves, Fortitude/Reflex/Will, skills and competencies. Consume existing native roll selection and condition logic; verify Take 10/20 applicability rather than inventing a roll rule. Simplify scoped-check authority to authorized supplied task/state.
- Supported feature actions, independent passive/conditional effects and recovery must work without unrelated content or establishment receipts. Preserve published rule limitations.
- Verify existing-character migration compatibility (no new migration in workstreams), permissions, inventory, currency, notes, saved drafts, current HP, condition and resource balance.
- Preserve successful Harvesting/Manufacturing calculation and real duplicate transaction protection. Browser journal is not canonical state, and distinct IDs from separate tabs/devices are not server-deduplicated. Test interrupted response, replay and legitimate new operations; do not overclaim exactly-once behavior.

Unpublished ordinary equipment and learned spell definitions, executable starting item grants, incomplete language references, undefined contextual Construct operation, unimplemented spell effects, undecided multiclass/stacking, combat action economy and new classes/content are excluded. These do not justify leaving independent mechanics unusable.

## 7. Deployment and recommendation

Deploy Core before Sheet if later approved, because Sheet calls the new batch eligibility and source-local Life Experiences contracts. Site requires no change; re-evaluate catalog fingerprint and normal configuration at deployment. No new schema migration or production authority secret required by the changes reviewed. No authorization to merge main or deploy.

Not ready. The three workstreams leave known implementation defects; full automated and actual browser acceptance against the combined candidate are outstanding. Existing live baseline can support facilitated Origin draft exercises, manual inventory, observed conventional HP/resource operations and Harvesting/manual Manufacturing, not independent full-lifecycle playtesting. Do not initiate a new architecture or ruleset development cycle to finish these defects. Draft PRs should remain validation/review only until the remaining supported mechanics and acceptance scenarios succeed.


## 8. Follow-on implementation and exact-candidate validation

This section supersedes earlier candidate-validation statements and advances the integration checkpoint. Exact tested source candidates:

- Character Sheet: `359e37694d4ad4462216cea9da5533fdd0424219`
- Rules Core: `908093a00b22f1a988664f7dc1d456d21063d7d8`
- Site: `aa15e85c5edf032275320b20442fe6c09501be5f`
- Draft PRs: [Sheet #94](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/pull/94), [Core #227](https://github.com/LegendMaster03/dorks-and-dice-rules-core/pull/227).

Implemented ordinary checks for numeric projected ability modifiers, saving throws, initiative and resolved non-family training entries. Reuse the existing d20 helper for normal/advantage/disadvantage and delegate automatic condition modes to native Core. Manual declared roll mode is explicitly identified; unresolved automatic condition context reports an error. The browser exercised ordinary ability, save and initiative rolls, explicit roll modes and persisted Poisoned condition without a whole-character receipt. Training totals still need complete composition; a generic check UI does not establish their correctness.

Implemented the authored Warlock ability increase as native occurrence-specific allocation. The native projector determines eligible distributions, enforces the authored cap and recalculates effective scores and HP. Sheet stores ordinary allocation choices using existing rule-input persistence; no new certification. Core tests cover allocation, invalid over-cap choice and stale unearned level; the exact advancement browser exercised persistent level-four Constitution increase and verified effective maximum HP through level five. This does not certify every feature or level-up interaction.

Connected existing direct native innate ledger initialization, spend, short/long rest and single-class advancement through the current authenticated Character Sheet service and transactionally revision-checked PostgreSQL store. Added a native source-matched transition preview and authenticated host regression for recovery and stale revision rejection. Sheet exposes owner-authorized usage controls and saved free-cast balances separately from actual casting. Advancement is explicit synchronization, not an implicit rest. The current direct-source evaluator remains bounded to the matching committed direct Origin and catalog fingerprint; mixed/historical Origins, changed capacity policies and unresolved source/course migration are not generalized. Independent actual Infernal Tiefling Rogue expenditure, recovery, advancement and reload were not exercised by the passing browser scenarios. No new migration.

Fixed obsolete Guided Review browser expectation (not-recorded rather than unavailable) and narrowed Construct component locator to the catalog browser after insertion so installed component headings do not collide. Retained meaningful draft persistence checks. No other test was skipped to achieve a pass.

### Exact candidate CI results

| Workflow | Run | Result |
| --- | --- | --- |
| Core structure | [46209460795](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46209460795) | Passed |
| Core API and mechanics | [46209460806](https://github.com/LegendMaster03/dorks-and-dice-rules-core/actions/runs/46209460806) | Passed |
| Sheet complete validation | [46209488139](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46209488139) | Passed |
| Exact advancement | [46209488063](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46209488063) | Passed |
| Integrated projection, establishment, browser | [46209488250](https://github.com/LegendMaster03/dorks-and-dice-character-sheet/actions/runs/46209488250) | All three jobs passed |

The commands and isolated dependencies are as described above; the two integrated workflows now explicitly pin Core 908093a0. The exact integrated browser includes the original Warlock configuration regression, resolved ordinary checks and condition mode, fresh Biological draft and Construct category persistence. It is not equivalent to full four-character acceptance.

### Updated finding dispositions

F-01 remains partial: independent custom activation is implemented, but exact Red/Bronze and wheeled Construct application plus effective installed projection are not yet demonstrated. F-02 improved: ordinary rolls and ASI/HP are demonstrated; training composition, defense, and additional supported passive and scoped effects remain incomplete. F-03 remains partial: independently resolved source benefits are preserved but full effective ranks, cross-source replacement, language/equipment and scoped application are not established. F-04/F-05 remain bounded by unpublished item and spell content. F-06: original Warlock advancement/configuration regression and level-four ASI are corrected in exact browser tests; remaining broader class feature/resource acceptance is not inferred. F-07 improved: actual native ledger controls and transition contracts are connected and CI passes; representative live browser usage remains unverified. F-08: stable retry journal and server transaction integrity retained; interrupted-response and Manufacturing output end-to-end coverage outstanding. F-09: fresh Biological draft browser passed.

No blanket Take 10/20 rule was fabricated; the existing native resolver's roll modes do not establish broad applicability. Further integration of authored applicable checks, supported feature actions, defenses, Life Experiences and full custom Origin projection remains required. Do not treat these as all being missing ruleset content. Existing-character representative compatibility and the four-fixture acceptance matrix are incomplete.

**Recommendation: NOT READY for unrestricted human playtesting or merge approval.** Automated and selected exact-pin browser workflows now pass. The full acceptance criteria have not been fulfilled. Deployment ordering, if later approved, is Core before Sheet, with Site unchanged. Both main branches and deployments remain untouched. The documentation commit following the tested code candidate does not change application code.
