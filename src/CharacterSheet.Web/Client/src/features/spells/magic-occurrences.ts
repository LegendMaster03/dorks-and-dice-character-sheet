import type { KnownSpellCharacterHandlers } from "../../ui/sheet-contracts.js";
import type { CharacterMagicDisplayResponse } from "../../character-state-api.js";
import { createButton, createElement } from "../../ui/components.js";
import { bindFloatingCard, prepareFloatingCard } from "../../ui/floating-card.js";

function referenceName(id: string): string {
    return id.replace(/^spell\./, "").replace(/[-.]/g, " ")
        .replace(/\b[a-z]/g, letter => letter.toUpperCase());
}
const maintenanceLabels = ["Concentration", "Activity", "Action sustain", "Reserved capacity", "Anchor"];

export function renderMagicOccurrences(display: CharacterMagicDisplayResponse | null | undefined,
    handlers?: KnownSpellCharacterHandlers): HTMLElement | null {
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
        if (handlers?.loadVoluntaryMagicEnds && handlers.endVoluntaryMagic &&
            ["active", "suppressed"].includes(occurrence.phase.toLowerCase()) &&
            occurrence.maintenance.some(m => m.kind === 0)) {
            const status = createElement("p", "dd-routine-meta");
            const controls = createElement("div", "dd-definition-row");
            const review = createButton("Review ending concentration", "dd-button dd-button--secondary", () => {
                review.disabled = true;
                status.textContent = "Checking current commitment…";
                void handlers.loadVoluntaryMagicEnds!().then(result => {
                    if (!card.isConnected) return;
                    if (result.status !== "resolved" || !Number.isSafeInteger(result.revision) ||
                        !Number.isSafeInteger(result.scopeRevision) || !result.occurrenceIds?.includes(occurrence.id)) {
                        status.textContent = "Voluntary termination authority is unavailable.";
                        return;
                    }
                    const intent = { requestId: crypto.randomUUID(), occurrenceId: occurrence.id,
                        expectedRevision: result.revision!, expectedScopeRevision: result.scopeRevision! };
                    const end = createButton("Confirm end concentration", "dd-button dd-button--secondary", () => {
                        end.disabled = true;
                        status.textContent = "Recording termination…";
                        void handlers.endVoluntaryMagic!(intent).then(ok => {
                            if (card.isConnected) status.textContent = ok ? "Effect ended." : "Not committed. Review again.";
                        }).catch(() => { if (card.isConnected) status.textContent = "Termination unavailable. Review again."; });
                    });
                    controls.replaceChildren(end);
                    status.textContent = "This ends this exact occurrence; prior completed outcomes are not reversed.";
                }).catch(() => { if (card.isConnected) status.textContent = "Termination review unavailable."; })
                    .finally(() => { review.disabled = false; });
            });
            controls.append(review);
            card.append(controls, status);
        }
        row.append(trigger, createElement("span", "dd-routine-meta", occurrence.phase), card);
        list.append(row);
    }
    section.append(list);
    return section;
}
