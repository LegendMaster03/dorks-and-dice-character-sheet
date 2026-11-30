# Inventory workspace — implementation boundary

Approved interaction design: default compact possession list with carrying and currency summary, filters, grouped container contents, item disclosures, and separate acquisition and currency management. This candidate is the first presentation and persisted-state slice, not an end-to-end equipment implementation.

## Established behavior

- Reuse Character-owned inventory occurrence IDs, quantities, carried/equipped/attuned state and container relations. Existing catalog search, custom item creation, deletion and denomination-agnostic currency APIs remain the mutation boundary.
- The compact rows display weight per unit only when a projected item fact supplies it. The total carried weight and load are displayed only from a Core-backed projection. Unavailable values are not zero and are not an unencumbered determination.
- An Equipment filter uses explicit projected equipment/armor facts and already-equipped occurrences. Unknown items remain accessible in All and retain manual state controls. Attunement lists known requirements or recorded attunement; it does not enforce capacity or establish eligibility.
- Container grouping uses the persisted relationship, not a name or a guessed capacity. The UI excludes self and descendants from parent choices. Domain validation is authoritative. This does not establish container capacity, weight reduction, or inherited carriage behavior.
- Currency balances remain separate by denomination. No conversion rate or default denomination is assumed.
- Native popovers provide top-layer rendering and outside-click/Escape dismissal. Search, selected filter, collapsed groups and an open item/currency card survive routine re-rendering for the same character.

## Required Rules Core work

The active first-party qualification catalog is a taxonomy of equipment types and groups, not an inventory item catalog. Structured SRD 5.1 and 5.2.1 items preserve source statistics, but are not automatically native items or executable mechanics. See Rules Core docs/rewrite/equipment-qualification-contract.md and docs/rewrite/srd-structured-item-promotion.md.

The next mechanical slice needs:
1. An approved native item-definition mapping (base types, concrete item identity, weight/units, equipment and attunement requirements; no template or display-name inference). Reconcile actual armor/shield values and Dex limits with the approved native defense model rather than blindly importing either SRD edition's AC formula.
2. A Core projection input with distinct owned occurrences and their quantities, equipped/carried/attuned flags and container IDs. The Sheet owns persistence; it supplies recorded facts, never computes a second armor or encumbrance system.
3. Core-owned equipment qualification, defensive contribution resolution, and carrying/load evaluation, with explicit unresolved outcomes for unknown items, unsupported effects, conflicting slots and container/load edge cases. Source attribution must identify the actual item occurrence.
4. A Sheet bridge that consumes the returned mechanics, refreshes them after all relevant mutations and exposes actual contributions in item/defense detail. No inference from names or collapsing duplicate instances to a concept set.
5. Reconcile saved manual defense component inputs against the new automatic sources; do not silently add a saved total twice or erase GM adjustments. Remove the main-page Defense Contributions control only once ordinary equipped defenses are proven; retain explicit manual adjudication in character configuration if needed.

Acceptance must exercise equipped vs carried vs stored, equip/unequip, duplicate instances, quantity changes, containers, unknown/custom items, reload/persistence, all four AC profiles and any condition interactions, read-only permissions, and manual-source reconciliation. Do not declare the inventory or the character sheet ready for human playtesting on UI validation alone.
