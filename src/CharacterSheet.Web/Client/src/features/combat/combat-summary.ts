/**
 * Summarizes already-resolved combat statistics for the sheet without calculating attacks or
 * defenses locally.
 */
import {
    formatMechanicalValue,
    type CalculatedMechanicalValueView,
    type CharacterMechanicsView
} from "../../ui/character-mechanics.js";
import { createElement } from "../../ui/components.js";
import {
    promotedArmorClassKeys,
    renderArmorClassCombatCard
} from "../defense/defense.js";
import { findInitiativeValue } from "../initiative/initiative.js";
import {
    renderMechanicalValue,
    renderQuickMechanicalValue
} from "../../core/mechanics/mechanic-value.js";

export function renderCombatSummaryBand(
    mechanics: CharacterMechanicsView | null,
    conditions: HTMLElement,
    savingThrows?: HTMLElement
): HTMLElement {
    const band = createElement("section", "dd-combat-band");
    band.setAttribute("aria-label", "Combat summary");

    const initiative = createElement("article", "dd-combat-band__initiative dd-stat--initiative");
    initiative.append(
        createElement("h3", "dd-combat-band__heading", "Initiative"),
        renderQuickMechanicalValue(findInitiativeValue(mechanics?.combatFundamentals)),
        renderCombatFundamentalRows(mechanics));
    if (savingThrows) initiative.append(savingThrows);

    band.append(
        initiative,
        renderArmorClassCombatCard(mechanics),
        renderDefensesCard(mechanics),
        conditions
    );
    return band;
}

function renderDefensesCard(mechanics: CharacterMechanicsView | null): HTMLElement {
    const card = createElement("article", "dd-combat-band__defenses");
    card.append(createElement("h3", "dd-combat-band__heading", "Defenses"));

    const groups = createElement("div", "dd-combat-defenses");
    groups.append(
        renderDefenseGroup("Resistances", mechanics?.resistances),
        renderDefenseGroup("Immunities", mechanics?.immunities),
        renderDefenseGroup("Vulnerabilities", mechanics?.vulnerabilities),
        renderDefenseMetric(
            "Damage Reduction",
            findDefenseValue(mechanics, "defense.damage-reduction"),
            "damage-reduction"),
        renderDefenseMetric(
            "Spell Resistance",
            findDefenseValue(mechanics, "defense.spell-resistance"),
            "spell-resistance")
    );
    card.append(groups);

    const additional = additionalDefenseValues(mechanics);
    if (additional.length > 0) {
        const details = createElement("details", "dd-combat-defenses__details");
        details.append(createElement(
            "summary",
            "dd-combat-defenses__details-toggle",
            "More defenses"));
        const body = createElement("div", "dd-combat-defenses__details-body");
        for (const value of additional) {
            body.append(renderMechanicalValue(value, true));
        }
        details.append(body);
        card.append(details);
    }
    return card;
}

function additionalDefenseValues(
    mechanics: CharacterMechanicsView | null
): readonly CalculatedMechanicalValueView[] {
    const excluded = promotedArmorClassKeys(mechanics);
    const fixedKeys = new Set([
        "defense.damage-reduction",
        "defense.spell-resistance"
    ]);
    return (mechanics?.defenses?.values ?? []).filter(value =>
        !excluded.has(value.key) && !fixedKeys.has(value.key));
}

function renderCombatFundamentalRows(
    mechanics: CharacterMechanicsView | null
): HTMLElement {
    const rows = createElement("div", "dd-combat-initiative__secondary");
    rows.append(
        renderCombatFundamentalRow(
            "Base Attack Bonus",
            findCombatFundamental(
                mechanics,
                ["combat.base-attack-bonus", "base-attack-bonus", "bab"],
                ["Base Attack Bonus"]),
            "base-attack-bonus",
            "BAB"),
        renderCombatFundamentalRow(
            "Grapple Modifier",
            findCombatFundamental(
                mechanics,
                ["combat.grapple", "grapple", "grapple-modifier"],
                ["Grapple", "Grapple Modifier"]),
            "grapple-modifier",
            "Grapple")
    );
    return rows;
}

function renderCombatFundamentalRow(
    label: string,
    value: CalculatedMechanicalValueView | undefined,
    scaffoldKey: string,
    shortLabel: string
): HTMLElement {
    const row = createElement("div", "dd-combat-initiative__secondary-row");
    row.setAttribute(
        value === undefined ? "data-sheet-scaffold-key" : "data-mechanic-key",
        value?.key ?? scaffoldKey);
    const labelNode = createElement("span", "dd-combat-initiative__secondary-label");
    labelNode.title = label;
    const abbreviated = createElement("span", undefined, shortLabel);
    abbreviated.setAttribute("aria-hidden", "true");
    labelNode.append(abbreviated, createElement("span", "dd-visually-hidden", label));
    row.append(
        labelNode,
        createElement(
            "strong",
            "dd-combat-initiative__secondary-value",
            value === undefined ? "-" : formatMechanicalValue(value)));
    return row;
}

function findCombatFundamental(
    mechanics: CharacterMechanicsView | null,
    keys: readonly string[],
    labels: readonly string[]
): CalculatedMechanicalValueView | undefined {
    const normalizedKeys = new Set(keys.map(value => value.trim().toLowerCase()));
    const normalizedLabels = new Set(labels.map(value => value.trim().toLowerCase()));
    return mechanics?.combatFundamentals?.find(value =>
        normalizedKeys.has(value.key.trim().toLowerCase())
        || normalizedLabels.has(value.label.trim().toLowerCase()));
}

function findDefenseValue(
    mechanics: CharacterMechanicsView | null,
    key: string
): CalculatedMechanicalValueView | undefined {
    return mechanics?.defenses?.values.find(value => value.key === key);
}

function renderDefenseMetric(
    label: string,
    value: CalculatedMechanicalValueView | undefined,
    scaffoldKey: string
): HTMLElement {
    const group = createElement("div", "dd-combat-defenses__group");
    group.append(createElement("span", "dd-combat-defenses__label", label));
    const content = createElement("div", "dd-combat-defenses__values");
    const item = createElement("strong", "dd-combat-defenses__metric");
    item.setAttribute(
        value === undefined ? "data-sheet-scaffold-key" : "data-mechanic-key",
        value?.key ?? scaffoldKey);
    item.textContent = value === undefined ? "-" : formatMechanicalValue(value);
    content.append(item);
    group.append(content);
    return group;
}

function renderDefenseGroup(
    label: string,
    values: readonly CalculatedMechanicalValueView[] | undefined
): HTMLElement {
    const group = createElement("div", "dd-combat-defenses__group");
    group.append(createElement("span", "dd-combat-defenses__label", label));
    const content = createElement("div", "dd-combat-defenses__values");
    if ((values?.length ?? 0) === 0) {
        content.append(createElement("span", "dd-combat-defenses__empty", "-"));
    } else {
        for (const value of values ?? []) {
            const item = createElement("span", "dd-combat-defenses__item");
            item.setAttribute("data-mechanic-key", value.key);
            item.append(
                createElement("span", "dd-combat-defenses__item-label", value.label),
                createElement("strong", "dd-combat-defenses__item-value", formatMechanicalValue(value)));
            content.append(item);
        }
    }
    group.append(content);
    return group;
}
