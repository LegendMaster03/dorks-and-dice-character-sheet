import { createButton, createElement, createInlineState } from "../../ui/components.js";
import { bindFloatingCard, prepareFloatingCard } from "../../ui/floating-card.js";
import type { NativeMagicOpportunityResponse } from "../../character-state-api.js";
import type { KnownSpellCharacterHandlers } from "../../ui/sheet-contracts.js";
import { renderVerifiedLocalCasting } from "./verified-local-casting.js";

const methods = ["Component", "Vocal", "Inscribed", "Material", "Ritual"];
const name = (id: string): string => id.replace(/^(spell|class)\./, "").replace(/[-.]/g, " ")
    .replace(/\b[a-z]/g, ch => ch.toUpperCase());

/** Search only the opportunity candidates supplied by the verified Core-backed response. */
export function filterAcquisitionCandidates(candidates: NativeMagicOpportunityResponse["candidates"], query: string):
    NativeMagicOpportunityResponse["candidates"] {
    const terms = query.trim().toLowerCase().split(/\s+/).filter(Boolean);
    return candidates.filter(spell => {
        const searchable = [name(spell.spellId), spell.spellId, spell.level === 0 ? "cantrip" : "level " + spell.level]
            .join(" ").toLowerCase();
        return terms.every(term => searchable.includes(term));
    });
}

/** Open on explicit user request; no per-render native authority traffic. */
export function renderVerifiedMagicAccess(handlers: KnownSpellCharacterHandlers, editable: boolean): HTMLElement | null {
    if (!handlers.loadVerifiedAccess) return null;
    const wrapper = createElement("div", "dd-spell-toolbar");
    const trigger = createButton("Verified spell access", "dd-button dd-button--secondary", () => void load());
    const card = createElement("section", "dd-spell-detail");
    prepareFloatingCard(card, "Verified class spell access");
    bindFloatingCard(trigger, card);
    card.setAttribute("data-verified-magic-access", "true");
    let loading = false;
    async function load(): Promise<void> {
        if (loading) return;
        loading = true;
        card.replaceChildren(createElement("h4", "dd-spell-detail__title", "Verified class spell access"),
            createInlineState("Checking current source grants and earned opportunities…", "loading"));
        try {
            const result = await handlers.loadVerifiedAccess!();
            if (!card.isConnected) return;
            card.replaceChildren(createElement("h4", "dd-spell-detail__title", "Verified class spell access"));
            if (result.status !== "resolved" || !Number.isSafeInteger(result.revision)) {
                card.append(createElement("p", "dd-routine-meta", "Verified class access is unavailable. Saved selections are not casting permission."));
                return;
            }
            const revision = result.revision!;
            card.append(createElement("p", "dd-routine-meta",
                "Current source entitlements. Casting procedures and effect execution require separate authority."));
            for (const grant of result.entitlements ?? []) {
                const row = createElement("div", "dd-definition-row");
                row.append(createElement("strong", undefined, name(grant.spellId)),
                    createElement("span", "dd-routine-meta", [
                        name(grant.sourceId), grant.occurrenceId, grant.level === 0 ? "Cantrip" : "Level " + grant.level,
                        grant.castingAbility, grant.compatibleMethods.map(i => methods[i] ?? "Unresolved").join(" / "),
                        [grant.verbal ? "V" : "", grant.somatic ? "S" : "", grant.material ? "M" : ""].filter(Boolean).join(", "),
                        grant.paymentRoute
                    ].filter(Boolean).join(" · ")));
                card.append(row);
            }
            if (editable) {
                const casting = renderVerifiedLocalCasting(result, handlers, () => void load());
                if (casting) card.append(casting);
            }
            card.append(createElement("h4", "dd-spell-detail__title", "Earned acquisition opportunities"));
            if (!result.opportunities?.length) card.append(createElement("p", "dd-routine-meta", "No authorized unconsumed opportunities."));
            for (const opportunity of result.opportunities ?? []) {
                const row = createElement("div", "dd-definition-row");
                row.append(createElement("strong", undefined, [ "Acquire", "Replace", "Remove" ][opportunity.operation] +
                    " · " + name(opportunity.classId) + " · level " + opportunity.classLevel),
                    createElement("p", "dd-routine-meta", (opportunity.category === 0 ? "Cantrip" : "Leveled spell") +
                        " · maximum access " + opportunity.maximumAccessLevel + " · " + opportunity.occurrenceId));
                if (!editable || !handlers.acquireVerified) { card.append(row); continue; }
                const prior = createElement("select", "dd-sheet-screen__input");
                prior.setAttribute("aria-label", "Previously acquired spell");
                const candidate = createElement("select", "dd-sheet-screen__input");
                candidate.setAttribute("aria-label", "Spell to acquire");
                const option = (value: string, label: string): HTMLOptionElement => {
                    const entry = createElement("option", undefined, label); entry.value = value; return entry;
                };
                if (opportunity.operation !== 0) {
                    prior.append(option("", "Select acquired spell"));
                    for (const grant of opportunity.priorSelections)
                        if (grant.acquisitionEventId) prior.append(option(grant.acquisitionEventId, name(grant.spellId)));
                    row.append(prior);
                }
                if (opportunity.operation !== 2) {
                    const search = createElement("input", "dd-rule-chooser__input");
                    search.type = "search";
                    search.placeholder = "Search eligible spells";
                    search.setAttribute("aria-label", "Search eligible spells");
                    const matches = createElement("span", "dd-routine-meta");
                    const refreshCandidates = (): void => {
                        const selected = candidate.value;
                        const eligible = filterAcquisitionCandidates(opportunity.candidates, search.value);
                        candidate.replaceChildren(option("", "Select eligible spell"));
                        for (const spell of eligible)
                            candidate.append(option(spell.spellId, name(spell.spellId) + " · " +
                                (spell.level === 0 ? "Cantrip" : "Level " + spell.level)));
                        candidate.value = eligible.some(spell => spell.spellId === selected) ? selected : "";
                        matches.textContent = eligible.length + " of " + opportunity.candidates.length + " eligible spells";
                    };
                    search.addEventListener("input", refreshCandidates);
                    refreshCandidates();
                    row.append(search, matches, candidate);
                }
                const status = createElement("p", "dd-routine-meta");
                const commit = createButton("Commit selection", "dd-button dd-button--secondary", () => {
                    if ((opportunity.operation !== 0 && !prior.value) || (opportunity.operation !== 2 && !opportunity.candidates.some(spell => spell.spellId === candidate.value))) {
                        status.textContent = "Select the required spell(s)."; return;
                    }
                    commit.disabled = true;
                    status.textContent = "Verifying and saving…";
                    void handlers.acquireVerified!({
                        eventId: "native-acquisition:" + crypto.randomUUID(), opportunityId: opportunity.id,
                        occurrenceId: opportunity.occurrenceId, spellId: opportunity.operation === 2 ? null : candidate.value,
                        priorAcquisitionEventId: opportunity.operation === 0 ? null : prior.value, expectedRevision: revision
                    }).then(ok => {
                        if (card.isConnected) {
                            if (ok) void load();
                            else { status.textContent = "Selection not committed. Reload verified access before retrying."; commit.disabled = false; }
                        }
                    });
                });
                row.append(commit, status); card.append(row);
            }
        } catch {
            if (card.isConnected) card.replaceChildren(createInlineState("Verified spell access could not be loaded.", "error"));
        } finally { loading = false; }
    }
    wrapper.append(trigger, card);
    return wrapper;
}
