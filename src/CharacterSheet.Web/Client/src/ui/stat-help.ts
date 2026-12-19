/** Reference help never rolls. The existing contextual check buttons own dice. */
import { createButton, createElement } from "./components.js";
import { prepareFloatingCard, showFloatingCard, toggleFloatingCard } from "./floating-card.js";

const explanations: Readonly<Record<string, [string, string, string?]>> = {
    strength: ["Strength", "Physical power. Roll a check from Modifier or a saving throw from Save.", "STR"],
    dexterity: ["Dexterity", "Agility and coordination. Roll a check from Modifier or a saving throw from Save.", "DEX"],
    constitution: ["Constitution", "Physical endurance. Roll a check from Modifier or a saving throw from Save.", "CON"],
    intelligence: ["Intelligence", "Reasoning and recall. Roll a check from Modifier or a saving throw from Save.", "INT"],
    wisdom: ["Wisdom", "Awareness and judgment. Roll a check from Modifier or a saving throw from Save.", "WIS"],
    charisma: ["Charisma", "Presence and force of personality. Roll a check from Modifier or a saving throw from Save.", "CHA"],
    initiative: ["Initiative", "Determines turn order in combat. Select the modifier to open the roll menu."],
    "fortitude save": ["Fortitude Save", "A save against effects that test physical endurance. Select the number when an effect calls for this save."],
    "reflex save": ["Reflex Save", "A save against effects that test your ability to react or evade. Select the number when an effect calls for this save."],
    "will save": ["Will Save", "A save against effects that test mental resolve. Select the number when an effect calls for this save."],
    "proficiency bonus": ["Proficiency Bonus", "A bonus applied when the rules say your training contributes.", "Prof. Bonus"],
    "passive perception": ["Passive Perception", "A standing value for noticing things without an active roll. Roll Perception from Skills when an active check is needed."],
    "base attack bonus": ["Base Attack Bonus", "The base contribution to an attack modifier. Roll the specific attack from Actions."],
    "grapple modifier": ["Grapple Modifier", "The modifier used when the grapple procedure calls for it."]
};

export function attachPlaytestStatHelp(layout: HTMLElement): void {
    const labels = layout.querySelectorAll?.<HTMLElement>(
        ".dd-stat--ability .dd-stat__label,.dd-stat--proficiency .dd-stat__label," +
        ".dd-combat-band__initiative > .dd-combat-band__heading,.dd-saving-throw .dd-mechanic-value__label," +
        ".dd-senses-summary-card .dd-support-scaffold__label,.dd-combat-initiative__secondary-label");
    if (!labels?.length) return;
    const panel = createElement("section", "dd-stat-help-panel dd-action-detail");
    if (typeof panel.showPopover !== "function") return;
    prepareFloatingCard(panel, "Stat explanation");
    layout.append(panel);
    for (const label of labels) {
        const key = (label.getAttribute("title") ?? label.textContent ?? "").trim().toLowerCase();
        const info = explanations[key];
        if (!info) continue;
        const [name, text, abbreviation] = info;
        const button = createButton("", "dd-stat-help-trigger", () => {
            if (!toggleFloatingCard(panel, button)) return;
            const title = createElement("h3", "dd-stat-help-panel__title", name);
            title.tabIndex = -1;
            panel.setAttribute("aria-label", name + " explanation");
            panel.replaceChildren(title, createElement("p", "dd-stat-help-panel__copy", text));
            showFloatingCard(panel, button);
            title.focus({ preventScroll: true });
        });
        button.setAttribute("aria-label", "Explain " + name);
        button.setAttribute("aria-haspopup", "true");
        button.setAttribute("aria-controls", panel.id);
        button.setAttribute("aria-expanded", "false");
        if (abbreviation) {
            button.append(createElement("span", "dd-stat-label--full", name),
                createElement("span", "dd-stat-label--short", abbreviation));
        } else {
            button.append(...Array.from(label.childNodes));
        }
        label.replaceChildren(button);
    }
}
