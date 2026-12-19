import { createButton, createElement } from "../../ui/components.js";
import { bindFloatingCard, prepareFloatingCard } from "../../ui/floating-card.js";
import type { NativeMagicAccessResponse, NativeShortRestAvailability, NativeTableOrdinaryRestRequest } from "../../character-state-api.js";
import type { RoutineCharacterHandlers } from "../../ui/sheet-contracts.js";

type Rest = "short" | "long";

export function renderNativeRestControl(kind: Rest, routine: RoutineCharacterHandlers,
    loadMagic: (() => Promise<NativeMagicAccessResponse>) | undefined,
    recordOrdinaryRest: ((intent: NativeTableOrdinaryRestRequest) => Promise<boolean>) | undefined,
    disabled: boolean, openSpells: () => void): HTMLElement {
    const title = kind === "short" ? "Short Rest" : "Long Rest";
    const wrapper = createElement("div", "dd-native-rest");
    const trigger = createButton(title, "dd-button dd-button--ghost dd-rest-button", () => {}) as HTMLButtonElement;
    trigger.setAttribute("data-rest-action", kind);
    trigger.disabled = disabled;
    const card = createElement("section", "dd-action-detail");
    prepareFloatingCard(card, title);
    bindFloatingCard(trigger, card);
    const status = createElement("p", "dd-routine-meta");
    status.setAttribute("role", "status");
    const body = createElement("div", "dd-native-rest__body");
    card.append(createElement("h4", undefined, title), status, body);
    wrapper.append(trigger, card);
    let loading = false;
    card.addEventListener("toggle", () => {
        if (!card.matches(":popover-open") || loading) return;
        void load();
    });

    async function load(): Promise<void> {
        loading = true;
        body.replaceChildren();
        status.textContent = "Checking recovery availability…";
        try {
            if (kind === "short") {
                const state = await routine.inspectNativeShortRest?.();
                if (!card.isConnected) return;
                if (offerHitDiceSetup(state) || offerPactMagicSetup(state)) return;
                if (state?.status !== "ready" || !Number.isSafeInteger(state.revision) || !routine.recordNativeShortRest) {
                    status.textContent = state?.reason ?? "Short Rest recovery is not available for this character.";
                    return;
                }
                const pools = (state.pools ?? []).filter(pool => pool.remaining > 0);
                status.textContent = "Record a completed Short Rest. Add any Hit Dice you spent and enter their rolls.";
                const rows = createElement("div", "dd-native-rest__rolls");
                const fields: Array<{ pool: typeof pools[number]; input: HTMLInputElement }> = [];
                for (const [index, pool] of pools.entries()) {
                    let added = 0;
                    const add = createButton("Add d" + pool.faces + " (" + pool.remaining + " available, pool " + (index + 1) + ")",
                        "dd-button dd-button--secondary", () => {
                            if (++added >= pool.remaining) (add as HTMLButtonElement).disabled = true;
                            const line = createElement("label", undefined, "d" + pool.faces + " roll " + added);
                            const input = createElement("input", "dd-sheet-screen__input") as HTMLInputElement;
                            input.type = "number";
                            input.min = "1"; input.max = String(pool.faces); input.step = "1";
                            line.append(input);
                            rows.append(line);
                            fields.push({pool, input});
                            input.focus();
                        });
                    body.append(add);
                }
                body.append(rows);
                body.append(confirm("The qualifying rest is complete, ordinary healing is allowed, and no other recovery effects apply.",
                    "Record Short Rest", async () => {
                        const dice = fields.map(({pool, input}) => ({occurrenceId: pool.occurrenceId, roll: input.valueAsNumber}));
                        if (dice.some((die, index) => !Number.isInteger(die.roll) || die.roll < 1 || die.roll > fields[index].pool.faces)) {
                            status.textContent = "Enter a valid result for every Hit Die, or reopen Short Rest to start over.";
                            return false;
                        }
                        return await routine.recordNativeShortRest!({ eventId: crypto.randomUUID(),
                            expectedRevision: state.revision!, completedQualifyingRest: true, ordinaryHealingEligible: true,
                            noAdditionalRecoveryEffects: true, hitDice: dice });
                    }));
            } else {
                const full = await routine.inspectNativeLongRest?.();
                if (!card.isConnected) return;
                if (offerHitDiceSetup(full)) return;
                if (full?.status === "ready" && Number.isSafeInteger(full.revision) && routine.recordNativeLongRest) {
                    status.textContent = "Restore full HP and recover spent Hit Dice up to half your maximum (rounded down, minimum one), plus eligible verified resources.";
                    body.append(confirm("I completed a qualifying Long Rest, and no additional recovery effects apply.",
                        "Record Long Rest", () => routine.recordNativeLongRest!({
                            eventId: crypto.randomUUID(), expectedRevision: full.revision!,
                            completedQualifyingRest: true, noAdditionalRecoveryEffects: true
                        })));
                    return;
                }
                if (!offerPactMagicSetup(full))
                    status.textContent = full?.reason ?? "Full Long Rest recovery is not available for this character.";
                const state = await loadMagic?.();
                if (!card.isConnected) return;
                if (state?.status !== "resolved" || state.tableOrdinaryRestAvailable !== true ||
                    !Number.isSafeInteger(state.revision) || !recordOrdinaryRest) return;
                body.append(createElement("p", "dd-routine-meta",
                    "You can still recover ordinary spell resources only. This does not restore HP, Hit Dice, or other uses."));
                body.append(confirm("I completed a qualifying Long Rest.", "Recover ordinary spell resources", () =>
                    recordOrdinaryRest({eventId: "native-ordinary-rest:" + crypto.randomUUID(),
                        expectedRevision: state.revision!, completedLongRest: true})));
            }
        } catch {
            if (card.isConnected) status.textContent = title + " availability could not be verified.";
        } finally {
            loading = false;
        }
    }
    function offerPactMagicSetup(state: NativeShortRestAvailability | undefined): boolean {
        if (state?.status !== "unavailable" || state.setupResourceKey !== "resource.pact-magic")
            return false;
        status.textContent = "Pact Magic has no saved balance. In Spells, open Manage Pact Magic and set the number of slots you have left. Then reopen this rest.";
        body.append(createButton("Open Spells", "dd-button dd-button--secondary", () => {
            if (card.matches(":popover-open")) card.hidePopover();
            openSpells();
        }));
        return true;
    }
    function offerHitDiceSetup(state: NativeShortRestAvailability | undefined): boolean {
        if (state?.status !== "hit-dice-setup" || !Number.isSafeInteger(state.revision) ||
            !state.setupPools?.length || !routine.recordNativeHitDiceSetup) return false;
        status.textContent = "No Hit Dice balances are saved. Enter the dice you have left now, before taking the rest.";
        const fields = state.setupPools.map(pool => {
            const input = createElement("input", "dd-sheet-screen__input") as HTMLInputElement;
            input.type = "number";
            input.min = "0"; input.max = String(pool.maximum); input.step = "1";
            const className = pool.classId.replace(/^class\./, "").replaceAll("-", " ");
            const label = createElement("label", undefined, className + " · d" + pool.faces + " (max " + pool.maximum + ")");
            label.append(input);
            body.append(label);
            return { pool, input };
        });
        body.append(confirm("These are my current Hit Dice balances.", "Save Hit Dice", async () => {
            const balances = fields.map(({pool, input}) => ({
                occurrenceId: pool.occurrenceId, remaining: input.valueAsNumber
            }));
            if (balances.some((balance, index) => !Number.isInteger(balance.remaining) ||
                balance.remaining < 0 || balance.remaining > fields[index].pool.maximum)) {
                status.textContent = "Enter a valid result for every Hit Die pool, including zero if all dice are spent.";
                return false;
            }
            return await routine.recordNativeHitDiceSetup!({ eventId: crypto.randomUUID(),
                expectedRevision: state.revision!, balances });
        }, "Hit Dice saved. Reopen the rest to record recovery."));
        return true;
    }
    function confirm(label: string, buttonLabel: string, commit: () => Promise<boolean>,
        success = "Recovery recorded."): HTMLElement {
        const form = createElement("div", "dd-native-rest__confirm");
        const declaration = createElement("input") as HTMLInputElement;
        declaration.type = "checkbox";
        const text = createElement("label");
        text.append(declaration, " " + label);
        const button = createButton(buttonLabel, "dd-button dd-button--primary", () => {
            button.disabled = true;
            void commit().then(ok => {
                if (ok) {
                    body.replaceChildren();
                    status.textContent = success;
                } else if (status.textContent?.startsWith("Enter a valid result")) {
                    button.disabled = !declaration.checked;
                } else {
                    status.textContent = "Recovery was not recorded. Reopen the rest to review the current character state.";
                }
            }).catch(() => {
                status.textContent = "Recovery was not recorded. Reopen the rest to review the current character state.";
            });
        }) as HTMLButtonElement;
        button.disabled = true;
        declaration.addEventListener("change", () => { button.disabled = !declaration.checked; });
        form.append(text, button);
        return form;
    }
    return wrapper;
}
