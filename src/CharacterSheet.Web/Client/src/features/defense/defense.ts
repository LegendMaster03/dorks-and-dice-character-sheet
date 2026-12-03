/**
 * Presents projected defenses and saves; unknown values are not replaced with zero or inferred
 * from neighboring statistics.
 */
import {
    formatMechanicalValue,
    hasMechanicalDetails,
    type CalculatedMechanicalValueView,
    type CharacterMechanicsView
} from "../../ui/character-mechanics.js";
import { createElement, createSectionCard } from "../../ui/components.js";
import {
    appendSources,
    findScaffoldValue,
    renderFacts,
    renderMechanicalScaffold,
    renderMechanicalValue,
    type MechanicalScaffoldSlot
} from "../../core/mechanics/mechanic-value.js";

export const ARMOR_CLASS_SCAFFOLD: readonly MechanicalScaffoldSlot[] = [
    { id: "armor-class", label: "Armor Class", keys: ["ac.normal", "ac.full", "defense.ac", "defense.ac.total"], labels: ["Armor Class", "AC"] },
    { id: "touch-armor-class", label: "Touch Armor Class", keys: ["ac.touch", "defense.ac.touch"], labels: ["Touch", "Touch AC"] },
    { id: "flat-footed-armor-class", label: "Flat-Footed Armor Class", keys: ["ac.flat-footed", "defense.ac.flat-footed"], labels: ["Flat-Footed", "Flat-Footed AC"] },
    { id: "touch-flat-footed-armor-class", label: "Exposed Touch AC",
        keys: ["ac.touch-flat-footed", "ac.exposed-touch", "defense.ac.touch-flat-footed"], labels: ["Touch Flat-Footed AC", "Touch Flat-Footed Armor Class"] },
    { id: "base-armor-class", label: "Base AC", keys: ["ac.base", "defense.ac.base"], labels: ["Base Armor Class"] }
];

export const SECONDARY_DEFENSE_SCAFFOLD: readonly MechanicalScaffoldSlot[] = [
    { id: "damage-reduction", label: "Damage Reduction", keys: ["defense.damage-reduction"] },
    { id: "spell-resistance", label: "Spell Resistance", keys: ["defense.spell-resistance"] }
];

export const DEFENSE_SCAFFOLD: readonly MechanicalScaffoldSlot[] = [
    ...ARMOR_CLASS_SCAFFOLD,
    ...SECONDARY_DEFENSE_SCAFFOLD
];

export function renderArmorClassQuickCard(
    mechanics: CharacterMechanicsView | null
): HTMLElement {
    return renderArmorClassCard(mechanics, false);
}

export function renderArmorClassCombatCard(
    mechanics: CharacterMechanicsView | null
): HTMLElement {
    return renderArmorClassCard(mechanics, true);
}

// Geometry is separate from the accessible HTML controls and authoritative values.
function renderShieldOutline(): SVGSVGElement {
    const ns = "http://www.w3.org/2000/svg";
    const svg = document.createElementNS(ns, "svg");
    svg.setAttribute("viewBox", "0 0 300 250");
    svg.setAttribute("class", "dd-ac-shield__outline");
    svg.setAttribute("aria-hidden", "true");
    const path = (geometry: string, className: string): SVGPathElement => {
        const node = document.createElementNS(ns, "path");
        node.setAttribute("d", geometry);
        node.setAttribute("class", className);
        return node;
    };
    svg.append(
        path("M150 5 L294 40 L294 83 Q294 172 150 245 Q6 172 6 83 L6 40 Z", "dd-ac-shield__outer"),
        path("M22 36 L112 108 M278 36 L188 108 M112 149 L48 184 M188 149 L252 184", "dd-ac-shield__division"),
        path("M150 87 L195 104 L195 134 Q195 160 150 182 Q105 160 105 134 L105 104 Z", "dd-ac-shield__center")
    );
    return svg;
}

const SHIELD_REGIONS = [
    { position: "top", label: "Full AC" },
    { position: "left", label: "Touch AC" },
    { position: "right", label: "Flat-Footed AC" },
    { position: "bottom", label: "Exposed Touch AC" },
    { position: "center", label: "Base AC" }
] as const;

function renderArmorClassCard(
    mechanics: CharacterMechanicsView | null,
    combat: boolean
): HTMLElement {
    const values = orderedDefenses(mechanics);
    const profiles = resolveArmorClassValues(mechanics, values);
    const card = createElement("article", combat ? "dd-combat-band__ac" : "dd-stat dd-stat--armor-class");
    card.setAttribute("data-armor-class-card", "true");
    if (combat) card.setAttribute("data-armor-class-location", "combat");
    card.append(createElement("h3", "dd-combat-band__heading dd-ac-shield__heading", "Armor Class"));

    const shield = createElement("div", "dd-ac-shield");
    shield.append(renderShieldOutline());
    const disclosure = createElement("details", "dd-combat-ac__details");
    disclosure.append(createElement("summary", "dd-combat-ac__details-toggle", "AC details"));
    const body = createElement("div", "dd-combat-ac__details-body");
    const sections: HTMLElement[] = [];

    SHIELD_REGIONS.forEach((region, index) => {
        const value = profiles[index];
        const label = qualifiedLabel(region.label, value);
        const formatted = value === undefined ? "—" : formatMechanicalValue(value);
        const wrapper = createElement("div", "dd-ac-shield__region dd-ac-shield__region--" + region.position);
        for (const [name, attribute] of Object.entries(metricAttributes(value, ARMOR_CLASS_SCAFFOLD[index]))) {
            wrapper.setAttribute(name, attribute);
        }
        const control = createElement("button", "dd-ac-shield__control") as HTMLButtonElement;
        control.type = "button";
        control.setAttribute("aria-label", label + ": " + formatted + ". View details");
        control.append(
            createElement("span", "dd-ac-shield__label", label),
            createElement("strong", "dd-ac-shield__value", formatted));
        wrapper.append(control);
        shield.append(wrapper);

        const section = createElement("section", "dd-combat-ac__detail");
        section.setAttribute("data-ac-detail-key", value?.key ?? ARMOR_CLASS_SCAFFOLD[index].id);
        section.append(createElement("h4", "dd-combat-ac__detail-title", label + ": " + formatted));
        if (value !== undefined && hasMechanicalDetails(value)) {
            const facts = renderFacts([
                ...(value.breakdown ?? []).map(entry => [entry.label, formatMechanicalValue(entry)] as const),
                ...(value.relatedValues ?? []).map(entry => [entry.label, formatMechanicalValue(entry)] as const)
            ]);
            if (facts !== null) section.append(facts);
            appendSources(section, value.sourceAttributions);
        } else {
            section.append(createElement("p", "dd-ac-shield__detail-note",
                value === undefined ? "No resolved value supplied by Rules Core." : "No calculation breakdown supplied."));
        }
        sections.push(section);
        body.append(section);
        control.addEventListener("click", () => {
            disclosure.open = true;
            for (const item of sections) item.hidden = item !== section;
        });
    });

    const extras = values.filter(value => isArmorClassProfile(value) && !profiles.some(profile => profile?.key === value.key));
    if (extras.length > 0) {
        const additional = createElement("section", "dd-combat-ac__detail");
        additional.append(createElement("h4", "dd-combat-ac__detail-title", "Additional AC profiles"));
        for (const value of extras) additional.append(renderMechanicalValue(value, true));
        body.append(additional);
    }
    // The disclosure summary restores the complete breakdown, independently of region selection.
    disclosure.addEventListener("click", event => {
        if ((event.target as HTMLElement | null)?.tagName === "SUMMARY") {
            for (const section of sections) section.hidden = false;
        }
    });
    disclosure.append(body);
    card.append(shield, disclosure);
    return card;
}

function isArmorClassProfile(value: CalculatedMechanicalValueView): boolean {
    return value.key.startsWith("ac.") || value.key.startsWith("defense.ac.");
}

export function renderDefenseMechanicsCard(
    mechanics: CharacterMechanicsView | null
): HTMLElement {
    const values = orderedDefenses(mechanics);
    const armorClassKeys = promotedArmorClassKeys(mechanics);
    const secondaryValues = values.filter(value => !armorClassKeys.has(value.key));

    const card = createSectionCard(
        "Other Defensive Mechanics",
        "dd-mechanic-group-card dd-defense-card");
    const grid = createElement(
        "div",
        "dd-mechanic-group-card__grid dd-defense-card__grid");
    grid.append(...renderMechanicalScaffold(
        secondaryValues,
        SECONDARY_DEFENSE_SCAFFOLD));
    card.append(grid);
    return card;
}

export function renderDefenseScaffold(
    mechanics: CharacterMechanicsView | null
): HTMLElement[] {
    return renderMechanicalScaffold(orderedDefenses(mechanics), DEFENSE_SCAFFOLD);
}

export function promotedArmorClassKeys(
    mechanics: CharacterMechanicsView | null
): ReadonlySet<string> {
    const values = orderedDefenses(mechanics);
    const resolved = resolveArmorClassValues(mechanics, values);
    return new Set(values.filter(value => isArmorClassProfile(value)
        || resolved.some(profile => profile?.key === value.key)).map(value => value.key));
}

function resolveArmorClassValues(
    mechanics: CharacterMechanicsView | null,
    values: readonly CalculatedMechanicalValueView[]
): readonly (CalculatedMechanicalValueView | undefined)[] {
    const usedKeys = new Set<string>();
    const primary = findPrimaryArmorClassValue(mechanics, values, usedKeys);
    if (primary !== undefined) usedKeys.add(primary.key);
    const touch = findScaffoldValue(values, ARMOR_CLASS_SCAFFOLD[1], usedKeys);
    if (touch !== undefined) usedKeys.add(touch.key);
    const flatFooted = findScaffoldValue(
        values,
        ARMOR_CLASS_SCAFFOLD[2],
        usedKeys);
    if (flatFooted !== undefined) usedKeys.add(flatFooted.key);
    const touchFlatFooted = findScaffoldValue(values, ARMOR_CLASS_SCAFFOLD[3], usedKeys);
    if (touchFlatFooted !== undefined) usedKeys.add(touchFlatFooted.key);
    const base = findScaffoldValue(values, ARMOR_CLASS_SCAFFOLD[4], usedKeys);
    return [primary, touch, flatFooted, touchFlatFooted, base];
}

function findPrimaryArmorClassValue(
    mechanics: CharacterMechanicsView | null,
    values: readonly CalculatedMechanicalValueView[],
    usedKeys: ReadonlySet<string>
): CalculatedMechanicalValueView | undefined {
    const primaryKey = mechanics?.defenses?.primaryKey;
    if (primaryKey !== undefined) {
        const primary = values.find(value =>
            !usedKeys.has(value.key) && value.key === primaryKey);
        // Do not consume another AC profile merely because it was marked primary.
        if (primary !== undefined && !ARMOR_CLASS_SCAFFOLD.slice(1).some(slot => slot.keys.includes(primary.key))
            && (ARMOR_CLASS_SCAFFOLD[0].keys.includes(primary.key) || primary.key === "ac"
                || /^(armor class|ac|full ac)( \(baseline\))?$/i.test(primary.label))) return primary;
    }
    return findScaffoldValue(values, ARMOR_CLASS_SCAFFOLD[0], usedKeys);
}

function qualifiedLabel(label: string, value: CalculatedMechanicalValueView | undefined): string {
    return value?.label.endsWith(" (baseline)") ? label + " (baseline)" : label;
}

function metricAttributes(
    value: CalculatedMechanicalValueView | undefined,
    scaffold: MechanicalScaffoldSlot
): Record<string, string> {
    return value === undefined
        ? { "data-sheet-scaffold-key": scaffold.id }
        : { "data-mechanic-key": value.key };
}

function orderedDefenses(
    mechanics: CharacterMechanicsView | null
): readonly CalculatedMechanicalValueView[] {
    const values = mechanics?.defenses?.values ?? [];
    const key = mechanics?.defenses?.primaryKey;
    const primary = key === undefined
        ? undefined
        : values.find(value => value.key === key);
    return primary === undefined
        ? values
        : [primary, ...values.filter(value => value.key !== key)];
}
