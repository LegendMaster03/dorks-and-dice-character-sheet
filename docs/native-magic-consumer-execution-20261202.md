# Native magic consumer execution — Workstream E

Baseline Sheet `99abc8ad581bfdc9b87ce47be43d96afb20666a1`, Core `cd9667c1fd1697b8b1249973bf2515ba2b9c0bc8`. No activation or deployment.

## Increment 1: source-scoped decision persistence

The existing verified batch now supports one typed spell acquisition, replacement or removal, with the existing root lock, CAS, integer/ordinary changes and receipt transaction. It stores source occurrence, canonical spell, class and opportunity, prior acquisition event, earned class level, optional grant source/occurrence and catalog fingerprint on the existing event receipt. No new table or independent learned-spell store. Active acquired provenance is reconstructed from immutable receipts; removals preserve consumed opportunities. Current selections remain in the existing Choice store. The generic API and store no longer permit arbitrary scoped learned-choice edits; historical provisional rows and unscoped manual KnownSpell rows are retained. A verified operation may attach a matching provisional row, not promote other records. Receipt history is a server-only persistence read, not an access decision. Full-list/open access must remain derived.

This is an internal trusted persistence contract, not an owner-facing acquisition authority. The store checks consistency and replay, not class rules or opportunity eligibility. The owning application must establish actor, source, exact saved revision, canonical content fingerprint, complete history, campaign policy and the actual earned opportunity, and compare the complete Core before/after plan before calling it. The existing read-only preview remains hypothetical. No public writer or UI enablement is added.

## Parallel dependencies inspected

A `9ff92d17736b23fce9b29b18b2a9a4bd9e1b5497`: detached acquisition and ordinary advancement, exact verified logical state; no production authority.
B `0fcff3702629f78d412e68741d9051db6d20ff43`: detached lifecycle; no HTTP execution, action/encounter authority or reservation store.
C `81e623e8cd5718d375ea06814e1b94665402b3b6`: detached effect plans, pre-mitigation damage not HP mutation; candidate spell definitions not promoted.
D `0ecc06110006d338f1afd490b369ca0003361e5f`: detached scope-wide lifecycle; no unified owning scope/time authority.

These are inspected branch heads, not a compatible integrated Core revision. Reconcile B's completion/delivery handoff with C/D and the requested atomic owning-scope transaction before enabling casting. No cross-character atomicity is claimed. Existing receipt IDs are limited to 160 characters, so the consumer must reject longer Core IDs or agree a common identity limit, not truncate them.

Validation: authored PostgreSQL integration coverage for independent sources, preservation of manual records, exact replacement, replay and consumed opportunity refusal, rollback and reload. Local checkout/build/browser unavailable in this environment; CI must establish executable validation. Exact integrated Core and browser acceptance pending.

## Increment 2: acquisition plan adapter and presentation

The A adapter compares the independently authorized response with actual owner ID and separate character ID, event, exact catalog and root revision, exact opportunity, complete before/after acquired records, consumed opportunities, event IDs and generic scoped decisions. It rejects a changed Open Spell Access or additional-grant snapshot. The independent authority remains responsible for verifying their actual policy and ownership; no client route supplies this context. Complete verified event IDs can now be read from the existing receipt store. The host must capture them and acquisition history at the same revision and recheck it before evaluating/committing.

The Spells workspace retains manual records and displays grouped saved source selections with each exact occurrence in the existing floating card. These are explicitly recorded decisions, not verified grants. There is no enabled acquisition/casting control. The Spells tab is not hidden if scoped decisions exist. This intentionally does not infer a spell level, method, source name or actual entitlement from a key.

The previous Core smoke workflow passed at 8de7df5a89c8769d485efa457bb2801c147b7850; this new increment requires fresh CI. The user's required exact compatible A–D Core/browser acceptance is not yet possible. Tests are authored against detached A wire fixtures, not live evidence.

## Increment 3: ordinary operation identity and advancement

A's separate actual owner and character identities are checked by a new verified operation adapter. Completed expenditure additionally binds the exact expected grant and acquisition event (where applicable). The legacy detached translator remains for the pinned baseline fixtures, not a live execution provider. The advancement adapter reads the complete Core prior/next projection, compares the saved state, preserves profile/history and translates Core's resolved values for either profile, including newly entitled slot tiers or a resolved no-change transition. It does not compute a delta, choose a policy or refill missing balances. It returns only an optional typed ordinary state change; the real level-up transaction must include the advancement event and actual level mutation. No separate advancement commit is exposed.

First increment validation: Validate Character Sheet, Real Native Core Contract Smoke and Pillar 2 Pinned Current Core and Sheet Integration succeeded at 8de7df5a89c8769d485efa457bb2801c147b7850. Those are not the integrated A–D acceptance run and not a result for this latest revision. Fixture tests added for both advancement profiles, unchanged balance, actual owner mismatch and stale/profile mismatch.

## Increment 4: verified casting lifecycle persistence

B's exact identity, context, claims and lifecycle state are represented as typed character-owned receipt payloads on the existing verified event table. A stable cast ID has one initiation receipt and one mutually exclusive terminal receipt, with deterministic bounded receipt IDs. The shared root CAS checks the exact persisted prior event, rejects stale or terminal transitions, and advances even for receipt-only initiation/interruption. Complete may combine the ordinary payment envelope, exact inventory material debits, already verified local health mutations and event receipts in the same transaction. Material depletion refuses containers with unverified child effects. No second casting state table, no replay of payment, and no standalone casting endpoint. The store is not an action/target authority; external action reservations and cross-character effects remain unavailable. Do not infer that the receipt proves those operations happened.

Integration test authors exercise initialization without payment, exact material failure rollback, combined payment/material/HP commit, receipt-only revision advance and reload. Last complete CI at d11c8ca1a669fdec4dc0d4ac7ecf70934811cb5b passed all five applicable workflows; latest revision must be validated separately.

Observed parallel integration conflicts: C and D both define NativeMagicTrigger in RulesCore.Mechanics (enum vs record); reconcile names before building a combined Core. B documents post-commit handoff to C, but a same-root authoritative cast must stage C/D plans before paying/committing or use a separately approved settlement model. This consumer does not enable the incompatible path.

## Increment 5: B transition adapter

The internal adapter consumes the concrete B wire shape, binds the exact saved character, revision, catalog and stable identity, refuses external encounter/target scopes, and separates preflight from persisted phases. Initiation is receipt-only (payment preview never applied), interruption retains settlement pending, and completion requires a separately independently verified same-root outcome matching the staged handoff. Exact material debits, ordinary payment, local HP/health transitions and terminal/child receipts are composed into one existing batch. No production provider supplies that outcome or action authority yet; the adapter is fixture-backed and not publicly exposed. The selected bounded local target convention is the canonical character GUID, not a general target resolver. Pending persistent effects require D's separately composed plan and remain unavailable.

## Increment 6: C local outcome adapter

The bounded C adapter consumes exact independently verified effect identity/source and target plus the health authority's prior state. It supports one resolved same-root healing or temporary HP outcome (and a verified negated delivery), composing the already resolved final health state, exact temporary grant provenance and deterministic child event identities with the B transaction. No rerolling or second application of the original health command; no damage-to-HP inference, revival, condition/modifier, multiple health-component sequencing, persistent effects or cross-root targets. Unsupported outcomes produce no batch. The provider must still verify the canonical effect selection and actual rolls and independently authorize the event; C's detached output is not proof. This is a fixture-backed adapter, not a production cast service.

The first casting persistence commit c4f46d506f23c8cb5cafe7702f2eb75c8b20b66b failed compilation (interpolated raw SQL literal); e4d9cb0315512958b20ae574cdb98ec2807ab5e7 corrected the query and added the B adapter. Fresh validation required for the current commit.

## Increment 7: D snapshot persistence

The previous revision d352144e43865eff0721726334d1c0226ef2bdd0 passed all five applicable CI workflows. D's independent scope revision, authoritative tick, stable occurrence/source identities, maintenance, capacity, suppression layers, pending payload references, tombstones and digest receipts now have typed same-character storage. One current snapshot row, cascade-deleted with its character, avoids copying the full scope to each event row. The existing root CAS and event receipt transaction owns initialization and replacement; the absent scope is not silently initialized. Every appended D receipt maps to a deterministic bounded root event identity. The scope revision advances by the count of staged D events, independently of the single root revision increment; prior receipts and occurrence provenance are retained. Snapshot storage is bounded to 4 MiB (no pruning or compaction). It accepts only a canonical character GUID scope and same-root actor/recipient ownership. Capacity and policy are Core/authority decisions, not evaluated by storage. D/C activation payload effects and active modifier projections are not implemented here; no lifecycle endpoint, autonomous clock, or automatic expiry is enabled. This increment tests exact scope CAS, reload, replay and tombstone persistence. Core A–D pins have not changed.

## Increment 8: D lifecycle adapter

A server-only translator binds the exact independently verified D command to the next snapshot, verifies D's semantic event digest (default serializer, expected scope revision excluded), rejects stale scope/identity/receipt mismatch and stages an ordered series of transitions against one root revision. It composes with the existing verified batch and preserves every child event identity. A result containing a deferred activation or external action consumption is refused; ordinary casting establishment is also refused until C's frozen persistent payload is durably associated with the occurrence. Generic lifecycle state is not a modifier projection and the adapter does not select source policies, advance the clock by itself or authorize a public request. Tests cover multiple staged transitions and rejection of changed evidence, activation and external action claims.
