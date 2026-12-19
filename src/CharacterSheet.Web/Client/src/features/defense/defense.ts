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
import { prepareFloatingCard, showFloatingCard, toggleFloatingCard } from "../../ui/floating-card.js";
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
    { id: "armor-class", label: "Armor Class", keys: ["ac.normal", "defense.ac.total", "defense.ac", "ac"], labels: ["Armor Class", "AC", "Full AC", "Standard AC"] },
    { id: "touch-armor-class", label: "Touch Armor Class", keys: ["ac.touch", "defense.ac.touch"], labels: ["Touch", "Touch AC"] },
    { id: "flat-footed-armor-class", label: "Flat-Footed Armor Class", keys: ["ac.flat-footed", "defense.ac.flat-footed"], labels: ["Flat-Footed", "Flat-Footed AC"] },
    { id: "touch-flat-footed-armor-class", label: "Exposed Touch AC",
        keys: ["ac.touch-flat-footed", "defense.ac.touch-flat-footed", "defense.ac.exposed-touch"], labels: ["Touch Flat-Footed AC", "Touch Flat-Footed Armor Class", "Exposed Touch Armor Class"] },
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
        <path class="dd-ac-shield__segment" data-ac-segment="top" d="M150 5 L272 39.736 L194 115 L150 99 L106 115 L28 39.736 Z"/>
        <path class="dd-ac-shield__segment" data-ac-segment="left" d="M28 39.736 L6 46 C-2.82 119.08 10.9833 173.9026 51.1606 222.7201 L114.91 168.4725 Q106 155.85 106 141 L106 115 Z"/>
        <path class="dd-ac-shield__segment" data-ac-segment="right" d="M272 39.736 L294 46 C302.82 119.08 289.0167 173.9026 248.8394 222.7201 L185.09 168.4725 Q194 155.85 194 141 L194 115 Z"/>
        <path class="dd-ac-shield__segment" data-ac-segment="bottom" d="M51.1606 222.7201 C74.7568 251.3907 107.45 277.99 150 305 C192.55 277.99 225.2432 251.3907 248.8394 222.7201 L185.09 168.4725 Q174.2 183.9 150 196 Q125.8 183.9 114.91 168.4725 Z"/>
        <path class="dd-ac-shield__rim" d="M150 5 L294 46 C308 162 265 232 150 305 C35 232 -8 162 6 46 Z"/>
        <path class="dd-ac-shield__division" d="M28 39.736 L106 115 M272 39.736 L194 115 M114.91 168.4725 L51.1606 222.7201 M185.09 168.4725 L248.8394 222.7201"/>
        <path class="dd-ac-shield__center dd-ac-shield__segment" data-ac-segment="center" d="M150 99 L194 115 L194 141 Q194 174 150 196 Q106 174 106 141 L106 115 Z"/>
        <path class="dd-ac-shield__center-rim" d="M150 99 L194 115 L194 141 Q194 174 150 196 Q106 174 106 141 L106 115 Z"/>
    </svg>`;
    return outline;
}

let shieldSequence = 0;

const SHIELD_REGIONS = [
    { position: "top", label: "Standard AC" },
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
    const outline = renderShieldOutline();
    shield.append(outline);
    shield.setAttribute("data-ac-selected", "none");
    const panel = createElement("section", "dd-combat-ac__floating dd-action-detail");
    const id = "dd-ac-shield-" + ++shieldSequence;
    prepareFloatingCard(panel, "Armor Class breakdown", id);
    const heading = createElement("h3", "dd-combat-ac__floating-heading", "Armor Class breakdown");
    heading.tabIndex = -1;
    panel.append(heading);
    const sections: HTMLElement[] = [];
    const controls: HTMLButtonElement[] = [];
    let selectedIndex: number | undefined;
    const syncSelection = (): void => {
        shield.setAttribute("data-ac-selected",
            selectedIndex === undefined ? "none" : SHIELD_REGIONS[selectedIndex].position);
        sections.forEach((section, index) => {
            section.hidden = selectedIndex !== index;
            controls[index].setAttribute("aria-expanded", String(selectedIndex === index));
            controls[index].setAttribute("aria-pressed", String(selectedIndex === index));
        });
    };
    const selectSegment = (index: number): void => {
        const trigger = controls[index];
        if (typeof panel.showPopover !== "function") return;
        if (!toggleFloatingCard(panel, trigger)) {
            selectedIndex = undefined;
            syncSelection();
            trigger.focus({ preventScroll: true });
            return;
        }
        selectedIndex = index;
        syncSelection();
        showFloatingCard(panel, trigger);
        heading.focus({ preventScroll: true });
    };
    panel.addEventListener("toggle", () => {
        if (!panel.matches(":popover-open")) {
            selectedIndex = undefined;
            syncSelection();
        }
    });
    // SVG hit areas follow the actual shield contours; HTML buttons remain the
    // keyboard-accessible controls for the same operation.
    outline.addEventListener("click", event => {
        const position = (event.target as Element | null)?.getAttribute("data-ac-segment");
        const index = SHIELD_REGIONS.findIndex(region => region.position === position);
        if (index >= 0) {
            controls[index].focus();
            selectSegment(index);
        }
    });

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
        control.setAttribute("aria-controls", id);
        control.setAttribute("aria-haspopup", "true");
        control.setAttribute("aria-expanded", "false");
        control.setAttribute("aria-pressed", "false");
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
        panel.append(section);
        control.addEventListener("click", () => selectSegment(index));
    });

    const knownKeys = new Set(ARMOR_CLASS_SCAFFOLD.flatMap(slot => slot.keys));
    const extras = values.filter(value => isArmorClassProfile(value) && !knownKeys.has(value.key));
    if (extras.length > 0) {
        const additional = createElement("section", "dd-combat-ac__detail");
        additional.append(createElement("h4", "dd-combat-ac__detail-title", "Additional AC profiles"));
        for (const value of extras) additional.append(renderMechanicalValue(value, true));
        panel.append(additional);
    }
    syncSelection();
    card.append(shield, panel);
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
    const resolved = resolveArmorClassValues(values);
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
