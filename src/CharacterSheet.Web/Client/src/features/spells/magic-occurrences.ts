import type { CharacterMagicDisplayResponse } from "../../character-state-api.js";
import { createButton, createElement } from "../../ui/components.js";
import { bindFloatingCard, prepareFloatingCard } from "../../ui/floating-card.js";

function referenceName(id: string): string {
    return id.replace(/^spell\./, "").replace(/[-.]/g, " ")
        .replace(/\b[a-z]/g, letter => letter.toUpperCase());
}
const maintenanceLabels = ["Concentration", "Activity", "Action sustain", "Reserved capacity", "Anchor"];

export function renderMagicOccurrences(display: CharacterMagicDisplayResponse | null | undefined): HTMLElement | null {
    if (display?.status !== "recorded" || display.occurrences.length === 0) return null;
    const section = createElement("section", "dd-known-spells dd-spell-list");
    section.setAttribute("data-magic-occurrences", "true");
    section.append(createElement("h3", "dd-known-spells__title", "Ongoing magic"),
        createElement("p", "dd-routine-meta",
            "Recorded lifecycle state. Reviewed additive contextual roll effects are resolved from active payloads; maintenance and other effects require separate authority."));
    const list = createElement("div", "dd-spell-groups");
    for (const occurrence of display.occurrences) {
        const row = createElement("div", "dd-definition-row");
        row.setAttribute("data-magic-occurrence", occurrence.id);
        const name = occurrence.spellId ? referenceName(occurrence.spellId) : occurrence.effectId;
        const trigger = createButton(name, "dd-action-name__button dd-spell-name__button", () => {});
        const card = createElement("section", "dd-spell-detail");
        prepareFloatingCard(card, name + " ongoing effect");
        bindFloatingCard(trigger, card);
        card.append(createElement("h4", "dd-spell-detail__title", name));
        const facts = createElement("dl", "dd-spell-detail__facts");
        function fact(label: string, value: string): void {
            const pair = createElement("div", "dd-definition-row");
            pair.append(createElement("dt", undefined, label), createElement("dd", undefined, value));
            facts.append(pair);
        }
        fact("Recorded phase", occurrence.phase);
        fact("Source", occurrence.sourceId);
        fact("Source occurrence", occurrence.sourceOccurrenceId);
        fact("Effect occurrence", occurrence.id);
        if (occurrence.paidTier !== null) fact("Actual paid tier", String(occurrence.paidTier));
        fact("Effective magical level", String(occurrence.effectiveTier));
        if (display.gameTick !== null) fact("Recorded game tick", String(display.gameTick));
        if (occurrence.expiresAt !== null) fact("Expiry tick", String(occurrence.expiresAt));
        for (const commitment of occurrence.maintenance) {
            const label = maintenanceLabels[commitment.kind] ?? "Maintenance";
            fact(label, [commitment.policyId, commitment.actionType,
                commitment.deadline === null ? null : "Deadline tick " + commitment.deadline].filter(Boolean).join(" · "));
        }
        if (occurrence.reservedPoolId !== null)
            fact("Reserved capacity", occurrence.reservedPoolId + " · " + occurrence.reservedAmount);
        if (occurrence.suppressionCount > 0) fact("Suppression sources", String(occurrence.suppressionCount));
        fact("Persistent payload", occurrence.payloadRecorded ? "Recorded; applicability depends on the reviewed roll or effect procedure" : "Unavailable");
        card.append(facts);
        row.append(trigger, createElement("span", "dd-routine-meta", occurrence.phase), card);
        list.append(row);
    }
    section.append(list);
    return section;
}
