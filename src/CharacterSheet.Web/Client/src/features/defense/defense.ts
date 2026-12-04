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
    normalizeMechanicalLabel,
    renderFacts,
    renderMechanicalScaffold,
    renderMechanicalValue,
    type MechanicalScaffoldSlot
} from "../../core/mechanics/mechanic-value.js";

export const ARMOR_CLASS_SCAFFOLD: readonly MechanicalScaffoldSlot[] = [
    { id: "armor-class", label: "Armor Class", keys: ["ac.normal", "defense.ac.total", "defense.ac", "ac"], labels: ["Armor Class", "AC", "Full AC"] },
    { id: "touch-armor-class", label: "Touch Armor Class", keys: ["ac.touch", "defense.ac.touch"], labels: ["Touch", "Touch AC"] },
    { id: "flat-footed-armor-class", label: "Flat-Footed Armor Class", keys: ["ac.flat-footed", "defense.ac.flat-footed"], labels: ["Flat-Footed", "Flat-Footed AC"] },
    { id: "touch-flat-footed-armor-class", label: "Exposed Touch AC",
        keys: ["ac.touch-flat-footed", "defense.ac.touch-flat-footed"], labels: ["Touch Flat-Footed AC", "Touch Flat-Footed Armor Class"] },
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
function renderShieldOutline(): HTMLElement {
    const outline = createElement("div", "dd-ac-shield__outline");
    outline.setAttribute("aria-hidden", "true");
    // Static geometry only; no user data is interpolated into this markup.
    outline.innerHTML = `<svg viewBox="0 0 300 310" width="100%" height="100%" focusable="false" aria-hidden="true">
        <path class="dd-ac-shield__outer" d="M150 5 L294 46 C308 162 265 232 150 305 C35 232 -8 162 6 46 Z"/>
        <path class="dd-ac-shield__rim" d="M150 5 L294 46 C308 162 265 232 150 305 C35 232 -8 162 6 46 Z"/>
        <path class="dd-ac-shield__division" d="M28 40 L108 112 M272 40 L192 112 M114 169 L51 222 M186 169 L249 222"/>
        <path class="dd-ac-shield__center" d="M150 99 L194 115 L194 141 Q194 174 150 196 Q106 174 106 141 L106 115 Z"/>
        <path class="dd-ac-shield__center-rim" d="M150 99 L194 115 L194 141 Q194 174 150 196 Q106 174 106 141 L106 115 Z"/>
    </svg>`;
    return outline;
}

let shieldSequence = 0;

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
    const profiles = resolveArmorClassValues(values);
    const card = createElement("article", combat ? "dd-combat-band__ac" : "dd-stat dd-stat--armor-class");
    card.setAttribute("data-armor-class-card", "true");
    if (combat) card.setAttribute("data-armor-class-location", "combat");
    card.append(createElement("h3", "dd-combat-band__heading dd-ac-shield__heading", "Armor Class"));

    const shield = createElement("div", "dd-ac-shield");
    shield.append(renderShieldOutline());
    const disclosure = createElement("details", "dd-combat-ac__details");
    disclosure.append(createElement("summary", "dd-combat-ac__details-toggle", "AC Details"));
    const body = createElement("div", "dd-combat-ac__details-body");
    const sections: HTMLElement[] = [];
    const controls: HTMLButtonElement[] = [];
    const id = "dd-ac-shield-" + ++shieldSequence;
    const showSections = (selected?: HTMLElement): void => {
        sections.forEach((section, index) => {
            section.hidden = selected !== undefined && selected !== section;
            controls[index].setAttribute("aria-expanded", String(disclosure.open && !section.hidden));
        });
    };

    SHIELD_REGIONS.forEach((region, index) => {
        const value = profiles[index];
        const label = qualifiedLabel(region.label, value);
        const raw = value === undefined ? "—" : formatMechanicalValue(value);
        const formatted = raw.trim() === "-" || raw.trim() === "" ? "—" : raw;
        const displayValue = formatted.replace(/ \(baseline\)$/i, "");
        const wrapper = createElement("div", "dd-ac-shield__region dd-ac-shield__region--" + region.position);
        for (const [name, attribute] of Object.entries(metricAttributes(value, ARMOR_CLASS_SCAFFOLD[index]))) {
            wrapper.setAttribute(name, attribute);
        }
        const control = createElement("button", "dd-ac-shield__control") as HTMLButtonElement;
        control.type = "button";
        control.setAttribute("aria-label", label + ": " + formatted + ". View details");
        control.setAttribute("aria-controls", id + "-" + region.position);
        control.setAttribute("aria-expanded", "false");
        control.append(
            createElement("span", "dd-ac-shield__label", region.label),
            createElement("strong", "dd-ac-shield__value", displayValue),
            ...(label !== region.label || formatted !== displayValue
                ? [createElement("span", "dd-ac-shield__status", "Baseline")] : []));
        wrapper.append(control);
        shield.append(wrapper);

        const section = createElement("section", "dd-combat-ac__detail");
        section.id = id + "-" + region.position;
        section.setAttribute("data-ac-detail-key", value?.key ?? ARMOR_CLASS_SCAFFOLD[index].id);
        if (value !== undefined) section.setAttribute("data-ac-help-key", value.key);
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
                formatted === "—" ? "No resolved value supplied by Rules Core." : "No calculation breakdown supplied."));
        }
        sections.push(section);
        controls.push(control);
        body.append(section);
        control.addEventListener("click", () => {
            const alreadySelected = disclosure.open && control.getAttribute("aria-expanded") === "true"
                && sections.some(item => item.hidden);
            disclosure.open = !alreadySelected;
            showSections(disclosure.open ? section : undefined);
        });
    });

    const knownKeys = new Set(ARMOR_CLASS_SCAFFOLD.flatMap(slot => slot.keys));
    const extras = values.filter(value => isArmorClassProfile(value) && !knownKeys.has(value.key));
    if (extras.length > 0) {
        const additional = createElement("section", "dd-combat-ac__detail");
        additional.append(createElement("h4", "dd-combat-ac__detail-title", "Additional AC profiles"));
        for (const value of extras) additional.append(renderMechanicalValue(value, true));
        body.append(additional);
    }
    // Native disclosure toggles restore all sections after closing and synchronize keyboard state.
    disclosure.addEventListener("toggle", () => {
        if (!disclosure.open) showSections();
        else sections.forEach((section, index) =>
            controls[index].setAttribute("aria-expanded", String(!section.hidden)));
    });
    disclosure.append(body);
    card.append(shield, disclosure);
    return card;
}

function isArmorClassProfile(value: CalculatedMechanicalValueView): boolean {
    return value.key === "ac" || value.key === "defense.ac"
        || value.key.startsWith("ac.") || value.key.startsWith("defense.ac.");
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
    values: readonly CalculatedMechanicalValueView[]
): readonly (CalculatedMechanicalValueView | undefined)[] {
    // Match known identities first, across the whole shield. Legacy label matching is
    // only a fallback for non-native keys, never for the independently projected Base AC.
    const resolved = ARMOR_CLASS_SCAFFOLD.map(slot =>
        slot.keys.map(key => values.find(value => value.key === key)).find(value => value !== undefined));
    const used = new Set(resolved.flatMap(value => value === undefined ? [] : [value.key]));
    const legacy = values.filter(value => !isArmorClassProfile(value) && !used.has(value.key));
    for (let index = 0; index < 4; index++) {
        if (resolved[index] !== undefined) continue;
        const slot = ARMOR_CLASS_SCAFFOLD[index];
        const labels = new Set([slot.label, ...(slot.labels ?? [])].map(normalizeMechanicalLabel));
        const match = legacy.find(value => !used.has(value.key)
            && labels.has(normalizeMechanicalLabel(value.label.replace(/ \(baseline\)$/i, ""))));
        if (match !== undefined) {
            resolved[index] = match;
            used.add(match.key);
        }
    }
    return resolved;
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
