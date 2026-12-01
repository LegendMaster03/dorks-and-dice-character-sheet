/**
 * Compact, Rules Core-projected action presentation. Filters reflect native action
 * types, attack metadata and explicit resource references, never action names.
 */
import { formatMechanicalValue, type ActionAttackView } from "../../ui/character-mechanics.js";
import { createButton, createElement, createInlineState } from "../../ui/components.js";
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
    readOnly?: boolean;
    resourceMutationPending?: boolean;
    onSpendResource?: (key: string, amount: number) => void;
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
let detailSequence = 0;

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
        root.append(createInlineState("Action coverage is incomplete. Unresolved entries are reference only.", "neutral"));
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
        const openDetails = root.querySelectorAll?.<HTMLElement>(".dd-action-detail:popover-open");
        openDetails?.forEach(detail => detail.hidePopover());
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
                    cell(damage(a)));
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
    root.append(bar, content);
    return root;
}

function cell(value: string | undefined, className?: string): HTMLTableCellElement {
    return createElement("td", className, value?.trim() || "—");
}

function damage(action: ActionAttackView): string | undefined {
    return joinOptional(action.damage, action.damageType, " ");
}

/**
 * Only an explicitly resolved native attack modifier and matching projection
 * authorize an attack roll control. A DC, a display string or an unresolved
 * calculation must never be treated as a modifier.
 */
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
    return { modifier: modifier.effectiveValue, mode };
}

function renderHitCell(entry: Entry, options: ActionPresentationOptions): HTMLTableCellElement {
    const value = entry.action.attackOrCheck;
    const displayed = value ? formatMechanicalValue(value) : undefined;
    const roll = resolvedAttackRoll(entry, options);
    if (roll === undefined) return cell(displayed, "dd-action-row__hit");

    const result = createElement("td", "dd-action-row__hit");
    const detail = createElement("section", "dd-action-detail");
    detail.id = "dd-action-roll-" + ++detailSequence;
    detail.setAttribute("popover", "auto");
    detail.setAttribute("role", "group");
    detail.setAttribute("aria-label", entry.action.name + " attack roll");
    const trigger = createButton(displayed ?? String(roll.modifier), "dd-contextual-roll-trigger dd-action-roll-trigger", () => {});
    trigger.setAttribute("data-action-roll", entry.action.key);
    trigger.setAttribute("aria-label", "Roll " + entry.action.name);
    bindActionPopover(trigger, detail);
    const heading = createElement("div", "dd-action-detail__heading");
    heading.append(createElement("h4", undefined, entry.action.name + " Attack Roll"), closeActionPopover(detail));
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

function bindActionPopover(trigger: HTMLButtonElement, detail: HTMLElement): void {
    trigger.setAttribute("popovertarget", detail.id);
    trigger.setAttribute("aria-controls", detail.id);
    trigger.setAttribute("aria-haspopup", "true");
    trigger.setAttribute("aria-expanded", "false");
    // Reset stale anchored coordinates synchronously before the browser
    // opens the top-layer element. The toggle event is queued and may run
    // after the first painted frame, especially after a viewport resize.
    detail.addEventListener("beforetoggle", () => {
        detail.style.margin = "";
        detail.style.left = "";
        detail.style.top = "";
        detail.style.right = "";
        detail.style.bottom = "";
    });
    detail.addEventListener("toggle", () => {
        const open = detail.matches(":popover-open");
        trigger.setAttribute("aria-expanded", String(open));
        if (!open) return;
        const rect = trigger.getBoundingClientRect();
        detail.style.margin = "0";
        detail.style.right = "auto";
        detail.style.bottom = "auto";
        detail.style.left = Math.max(8, Math.min(rect.left, window.innerWidth - detail.offsetWidth - 8)) + "px";
        detail.style.top = Math.max(8, Math.min(
            rect.bottom + detail.offsetHeight + 8 <= window.innerHeight
                ? rect.bottom + 4 : rect.top - detail.offsetHeight - 4,
            window.innerHeight - detail.offsetHeight - 8)) + "px";
    });
}

function closeActionPopover(detail: HTMLElement): HTMLButtonElement {
    const close = createButton("Close", "dd-button dd-button--ghost", () => {});
    close.setAttribute("popovertarget", detail.id);
    close.setAttribute("popovertargetaction", "hide");
    return close;
}

function renderActionName(entry: Entry, options: ActionPresentationOptions): HTMLElement {
    const action = entry.action;
    const root = createElement("div", "dd-action-name");
    const detail = createElement("section", "dd-action-detail");
    detail.id = "dd-action-detail-" + ++detailSequence;
    detail.setAttribute("popover", "auto");
    detail.setAttribute("role", "group");
    detail.setAttribute("aria-label", action.name + " details");
    // Keep the contextual rule decorator's stable hook inside the top-layer card.
    detail.setAttribute("data-action-key", action.key);
    const trigger = createButton(action.name, "dd-action-name__button", () => {});
    bindActionPopover(trigger, detail);
    const heading = createElement("div", "dd-action-detail__heading");
    heading.append(createElement("h4", undefined, action.name), closeActionPopover(detail));
    detail.append(heading);
    if (action.actionType) detail.append(createElement("span", "dd-action-card__type", typeLabel(entry.type)));
    if (action.description) detail.append(createElement("p", "dd-action-description", action.description));
    if (action.unresolvedReason) detail.append(createInlineState(action.unresolvedReason, "neutral"));
    if (action.attackOrCheck) detail.append(renderMechanicalValue(action.attackOrCheck, true));
    const facts = renderFacts([
        ["Damage", damage(action)],
        ["Critical", joinOptional(action.criticalRange, action.criticalMultiplier, " / ")],
        ["Range", action.range], ["Reach", action.reach], ["Ammunition", action.ammunition],
        ["Target", action.target], ["Resource", resourceSummary(entry)],
        ["Cost", entry.native?.resourceCost == null ? undefined : String(entry.native.resourceCost)],
        ["Recovery", entry.resource?.recoveryProcedureKey ?? undefined],
        ["State", entry.native?.state && entry.native.state !== "resolved" ? entry.native.state : undefined]
    ]);
    if (facts !== null) detail.append(facts);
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
    if (action.actionStatus && action.actionStatus !== "resolved") {
        root.append(createElement("span", "dd-action-name__resource", "Unresolved"));
    }
    const summary = resourceSummary(entry);
    if (summary) root.append(createElement("span", "dd-action-name__resource", summary));
    root.append(detail);
    return root;
}
