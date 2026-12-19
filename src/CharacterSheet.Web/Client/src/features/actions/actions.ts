/**
 * Compact, Rules Core-projected action presentation. Filters reflect native action
 * types, attack metadata and explicit resource references, never action names.
 */
import { formatMechanicalValue, type ActionAttackView, type ArmorRollView } from "../../ui/character-mechanics.js";
import { createButton, createElement, createInlineState } from "../../ui/components.js";
import { bindFloatingCard, closeFloatingCards, prepareFloatingCard } from "../../ui/floating-card.js";
import type { NativeMagicAccessResponse } from "../../character-state-api.js";
import { renderSpellAttack } from "../../ui/spell-attack-roll.js";
import { writeSheetDamageDraft, type SheetDamageDraft } from "./sheet-damage-draft.js";
import { readOrdinaryDamageDice, rollOrdinaryDamage } from "./damage-roll.js";
import { D20_ROLL_MODES, formatD20Selection, rollD20, rollModeLabel, type D20RollMode } from "../../dice/roll-selection.js";
import {
    appendSources, joinOptional, renderFacts, renderMechanicalValue
} from "../../core/mechanics/mechanic-value.js";
import type {
    RulesCoreCharacterActionContextView,
    RulesCoreCharacterProjectionContextView,
    RulesCoreCharacterResourceContextView
} from "../../rules-core-context.js";

interface ActionPresentationOptions {
    projection?: RulesCoreCharacterProjectionContextView;
    coverageStatus?: string;
    armorRolls?: ArmorRollView;
    readOnly?: boolean;
    resourceMutationPending?: boolean;
    onSpendResource?: (key: string, amount: number) => void;
    toolbarHost?: HTMLElement;
    loadVerifiedSpellAccess?: () => Promise<NativeMagicAccessResponse>;
    itemConceptByOccurrence?: ReadonlyMap<string, string>;
    masteries?: readonly { value: string; displayName: string }[];
}

interface Entry {
    action: ActionAttackView;
    native?: RulesCoreCharacterActionContextView;
    resource?: RulesCoreCharacterResourceContextView;
    type: string;
    attack: boolean;
    limited: boolean;
}

type Filter = { key: string; label: string; matches: (entry: Entry) => boolean };
type Row = { element: HTMLElement; entry: Entry };

const typeLabels: Readonly<Record<string, string>> = {
    attack: "Attack", action: "Action", "bonus-action": "Bonus Action",
    reaction: "Reaction", other: "Other", "": "Uncategorized"
};

function typeLabel(type: string): string {
    return (Object.hasOwn(typeLabels, type) ? typeLabels[type] : undefined) ?? type.replace(/[-_]+/g, " ").replace(/\b\w/g, char => char.toUpperCase());
}

function groupLabel(type: string): string {
    return type === "action" ? "Actions" : type === "bonus-action" ? "Bonus Actions"
        : type === "reaction" ? "Reactions" : type === "attack" ? "Attacks" : typeLabel(type);
}

function groupOrder(type: string): number {
    const index = ["attack", "action", "bonus-action", "reaction", "other", ""].indexOf(type);
    return index === -1 ? 5 : index === 5 ? 6 : index;
}

function hasTableFields(entry: Entry): boolean {
    const a = entry.action;
    return entry.attack || a.attackOrCheck !== undefined || !!(a.damage || a.range || a.reach ||
        a.criticalRange || a.criticalMultiplier || a.ammunition || a.damageType);
}

function resourceSummary(entry: Entry): string | undefined {
    if (!entry.limited) return undefined;
    const resource = entry.resource;
    if (!resource) return "Limited use · balance unavailable";
    if (resource.state !== "resolved") return resource.displayName + ": unavailable";
    const current = resource.currentValue;
    const max = resource.maximumValue;
    const balance = current == null ? (max == null ? "—" : "Max " + max)
        : max == null ? String(current) : current + " / " + max;
    return resource.displayName + ": " + balance;
}

export function renderActionsPresentation(
    actions: readonly ActionAttackView[] | undefined,
    options: ActionPresentationOptions = {}
): HTMLElement {
    const root = createElement("div", "dd-action-list");
    const status = actions === undefined ? "unavailable" : options.coverageStatus ?? "resolved";
    root.setAttribute("data-action-state", status);
    if (status === "partial") {
        root.append(createInlineState(actions?.some(action =>
            ordinaryAttackOptions(action) || ordinaryDamageLayouts(action).length > 0)
            ? "Actions are not applied automatically. Available attack and damage rolls are separate."
            : "Action coverage is incomplete. Unresolved entries are reference only.", "neutral"));
    }
    if (!actions?.length) {
        root.append(createInlineState(actions === undefined ? "Action projection unavailable." :
            status === "partial" ? "No supported action entries have been projected." : "No actions available.", "neutral"));
        return root;
    }

    const nativeByKey = new Map(options.projection?.actions?.map(value => [value.actionKey, value]));
    const resources = new Map(options.projection?.resources?.map(value => [value.resourceKey, value]));
    const mechanics = new Map(options.projection?.mechanics?.map(value => [value.mechanicKey, value]));
    const entries: Entry[] = actions.map(action => {
        const native = nativeByKey.get(action.key);
        const type = action.actionType?.trim().toLowerCase().replace(/[_ ]+/g, "-") ||
            (action.actionKind === "attack" ? "attack" : "");
        const mechanic = native?.attackMechanicKey ? mechanics.get(native.attackMechanicKey) : undefined;
        return {
            action, native, type,
            attack: action.actionKind === "attack" || type === "attack" || native?.attackResolution != null ||
                mechanic?.kind === "attack-bonus" || mechanic?.kind === "spell-attack",
            limited: action.limitedUse === true || !!native?.resourceKey,
            resource: native?.resourceKey ? resources.get(native.resourceKey) : undefined
        };
    });
    const types = Array.from(new Set(entries.map(entry => entry.type)))
        .sort((left, right) => groupOrder(left) - groupOrder(right));
    const filters: Filter[] = [{ key: "all", label: "All", matches: () => true }];
    if (entries.some(entry => entry.attack)) {
        filters.push({ key: "attack", label: "Attack", matches: entry => entry.attack });
    }
    for (const type of types) {
        if (type === "attack") continue;
        filters.push({ key: "type:" + type, label: typeLabel(type), matches: entry => entry.type === type });
    }
    if (entries.some(entry => entry.limited)) {
        filters.push({ key: "limited-use", label: "Limited Use", matches: entry => entry.limited });
    }

    const bar = createElement("div", "dd-action-filters");
    bar.setAttribute("role", "group");
    bar.setAttribute("aria-label", "Filter actions");
    const content = createElement("div", "dd-action-groups");
    const groups: Array<{ section: HTMLElement; rows: Row[]; tableRows: Row[]; table?: HTMLElement }> = [];
    const controls: Array<{ button: HTMLButtonElement; filter: Filter }> = [];

    function select(filter: Filter): void {
        // Explicitly close the top-layer details before changing visible rows,
        // including keyboard-initiated filter changes.
        closeFloatingCards(root);
        for (const { button, filter: candidate } of controls) {
            button.setAttribute("aria-pressed", String(candidate.key === filter.key));
        }
        for (const group of groups) {
            for (const row of group.rows) row.element.hidden = !filter.matches(row.entry);
            group.section.hidden = group.rows.every(row => row.element.hidden);
            if (group.table) group.table.hidden = group.tableRows.every(row => row.element.hidden);
        }
    }
    for (const filter of filters) {
        const button = createButton(filter.label, "dd-action-filter", () => select(filter));
        button.setAttribute("data-action-filter", filter.key);
        button.setAttribute("aria-pressed", String(filter.key === "all"));
        controls.push({ button, filter });
        bar.append(button);
    }
    for (const type of types) {
        const section = createElement("section", "dd-action-group");
        section.setAttribute("data-action-group", type || "uncategorized");
        section.append(createElement("h3", "dd-action-group__heading", groupLabel(type)));
        const members = entries.filter(entry => entry.type === type);
        const tableEntries = members.filter(hasTableFields);
        const rows: Row[] = [];
        const tableRows: Row[] = [];
        let table: HTMLElement | undefined;
        if (tableEntries.length) {
            table = createElement("div", "dd-action-table-scroll");
            const grid = createElement("table", "dd-action-table");
            grid.setAttribute("aria-label", groupLabel(type) + " attack and check values");
            const critical = tableEntries.some(({ action }) => !!(action.criticalRange || action.criticalMultiplier));
            const head = createElement("thead");
            const header = createElement("tr");
            for (const label of ["Attack / Check", "Range", "Hit / DC", "Damage", ...(critical ? ["Critical"] : []), "Notes"]) {
                const th = createElement("th", undefined, label);
                th.scope = "col";
                header.append(th);
            }
            head.append(header);
            const body = createElement("tbody");
            for (const entry of tableEntries) {
                const row = createElement("tr", "dd-action-row");
                row.setAttribute("data-action-row-key", entry.action.key);
                const name = createElement("th", "dd-action-row__name");
                name.scope = "row";
                name.append(renderActionName(entry, options));
                row.append(name);
                const a = entry.action;
                row.append(cell(joinOptional(a.range, a.reach, " / ")),
                    renderHitCell(entry, options),
                    renderDamageCell(entry, options));
                if (critical) row.append(cell(joinOptional(a.criticalRange, a.criticalMultiplier, " / ")));
                row.append(cell(a.notes?.join(" · "), "dd-action-row__notes"));
                body.append(row);
                const binding = { element: row, entry };
                tableRows.push(binding);
                rows.push(binding);
            }
            grid.append(head, body);
            table.append(grid);
            section.append(table);
        }
        const otherEntries = members.filter(entry => !hasTableFields(entry));
        if (otherEntries.length) {
            const list = createElement("div", "dd-action-compact-list");
            for (const entry of otherEntries) {
                const row = createElement("div", "dd-action-compact-row");
                row.setAttribute("data-action-row-key", entry.action.key);
                row.append(renderActionName(entry, options));
                if (entry.action.notes?.length) {
                    row.append(createElement("span", "dd-action-row__notes", entry.action.notes.join(" · ")));
                }
                list.append(row);
                rows.push({ element: row, entry });
            }
            section.append(list);
        }
        groups.push({ section, rows, tableRows, table });
        content.append(section);
    }
    (options.toolbarHost ?? root).append(bar);
    root.append(content);
    return root;
}

function cell(value: string | undefined, className?: string): HTMLTableCellElement {
    return createElement("td", className, value?.trim() || "—");
}

function ordinaryDamageFormula(value: { count: number; sides: number; modifier: number }): string {
    return value.count + "d" + value.sides + (value.modifier === 0 ? "" :
        (value.modifier > 0 ? " + " : " − ") + Math.abs(value.modifier));
}

function ordinaryDamageLayouts(action: ActionAttackView) {
    return (action.ordinaryDamage ?? []).flatMap(value => {
        const formula = ordinaryDamageFormula(value);
        const dice = readOrdinaryDamageDice(formula);
        if (!dice) return [];
        return [{ dice, formula, type: value.damageType, canSend: true,
            label: value.delivery === "spell" ? "Per beam" :
                typeLabel(value.profileId) + " · " + typeLabel(value.governingAbility ?? "") }];
    });
}

function renderDamageCell(entry: Entry, options: ActionPresentationOptions): HTMLElement {
    const action = entry.action;
    const layouts = ordinaryDamageLayouts(action);
    const legacy = action.actionStatus === "resolved" ? readOrdinaryDamageDice(action.damage) : null;
    if (layouts.length === 0 && legacy)
        layouts.push({ dice: legacy, formula: ordinaryDamageFormula(legacy), type: action.damageType ?? "", label: "", canSend: false });
    const summaries = [...new Set(layouts.map(layout => layout.formula + (layout.type ? " " + layout.type : "")))];
    const formula = summaries.length === 1 ? summaries[0] + (layouts[0].label === "Per beam" ? " / beam" : "")
        : summaries.length > 1 ? "Damage options" : damage(action);
    if (options.readOnly !== false || !entry.attack || layouts.length === 0) return cell(formula);
    const column = createElement("td", "dd-action-row__damage");
    const panel = createElement("section", "dd-action-detail");
    prepareFloatingCard(panel, action.name + " damage roll");
    const trigger = createButton(formula ?? "", "dd-contextual-roll-trigger dd-action-roll-trigger", () => {});
    trigger.setAttribute("aria-label", "Roll " + action.name + " damage");
    trigger.setAttribute("data-action-damage-roll", action.key);
    bindFloatingCard(trigger, panel);
    const result = createElement("p", "dd-contextual-check__result");
    result.setAttribute("role", "status");
    result.setAttribute("data-action-damage-result", action.key);
    let draft: SheetDamageDraft | null = null;
    const transferStatus = createElement("p", "dd-contextual-check__hint");
    transferStatus.setAttribute("aria-live", "polite");
    const send = createButton("Send to Tracker", "dd-button", () => {
        if (!draft) return;
        try {
            const now = Date.now();
            const sent = writeSheetDamageDraft(window.localStorage, { ...draft, createdAt: now }, now);
            transferStatus.textContent = sent
                ? "In the Tracker, open the target’s HP and choose Use Sheet damage."
                : "Could not send this roll. Enter it in the Tracker manually.";
        } catch {
            transferStatus.textContent = "Browser storage is unavailable. Enter the roll in the Tracker manually.";
        }
    });
    send.hidden = !layouts.some(layout => layout.canSend && layout.type);
    send.disabled = true;
    const controls = layouts.map(({ dice, label, formula, type, canSend }) =>
        createButton(layouts.length === 1 ? "Roll damage" : label + " · " + formula + " " + type,
            "dd-button dd-button--primary", () => {
            draft = null;
            send.disabled = true;
            transferStatus.textContent = "";
            try {
                const { dice: values, total } = rollOrdinaryDamage(dice);
                if (canSend && type && total > 0) {
                    draft = {version: 1, action: action.name, option: label, type, total, createdAt: Date.now()};
                    send.disabled = false;
                }
                const modifier = dice.modifier === 0 ? "" : (dice.modifier > 0 ? " + " : " − ") + Math.abs(dice.modifier);
                result.textContent = (label ? label + ": " : "") + values.join(" + ") + modifier +
                    " = " + total + (type ? " " + type : "") + " damage";
            } catch {
                result.textContent = "The damage roll could not be completed.";
            }
        }));
    panel.append(createElement("h4", undefined, action.name + " Damage Roll"),
        createElement("p", "dd-contextual-check__hint",
            "Base damage only. Apply additional damage modifiers, criticals, and target effects separately."),
        ...controls, result, send, transferStatus);
    column.append(trigger, panel);
    return column;
}

function weaponTraining(entry: Entry, options: ActionPresentationOptions): readonly [string, string][] {
    const action = entry.action;
    const accuracy = action.ordinaryAccuracy;
    const key = action.sourceOccurrenceId && options.itemConceptByOccurrence?.get(action.sourceOccurrenceId);
    const mastery = key ? options.masteries?.find(value => value.value.toLowerCase() === key.toLowerCase()) : undefined;
    const fields: [string, string][] = [];
    if (accuracy?.status === "resolved" && accuracy.trainingLevel != null)
        fields.push(["Weapon training", (accuracy.knownSourcesOnly ? "At least " : "") + accuracy.trainingLevel]);
    if (mastery) fields.push(["Weapon mastery", mastery.displayName]);
    return fields;
}

function damage(action: ActionAttackView): string | undefined {
    return joinOptional(action.damage, action.damageType, " ");
}

/**
 * Only an explicitly resolved native attack modifier and matching projection
 * authorize an attack roll control. A DC, a display string or an unresolved
 * calculation must never be treated as a modifier.
 */
/** Generic attack bonuses do not identify a manufactured weapon. Use an
 * explicit native source or the dedicated spell-attack mechanic; never infer
 * an unarmed/natural attack's qualification from a name or display label. */
function armorAttackAdjustment(entry: Entry, options: ActionPresentationOptions): { adjustment: number; reason?: string } {
    const armor = options.armorRolls;
    if (!armor || armor.trainingResolved && armor.attackAdjustment === 0) return { adjustment: 0 };
    const projected = options.projection?.mechanics?.find(value => value.mechanicKey === entry.native?.attackMechanicKey);
    if (projected?.kind !== "attack-bonus" && projected?.kind !== "spell-attack") return { adjustment: 0 };
    const source = entry.native?.attackResolution?.sourceKind;
    if (source === "unarmed" || source === "natural") {
        if (projected.kind === "spell-attack") return { adjustment: 0, reason: "Attack source unresolved" };
        return { adjustment: 0 };
    }
    if (source !== "weapon" && source !== "spell" && projected.kind !== "spell-attack")
        return { adjustment: 0, reason: "Attack source unresolved" };
    if (source === "weapon" && projected.kind === "spell-attack")
        return { adjustment: 0, reason: "Attack source unresolved" };
    if (!armor.trainingResolved || !Number.isSafeInteger(armor.attackAdjustment))
        return { adjustment: 0, reason: "Armor training unresolved" };
    return { adjustment: armor.attackAdjustment! };
}

function resolvedAttackRoll(entry: Entry, options: ActionPresentationOptions):
    { modifier: number; mode: D20RollMode } | undefined {
    const native = entry.native;
    const modifier = entry.action.attackOrCheck;
    if (options.readOnly !== false || (entry.action.actionStatus !== undefined && entry.action.actionStatus !== "resolved") ||
        native?.state !== "resolved" || !native.attackMechanicKey ||
        native.attackMechanicKey !== modifier?.key || typeof modifier.effectiveValue !== "number" ||
        !Number.isSafeInteger(modifier.effectiveValue)) return undefined;
    const projected = options.projection?.mechanics?.find(value => value.mechanicKey === native.attackMechanicKey);
    if (projected?.state !== "resolved" ||
        (projected.kind !== "attack-bonus" && projected.kind !== "spell-attack") ||
        projected.numericValue !== modifier.effectiveValue) return undefined;
    const mode = native.attackResolution?.rollMode?.trim().toLowerCase() as D20RollMode | undefined;
    if (mode === undefined || !D20_ROLL_MODES.includes(mode)) return undefined;
    const armor = armorAttackAdjustment(entry, options);
    if (armor.reason) return undefined;
    const adjusted = modifier.effectiveValue + armor.adjustment;
    return Number.isSafeInteger(adjusted) ? { modifier: adjusted, mode } : undefined;
}

function renderHitCell(entry: Entry, options: ActionPresentationOptions): HTMLTableCellElement {
    if (entry.action.ordinaryAccuracy) return renderOrdinaryWeaponHitCell(entry, options);
    const value = entry.action.attackOrCheck;
    const roll = resolvedAttackRoll(entry, options);
    const displayed = roll && options.armorRolls?.attackAdjustment
        ? String(roll.modifier) : value ? formatMechanicalValue(value) : undefined;
    const armor = armorAttackAdjustment(entry, options);
    if (!roll && entry.attack && armor.reason)
        return cell(armor.reason, "dd-action-row__hit");
    if (roll === undefined && options.readOnly === false && options.loadVerifiedSpellAccess &&
        fixedSpellActionSource(entry.action)) return renderFixedSpellHitCell(entry.action, options.loadVerifiedSpellAccess);
    if (roll === undefined) return cell(displayed ?? (entry.attack &&
        entry.action.actionStatus && entry.action.actionStatus !== "resolved" ? "Hit unavailable" : undefined),
        "dd-action-row__hit");

    const result = createElement("td", "dd-action-row__hit");
    const detail = createElement("section", "dd-action-detail");
    prepareFloatingCard(detail, entry.action.name + " attack roll");
    const trigger = createButton(displayed ?? String(roll.modifier), "dd-contextual-roll-trigger dd-action-roll-trigger", () => {});
    trigger.setAttribute("data-action-roll", entry.action.key);
    trigger.setAttribute("aria-label", "Roll " + entry.action.name);
    bindFloatingCard(trigger, detail);
    const heading = createElement("div", "dd-floating-card__heading");
    heading.append(createElement("h4", undefined, entry.action.name + " Attack Roll"));
    const outcome = createElement("p", "dd-contextual-check__result");
    outcome.setAttribute("role", "status");
    outcome.setAttribute("data-action-roll-result", entry.action.key);
    const controls = createElement("div", "dd-contextual-check__actions");
    const addRoll = (label: string, mode: D20RollMode, declared: boolean): void => {
        const button = createButton(label, "dd-button " + (declared ? "dd-button--secondary" : "dd-button--primary"), () => {
            try {
                const selection = rollD20(mode);
                const total = selection.selected + roll.modifier;
                if (!Number.isSafeInteger(total)) throw new Error("Attack total is outside the supported range.");
                outcome.textContent = formatD20Selection(selection) +
                    (roll.modifier >= 0 ? " + " : " − ") + Math.abs(roll.modifier) + " = " + total +
                    (declared ? " (player-declared roll mode)" : "");
            } catch (error) {
                outcome.textContent = error instanceof Error ? error.message : "The attack roll could not be completed.";
            }
        });
        button.setAttribute("data-action-roll-mode", declared ? mode : "automatic");
        controls.append(button);
    };
    addRoll("Roll (" + rollModeLabel(roll.mode) + ")", roll.mode, false);
    for (const mode of D20_ROLL_MODES) addRoll(rollModeLabel(mode), mode, true);
    detail.append(heading, createElement("p", "dd-contextual-check__hint",
        "Roll uses the projected roll mode. Other modes are player-declared. Compare the result with the target's defense separately."),
        controls, outcome);
    result.append(trigger, detail);
    return result;
}

// The action row identifies a spell beam but does not itself authorize a
// spell roll. Use the same class occurrence's unique verified fixed grant.
function fixedSpellActionSource(action: ActionAttackView): string | undefined {
    const source = /^feature:(class-feature\.[a-z0-9.-]+)$/.exec(action.key)?.[1];
    return source && action.featureGrant?.classOccurrenceId && action.actionKind === "attack" &&
        // The Sheet omits the default false value on the JSON wire.
        action.limitedUse !== true &&
        action.ordinaryDamage?.some(value => value.profileId === "beam" && value.delivery === "spell")
        ? source : undefined;
}

export function matchFixedSpellAttackGrant(action: ActionAttackView, access: NativeMagicAccessResponse) {
    const source = fixedSpellActionSource(action);
    if (!source || access.status !== "resolved" || !Number.isSafeInteger(access.revision)) return undefined;
    const matching = (access.entitlements ?? []).filter(grant => grant.sourceId === source &&
        grant.occurrenceId === action.featureGrant?.classOccurrenceId && grant.paymentRoute === "at-will" &&
        grant.level === 0 && grant.acquisitionEventId == null);
    return matching.length === 1 && matching[0].attackProfileStatus === "attack" ? matching[0] : undefined;
}

function renderFixedSpellHitCell(action: ActionAttackView,
    loadAccess: () => Promise<NativeMagicAccessResponse>): HTMLTableCellElement {
    const result = createElement("td", "dd-action-row__hit");
    const card = createElement("section", "dd-action-detail");
    prepareFloatingCard(card, action.name + " attack roll");
    const trigger = createButton("Check attack", "dd-contextual-roll-trigger dd-action-roll-trigger", () => {});
    trigger.setAttribute("aria-label", "Check " + action.name + " attack roll");
    bindFloatingCard(trigger, card);
    const body = createElement("div");
    card.append(createElement("h4", undefined, action.name + " Attack Roll"), body);
    let sequence = 0;
    async function load() {
        const version = ++sequence;
        body.replaceChildren(createInlineState("Checking current spell accuracy…", "loading"));
        try {
            const access = await loadAccess();
            if (version !== sequence || !card.isConnected || !card.matches(":popover-open")) return;
            const grant = matchFixedSpellAttackGrant(action, access);
            if (grant) {
                body.replaceChildren(renderSpellAttack(grant, true, access.revision!, loadAccess, () => void load()));
                return;
            }
        } catch {
            if (version !== sequence || !card.isConnected || !card.matches(":popover-open")) return;
        }
        body.replaceChildren(createInlineState("Verified spell attack is unavailable. Check the character’s spell access and unresolved rules inputs.", "neutral"));
    }
    card.addEventListener("toggle", () => {
        if (card.isConnected && card.matches(":popover-open")) void load();
        else ++sequence;
    });
    result.append(trigger, card);
    return result;
}

// The verified ordinary result already includes armor and condition adjustments.
// Do not apply the generic attack armor adjustment a second time.
function ordinaryAttackOptions(action: ActionAttackView) {
    const accuracy = action.ordinaryAccuracy;
    const attacks = accuracy?.options;
    return accuracy?.status === "resolved" && attacks?.length &&
        attacks.every(attack => Number.isSafeInteger(attack.modifier)) ? attacks : undefined;
}

function renderOrdinaryWeaponHitCell(entry: Entry, options: ActionPresentationOptions): HTMLTableCellElement {
    const accuracy = entry.action.ordinaryAccuracy!;
    const attacks = ordinaryAttackOptions(entry.action);
    if (!attacks) return cell(accuracy.reason ?? "Hit unavailable", "dd-action-row__hit");
    const signed = (value: number): string => value >= 0 ? "+" + value : String(value);
    const display = Array.from(new Set(attacks.map(attack => signed(attack.modifier)))).join(" / ") +
        (accuracy.knownSourcesOnly ? " (baseline)" : "");
    if (options.readOnly !== false) return cell(display, "dd-action-row__hit");
    const result = createElement("td", "dd-action-row__hit");
    const detail = createElement("section", "dd-action-detail");
    prepareFloatingCard(detail, entry.action.name + " ordinary attack roll");
    const trigger = createButton(display, "dd-contextual-roll-trigger dd-action-roll-trigger", () => {});
    trigger.setAttribute("data-action-roll", entry.action.key);
    trigger.setAttribute("aria-label", "Roll " + entry.action.name);
    bindFloatingCard(trigger, detail);
    const heading = createElement("div", "dd-floating-card__heading");
    heading.append(createElement("h4", undefined, entry.action.name + " Attack Roll"));
    detail.append(heading, createElement("p", "dd-contextual-check__hint",
        accuracy.knownSourcesOnly
            ? "Baseline from confirmed training and modeled effects. Apply any missing bonuses or penalties at the table."
            : "Accuracy only. Automatic mode uses known character conditions, not target or range context. Compare against the target separately; damage, reach and expenditure are not resolved here."));
    const outcome = createElement("p", "dd-contextual-check__result");
    outcome.setAttribute("role", "status");
    outcome.setAttribute("data-action-roll-result", entry.action.key);
    for (const attack of attacks) {
        const label = attack.delivery + " · " + attack.governingAbility + " · " + signed(attack.modifier);
        detail.append(createElement("h4", undefined, label),
            createElement("p", "dd-contextual-check__hint",
                "BAB " + signed(attack.baseAttackBonus) + " · Training adjustment " +
                signed(attack.trainingContribution - attack.baseAttackBonus) + " · Ability " +
                signed(attack.abilityModifier) + " · Armor " + signed(attack.armorAdjustment) +
                " · Conditions " + signed(attack.conditionAdjustment) +
                (attack.featAdjustment ? " · Feats " + signed(attack.featAdjustment) : "")));
        const controls = createElement("div", "dd-contextual-check__actions");
        const addRoll = (mode: D20RollMode, declared: boolean): void => {
            const button = createButton(declared ? rollModeLabel(mode) : "Roll (" + rollModeLabel(mode) + ")",
                "dd-button " + (declared ? "dd-button--secondary" : "dd-button--primary"), () => {
                    try {
                        const selection = rollD20(mode);
                        const total = selection.selected + attack.modifier;
                        if (!Number.isSafeInteger(total)) throw new Error("Attack total is outside the supported range.");
                        outcome.textContent = label + ": " + formatD20Selection(selection) +
                            " " + signed(attack.modifier) + " = " + total +
                            (declared ? " (player-declared roll mode)" : "");
                    } catch (error) {
                        outcome.textContent = error instanceof Error ? error.message : "Attack roll unavailable.";
                    }
                });
            button.setAttribute("data-action-roll-mode", declared ? mode : "automatic");
            controls.append(button);
        };
        const automatic = attack.rollMode as D20RollMode | undefined;
        if (automatic && D20_ROLL_MODES.includes(automatic)) addRoll(automatic, false);
        else detail.append(createInlineState(attack.rollModeReason ?? "Automatic roll mode unresolved.", "neutral"));
        for (const mode of D20_ROLL_MODES) addRoll(mode, true);
        detail.append(controls);
    }
    detail.append(outcome);
    result.append(trigger, detail);
    return result;
}

function renderActionName(entry: Entry, options: ActionPresentationOptions): HTMLElement {
    const action = entry.action;
    const root = createElement("div", "dd-action-name");
    const detail = createElement("section", "dd-action-detail");
    prepareFloatingCard(detail, action.name + " details");
    // Keep the contextual rule decorator's stable hook inside the top-layer card.
    detail.setAttribute("data-action-key", action.key);
    const trigger = createButton(action.name, "dd-action-name__button", () => {});
    bindFloatingCard(trigger, detail);
    const heading = createElement("div", "dd-floating-card__heading");
    heading.append(createElement("h4", undefined, action.name));
    detail.append(heading);
    if (action.actionType) detail.append(createElement("span", "dd-action-card__type", typeLabel(entry.type)));
    if (action.description) detail.append(createElement("p", "dd-action-description", action.description));
    if (action.unresolvedReason) detail.append(createInlineState(action.unresolvedReason, "neutral"));
    if (action.attackOrCheck) detail.append(renderMechanicalValue(action.attackOrCheck, true));
    const training = weaponTraining(entry, options);
    const facts = renderFacts([
        ...training,
        ["Damage", damage(action)],
        ["Critical", joinOptional(action.criticalRange, action.criticalMultiplier, " / ")],
        ["Range", action.range], ["Reach", action.reach], ["Ammunition", action.ammunition],
        ["Target", action.target], ["Resource", resourceSummary(entry)],
        ["Cost", entry.native?.resourceCost == null ? undefined : String(entry.native.resourceCost)],
        ["Recovery", entry.resource?.recoveryProcedureKey ?? undefined],
        ["State", entry.native?.state && entry.native.state !== "resolved" ? entry.native.state : undefined]
    ]);
    if (facts !== null) detail.append(facts);
    if (training.length) root.append(createElement("span", "dd-action-row__weapon-training",
        training.map(([label, value]) => label + " " + value).join(" · ")));
    if (action.notes?.length) {
        const notes = createElement("ul", "dd-action-card__notes");
        for (const note of action.notes) notes.append(createElement("li", undefined, note));
        detail.append(notes);
    }
    const resource = entry.resource;
    const cost = entry.native?.resourceCost;
    if ((!action.actionStatus || action.actionStatus === "resolved") &&
        resource && typeof cost === "number" && Number.isSafeInteger(cost) && cost > 0
        && options.readOnly === false && options.onSpendResource) {
        const current = resource.currentValue;
        const spend = createButton("Spend " + cost + " " + resource.displayName,
            "dd-button dd-button--secondary",
            () => {
                if (spend.disabled) return;
                spend.disabled = true;
                options.onSpendResource!(resource.resourceKey, cost);
            },
            options.resourceMutationPending === true || current == null || current < cost
                || entry.native?.state !== "resolved" || resource.state !== "resolved");
        detail.append(spend);
    }
    appendSources(detail, action.sourceAttributions);
    root.append(trigger);
    if (action.actionStatus && action.actionStatus !== "resolved" &&
        (!entry.attack || (!ordinaryAttackOptions(action) && ordinaryDamageLayouts(action).length === 0))) {
        root.append(createElement("span", "dd-action-name__resource", "Unresolved"));
    }
    const summary = resourceSummary(entry);
    if (summary) root.append(createElement("span", "dd-action-name__resource", summary));
    root.append(detail);
    return root;
}
