import { createButton, createElement, createInlineState } from "./components.js";
import type { NativeMagicAccessResponse, NativeMagicEntitlementResponse } from "../character-state-api.js";
import { D20_ROLL_MODES, formatD20Selection, rollD20, rollModeLabel, type D20RollMode } from "../dice/roll-selection.js";

/** Ordinary accuracy only, independent of casting and payment controls. */
export function renderSpellAttack(grant: NativeMagicEntitlementResponse, editable: boolean, revision: number,
    refresh: () => Promise<NativeMagicAccessResponse>, reload: () => void): HTMLElement {
    const root = createElement("div", "dd-spell-detail__facts");
    const attack = grant.attackAccuracy;
    root.dataset.spellAttackGrant = grant.grantId;
    if (!attack || grant.attackProfileStatus !== "attack" ||
        attack.governingAbility !== grant.castingAbility || attack.delivery !== grant.attackDelivery ||
        !Number.isSafeInteger(attack.modifier)) {
        root.append(createInlineState(grant.attackAccuracyReason ?? "Spell attack accuracy unresolved.", "neutral"));
        return root;
    }
    const signed = (n: number) => n >= 0 ? "+" + n : String(n);
    root.append(createElement("strong", undefined, attack.delivery + " spell attack · " + signed(attack.modifier)),
        createElement("p", "dd-routine-meta", "BAB " + signed(attack.baseAttackBonus) +
            " · " + grant.castingAbility + " " + signed(attack.abilityModifier) +
            " · Armor " + signed(attack.armorAdjustment) + " · Conditions " + signed(attack.conditionAdjustment)),
        createElement("p", "dd-routine-meta", "Accuracy only; automatic mode uses known character conditions, not target or range context. No casting, payment, hit or damage is recorded."));
    if (!editable) return root;
    const controls = createElement("div", "dd-contextual-check__actions");
    const outcome = createElement("p", "dd-routine-meta");
    outcome.setAttribute("role", "status");
    outcome.dataset.spellAttackResult = grant.grantId;
    function add(mode: D20RollMode, declared: boolean): void {
        const button = createButton(declared ? rollModeLabel(mode) : "Roll (" + rollModeLabel(mode) + ")",
            "dd-button " + (declared ? "dd-button--secondary" : "dd-button--primary"), async () => {
                if (controls.dataset.checking === "true") return;
                controls.dataset.checking = "true";
                const buttons = [...controls.querySelectorAll("button")];
                buttons.forEach(item => item.disabled = true);
                try {
                    const current = await refresh();
                    if (!root.isConnected || !root.closest(":popover-open")) return;
                    const matching = current.entitlements?.filter(item =>
                        item.grantId === grant.grantId && item.spellId === grant.spellId &&
                        item.occurrenceId === grant.occurrenceId && item.sourceId === grant.sourceId &&
                        item.castingAbility === grant.castingAbility);
                    if (current.status !== "resolved" || current.revision !== revision ||
                        matching?.length !== 1 || matching[0].attackProfileStatus !== "attack" ||
                        matching[0].attackDelivery !== grant.attackDelivery ||
                        JSON.stringify(matching[0].attackAccuracy) !== JSON.stringify(attack)) {
                        outcome.textContent = "Spell accuracy changed or is unavailable. Reload verified access before rolling.";
                        // Keep the old control disabled until the refreshed
                        // entitlement is rendered, rather than rolling stale data.
                        reload();
                        return;
                    }
                    const selection = rollD20(mode);
                    const total = selection.selected + attack!.modifier;
                    if (!Number.isSafeInteger(total)) throw new Error("Attack total is outside the supported range.");
                    outcome.textContent = formatD20Selection(selection) + " " + signed(attack!.modifier) + " = " + total +
                        (declared ? " (player-declared roll mode)" : "");
                } catch (error) {
                    outcome.textContent = error instanceof Error ? error.message : "Attack roll unavailable.";
                } finally {
                    delete controls.dataset.checking;
                    buttons.forEach(item => item.disabled = false);
                }
            });
        button.dataset.spellAttackMode = declared ? mode : "automatic";
        controls.append(button);
    }
    const automatic = attack.rollMode as D20RollMode | undefined;
    if (automatic && D20_ROLL_MODES.includes(automatic)) add(automatic, false);
    else root.append(createInlineState(attack.rollModeReason ?? "Automatic mode unresolved.", "neutral"));
    for (const mode of D20_ROLL_MODES) add(mode, true);
    root.append(controls, outcome);
    return root;
}
