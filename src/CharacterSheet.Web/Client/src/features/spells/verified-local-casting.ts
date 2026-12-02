import { createButton, createElement, createInlineState } from "../../ui/components.js";
import type { NativeCastingRequest, NativeMagicAccessResponse, NativeMagicEntitlementResponse,
    NativeMagicTableFacts, NativePendingTableCastResponse } from "../../character-state-api.js";
import type { KnownSpellCharacterHandlers } from "../../ui/sheet-contracts.js";

function spellName(id: string): string {
    return id.replace(/^spell\./, "").replace(/[-.]/g, " ").replace(/\b[a-z]/g, c => c.toUpperCase());
}
function field(label: string, input: HTMLElement): HTMLElement {
    const wrapper = createElement("label", "dd-definition-row");
    wrapper.append(createElement("span", undefined, label), input);
    return wrapper;
}
function confirmation(text: string): { row: HTMLElement; input: HTMLInputElement } {
    const input = createElement("input");
    input.type = "checkbox";
    return { row: field(text, input), input };
}
function factsPanel(gestureRequired: boolean, savedGesture: string | null = null) {
    const panel = createElement("div", "dd-spell-detail__facts");
    const outside = confirmation("Outside an encounter");
    const action = confirmation("Table authorized this action");
    const physical = confirmation("Required physical components are available");
    const target = confirmation("Self is an eligible target");
    const other = confirmation("No additional requirements or effects need adjudication");
    for (const item of [outside, action, physical, target, other]) panel.append(item.row);
    const gesture = createElement("input", "dd-sheet-screen__input");
    gesture.type = "text"; gesture.maxLength = 160; gesture.value = savedGesture ?? "";
    if (gestureRequired) panel.append(field("Actual gesture manipulator reference", gesture));
    function read(phase: number, rolls: number[] | null = null, temporaryChoice: number | null = null): NativeMagicTableFacts {
        return { outsideEncounter: outside.input.checked, actionAuthorized: action.input.checked,
            physicalRequirementsMet: physical.input.checked, targetEligible: target.input.checked,
            noOtherRequirements: other.input.checked, gestureManipulatorId: gestureRequired ? gesture.value.trim() || null : null,
            procedureCompleted: phase === 2, procedureInterrupted: phase === 3, rolls, temporaryChoice };
    }
    function valid(): boolean {
        return [outside, action, physical, target, other].every(item => item.input.checked) &&
            (!gestureRequired || gesture.value.trim().length > 0);
    }
    return { panel, read, valid, outside };
}

/** Narrow opt-in table-adjudicated path, never infer a grant or cost in the UI.
 * A pending cast can always be reopened from the exact server receipt. */
export function renderVerifiedLocalCasting(access: NativeMagicAccessResponse, handlers: KnownSpellCharacterHandlers,
    reload: () => void): HTMLElement | null {
    if (!access.castingAvailable || !handlers.castVerified || !handlers.castingCharacterId ||
        !Number.isSafeInteger(access.revision)) return null;
    const section = createElement("section", "dd-spell-detail__facts");
    section.setAttribute("data-local-casting", "true");
    section.append(createElement("h4", "dd-spell-detail__title", "Table-adjudicated local casting"),
        createElement("p", "dd-routine-meta", "Only reviewed immediate self-target effects outside encounters. All action and physical facts must be adjudicated at the table. No encounter budget is managed here."));
    const revision = access.revision!;
    const status = createInlineState("", "neutral");
    section.append(status);
    let busy = false;
    const run = async (request: NativeCastingRequest, preview?: (result: NonNullable<Awaited<ReturnType<NonNullable<KnownSpellCharacterHandlers["castVerified"]>>>>) => void) => {
        if (busy) return;
        busy = true;
        const buttons = [...section.querySelectorAll<HTMLButtonElement>("button")];
        buttons.forEach(b => b.disabled = true);
        status.textContent = request.phase === 0 ? "Checking canonical requirements…" : "Verifying and saving…";
        try {
            const result = await handlers.castVerified!(request);
            if (!result) {
                status.textContent = "Not committed. Reload verified access before retrying.";
                return;
            }
            if (result.status === "preview") {
                status.textContent = "Preflight resolved. No state changed.";
                preview?.(result);
            } else if (result.status === "committed") {
                status.textContent = request.phase === 1 ? "Initiation recorded. Reopen verified access to complete the cast."
                    : request.phase === 3 ? "Interrupted; settlement remains unresolved." : "Casting and effect committed.";
                reload();
            } else status.textContent = "Casting unresolved. Reload before retrying.";
        } catch (error) {
            status.textContent = error instanceof Error ? error.message : "Casting unavailable.";
        } finally {
            busy = false;
            buttons.forEach(b => b.disabled = false);
        }
    };
    const pending = access.pendingCast;
    if (pending) {
        renderPending(pending);
        return section;
    }
    const grants = (access.entitlements ?? []).filter(e => e.reviewedMinimumTier != null && e.reviewedMaximumTier != null);
    const grantSelect = createElement("select", "dd-sheet-screen__input");
    const option = (value: string, label: string): HTMLOptionElement => {
        const item = createElement("option", undefined, label); item.value = value; return item;
    };
    grantSelect.append(option("", "Select reviewed spell and source"));
    grants.forEach((e, i) => grantSelect.append(option(String(i), spellName(e.spellId) + " · " + e.sourceId)));
    section.append(field("Spell / source", grantSelect));
    const detail = createElement("div");
    section.append(detail);
    grantSelect.addEventListener("change", () => {
        detail.replaceChildren();
        if (!grantSelect.value) return;
        const grant = grants[Number(grantSelect.value)];
        if (grant) renderNew(grant);
    });

    function renderNew(grant: NativeMagicEntitlementResponse): void {
        const tier = createElement("select", "dd-sheet-screen__input");
        for (let i = Math.max(grant.level, grant.reviewedMinimumTier!); i <= grant.reviewedMaximumTier!; i++)
            tier.append(option(String(i), "Level " + i));
        const table = factsPanel(grant.somatic);
        const castId = "native-cast:" + crypto.randomUUID();
        const start = createButton("Record initiation", "dd-button dd-button--secondary", () => {
            if (!table.valid() || !tier.value) { status.textContent = "Confirm the actual table facts and tier."; return; }
            const request = makeRequest(1);
            void run(request);
        }, true);
        function makeRequest(phase: number): NativeCastingRequest {
            return { castId, grantId: grant.grantId, occurrenceId: grant.occurrenceId, spellId: grant.spellId,
                formId: "base", method: 0, actualTier: Number(tier.value), timingIndex: 0, targetRef: handlers.castingCharacterId!,
                encounterId: null, paymentRoute: 0, phase, expectedRevision: revision, tableFacts: table.read(phase) };
        }
        const result = createElement("p", "dd-routine-meta");
        let checked = "";
        const preflight = createButton("Check casting requirements", "dd-button dd-button--secondary", () => {
            if (!table.valid() || !tier.value) { status.textContent = "Confirm the actual table facts and tier."; return; }
            const request = makeRequest(0);
            checked = ""; start.hidden = true;
            void run(request, response => {
                if (!response.rollRequirement) return;
                checked = JSON.stringify(request);
                const roll = response.rollRequirement;
                result.textContent = "Required roll: " + roll.diceCount + "d" + roll.faces + " · " + roll.sourceRelease + " p. " + roll.sourcePage;
                start.hidden = false;
            });
        });
        start.hidden = true;
        detail.addEventListener("change", () => {
            if (checked && JSON.stringify(makeRequest(0)) !== checked) {
                start.hidden = true; result.textContent = "Requirements changed; check again.";
            }
        });
        detail.append(field("Actual casting level", tier), table.panel, preflight, result, start);
    }
    function renderPending(pending: NativePendingTableCastResponse): void {
        const id = pending.identity;
        const roll = pending.rollRequirement;
        section.append(createElement("strong", undefined, spellName(id.spellId) + " · level " + id.actualTier),
            createElement("p", "dd-routine-meta", "Initiation recorded. Required roll: " + roll.diceCount + "d" + roll.faces +
                " · " + roll.sourceRelease + " p. " + roll.sourcePage));
        const table = factsPanel(pending.gestureManipulatorId != null, pending.gestureManipulatorId);
        section.append(table.panel);
        const dice: HTMLInputElement[] = [];
        for (let i = 0; i < roll.diceCount; i++) {
            const input = createElement("input", "dd-sheet-screen__input");
            input.type = "number"; input.min = "1"; input.max = String(roll.faces); input.step = "1";
            dice.push(input); section.append(field("Die " + (i + 1), input));
        }
        const choice = createElement("select", "dd-sheet-screen__input");
        choice.append(option("", "Not applicable / no prior grant"), option("0", "Keep existing temporary HP"), option("1", "Accept new temporary HP"));
        if (roll.temporaryHitPoints) section.append(field("Temporary HP choice", choice));
        function request(phase: number, tableFacts: NativeMagicTableFacts): NativeCastingRequest {
            return { castId: id.eventId, grantId: id.grantId, occurrenceId: id.occurrenceId, spellId: id.spellId,
                formId: id.formId, method: id.method, actualTier: id.actualTier, timingIndex: id.timingIndex,
                targetRef: id.targetRef, encounterId: id.encounterId, paymentRoute: id.paymentRoute,
                phase, expectedRevision: revision, tableFacts };
        }
        const complete = createButton("Confirm completed cast and apply", "dd-button dd-button--secondary", () => {
            const rolls = dice.map(d => d.valueAsNumber);
            if (!table.valid() || rolls.some(r => !Number.isInteger(r) || r < 1 || r > roll.faces)) {
                status.textContent = "Confirm the table facts and enter each actual die result."; return;
            }
            void run(request(2, table.read(2, rolls, choice.value ? Number(choice.value) : null)));
        });
        const interrupt = createButton("Record interruption", "dd-button dd-button--ghost", () => {
            if (!table.outside.input.checked) { status.textContent = "Confirm the out-of-encounter interruption."; return; }
            void run(request(3, table.read(3)));
        });
        section.append(complete, interrupt);
    }
    return section;
}
