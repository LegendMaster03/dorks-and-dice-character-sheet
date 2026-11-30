/**
 * Ordinary player checks use already-resolved native modifiers. Dice selection
 * is shared with the other Sheet workflows; this view never changes character
 * state or guesses an unresolved mechanic.
 */
import { formatD20Selection, rollD20, type D20RollMode } from "../../dice/roll-selection.js";
import { createButton, createElement } from "../../ui/components.js";
import type { CharacterMechanicsView, CompetencyView, MechanicalScalar } from "../../ui/character-mechanics.js";

export interface OrdinaryCheckTarget {
    key: string;
    label: string;
    modifier: number;
    appliesTo: "ability-check" | "saving-throw";
    ability?: string;
}
export type OrdinaryCheckMode = "normal" | "advantage" | "disadvantage";
export type ResolveTaskCheck = (trainingKey: string, ability: string) => Promise<OrdinaryCheckTarget>;
export type ResolveOrdinaryCheckMode = (
    target: OrdinaryCheckTarget, fearSourceWithinLineOfSight?: boolean
) => Promise<OrdinaryCheckMode>;

function numeric(value: MechanicalScalar | undefined): value is number {
    return typeof value === "number" && Number.isSafeInteger(value);
}

/** The UI does not coerce unresolved strings or infer a modifier from a score. */
export function ordinaryCheckTargets(mechanics: CharacterMechanicsView | null): OrdinaryCheckTarget[] {
    const result: OrdinaryCheckTarget[] = [];
    for (const ability of mechanics?.abilityValues ?? []) {
        const modifier = ability.relatedValues?.find(value => value.key.toLowerCase() === "modifier");
        if (numeric(modifier?.effectiveValue))
            result.push({ key: "ability:" + ability.key, label: ability.label + " Check",
                modifier: modifier.effectiveValue, appliesTo: "ability-check", ability: ability.key });
    }
    for (const save of mechanics?.savingThrows ?? []) {
        if (numeric(save.effectiveValue)) {
            result.push({ key: "save:" + save.key, label: save.label,
                modifier: save.effectiveValue, appliesTo: "saving-throw", ability: save.governingAbility });
        }
    }
    const initiative = mechanics?.combatFundamentals?.find(value => value.key === "initiative");
    if (numeric(initiative?.effectiveValue))
        result.push({ key: "initiative", label: initiative.label, modifier: initiative.effectiveValue,
            appliesTo: "ability-check", ability: "dexterity" });
    for (const competency of mechanics?.competencies?.entries ?? []) {
        // A family is a container, not an individual check. Unresolved native
        // training and unknown ability values do not become a zero modifier.
        const isCompetency = competency.key.startsWith("competency.");
        const modifier = isCompetency ? competency.activityCheckModifier : competency.effectiveValue;
        if (!competency.isFamily && numeric(modifier))
            result.push({ key: "training:" + competency.key,
                label: competency.label + (isCompetency ? " activity check" : "") +
                    (competency.formattedValue?.endsWith(" (baseline)") ? " (baseline)" : ""),
                modifier, appliesTo: "ability-check",
                ability: isCompetency ? competency.activityCheckAbility : competency.governingAbility });
    }
    return result;
}

/** A task ability is contextual, never a separately saved character statistic. */
export function taskCheckEntries(mechanics: CharacterMechanicsView | null): readonly CompetencyView[] {
    return mechanics?.competencies?.entries.filter(entry =>
        !entry.isFamily && !entry.childCompetencyKeys?.length &&
        !mechanics?.competencies?.relationships?.some(relation => relation.parentKey === entry.key) &&
        (entry.key.startsWith("competency.") || entry.key.startsWith("skill."))) ?? [];
}

export function renderContextualCheck(
    ordinary: OrdinaryCheckTarget | undefined,
    task: CompetencyView | undefined,
    resolveMode: ResolveOrdinaryCheckMode,
    resolveTaskCheck?: ResolveTaskCheck,
    fearRelevant = false
): HTMLElement {
    const panel = createElement("section", "dd-contextual-check");
    panel.setAttribute("data-contextual-check", ordinary?.key ?? "training:" + task?.key);
    const name = ordinary?.label ?? (task!.label + (task!.key.startsWith("competency.") ? " activity check" : ""));
    const heading = createElement("h3", "dd-contextual-check__heading", name);
    const modifier = ordinary === undefined ? undefined :
        createElement("span", "dd-contextual-check__modifier",
            (ordinary.modifier >= 0 ? "+" : "") + ordinary.modifier);
    const header = createElement("div", "dd-contextual-check__header");
    header.append(heading);
    if (modifier) header.append(modifier);
    panel.append(header);

    let ability: HTMLSelectElement | undefined;
    if (task && resolveTaskCheck) {
        const label = createElement("label", "dd-contextual-check__field", "Activity ability");
        ability = createElement("select", "dd-rule-chooser__input");
        ability.setAttribute("aria-label", "Task ability");
        const prompt = createElement("option", undefined, ordinary
            ? "Default" + (ordinary.ability ? " (" + ordinary.ability + ")" : "")
            : "Choose ability");
        prompt.value = "";
        ability.append(prompt);
        for (const key of ["strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"]) {
            const option = createElement("option", undefined, key[0].toUpperCase() + key.slice(1));
            option.value = key;
            ability.append(option);
        }
        ability.value = "";
        label.append(ability);
        panel.append(label);
        if (task.associatedAbilities?.length) {
            panel.append(createElement("p", "dd-contextual-check__hint",
                "Associated abilities: " + task.associatedAbilities.map(key =>
                    key[0].toUpperCase() + key.slice(1)).join(", ")));
        }
    }

    let fear: HTMLSelectElement | undefined;
    if (fearRelevant && (ordinary?.appliesTo ?? "ability-check") === "ability-check") {
        const label = createElement("label", "dd-contextual-check__field", "Fear source in sight");
        fear = createElement("select", "dd-rule-chooser__input");
        fear.setAttribute("aria-label", "Fear source in line of sight");
        for (const [value, text] of [["unknown", "Unspecified"], ["yes", "Yes"], ["no", "No"]]) {
            const option = createElement("option", undefined, text);
            option.value = value;
            fear.append(option);
        }
        fear.value = "unknown";
        label.append(fear);
        panel.append(label);
    }
    const status = createElement("p", "dd-contextual-check__result");
    status.setAttribute("role", "status");
    status.setAttribute("data-ordinary-check-result", "true");
    const actions = createElement("div", "dd-contextual-check__actions");
    const buttons: HTMLButtonElement[] = [];
    let pending = false;
    function addMode(label: string, mode: string, primary = false): void {
        const button = createButton(label, "dd-button " + (primary ? "dd-button--primary" : "dd-button--secondary"),
            () => { void execute(mode); });
        button.setAttribute("data-check-roll-mode", mode);
        buttons.push(button);
        actions.append(button);
    }
    addMode("Roll", "automatic", true);
    addMode("Normal", "normal");
    addMode("Advantage", "advantage");
    addMode("Disadvantage", "disadvantage");
    if ((ordinary?.appliesTo ?? "ability-check") === "ability-check" && ordinary?.key !== "initiative") {
        addMode("Take 10", "take-10");
        addMode("Take 20", "take-20");
        panel.append(createElement("p", "dd-contextual-check__hint",
            "Roll uses native conditions. Other modes are declared; Take 10/20 require table approval."));
    } else {
        panel.append(createElement("p", "dd-contextual-check__hint",
            "Roll uses native conditions. Other modes are player-declared."));
    }
    panel.append(actions, status);

    async function execute(requestedMode: string): Promise<void> {
        if (pending) return;
        const taskAbility = ability?.value;
        if (!ordinary && !taskAbility) {
            status.textContent = "Select the activity's ability before rolling.";
            return;
        }
        const visible = fear?.value === undefined || fear.value === "unknown" ? undefined : fear.value === "yes";
        pending = true;
        for (const button of buttons) button.disabled = true;
        if (ability) ability.disabled = true;
        if (fear) fear.disabled = true;
        status.textContent = "Resolving check…";
        try {
            const entry = task && taskAbility && resolveTaskCheck
                ? await resolveTaskCheck(task.key, taskAbility) : ordinary!;
            const selected = requestedMode === "automatic" ? await resolveMode(entry, visible) : requestedMode;
            const fixed = selected === "take-10" ? 10 : selected === "take-20" ? 20 : null;
            if (fixed !== null && (entry.appliesTo !== "ability-check" || entry.key === "initiative"))
                throw new Error("Take 10 and Take 20 are declared task checks, not saves or initiative.");
            if (fixed === null && selected !== "normal" && selected !== "advantage" && selected !== "disadvantage")
                throw new Error("This roll mode is not supported for ordinary checks.");
            const selection = fixed === null ? rollD20(selected as D20RollMode) : null;
            const total = (fixed ?? selection!.selected) + entry.modifier;
            if (!Number.isSafeInteger(total)) throw new Error("Check total is outside the supported range.");
            status.textContent = entry.label + ": " + (selection ? formatD20Selection(selection) : "Take " + fixed)
                + " " + (entry.modifier >= 0 ? "+ " : "− ") + Math.abs(entry.modifier)
                + " = " + total + (requestedMode === "automatic" ? "" : " (player-declared roll mode)");
        } catch (error) {
            status.textContent = error instanceof Error ? error.message : "The check could not be resolved.";
        } finally {
            pending = false;
            for (const button of buttons) button.disabled = false;
            if (ability) ability.disabled = false;
            if (fear) fear.disabled = false;
        }
    }
    return panel;
}

/**
 * Bind existing projected values to a single native top-layer popover. The
 * numeric values remain the displayed controls; no duplicate target list.
 * Native light dismissal and Escape avoid document-level per-render listeners.
 */
export function attachContextualChecks(
    shell: HTMLElement,
    mechanics: CharacterMechanicsView | null,
    resolveMode: ResolveOrdinaryCheckMode,
    resolveTaskCheck: ResolveTaskCheck | undefined,
    fearRelevant: boolean
): void {
    if (!mechanics || typeof shell.querySelectorAll !== "function") return;
    const ordinary = new Map(ordinaryCheckTargets(mechanics).map(target => [target.key, target]));
    const tasks = new Map((resolveTaskCheck ? taskCheckEntries(mechanics) : []).map(entry => [entry.key, entry]));
    const popover = createElement("div", "dd-contextual-check-popover");
    popover.setAttribute("popover", "auto");
    popover.setAttribute("role", "group");
    popover.setAttribute("aria-label", "Contextual roll");
    if (typeof popover.showPopover !== "function") return;
    let invoker: HTMLButtonElement | null = null;
    popover.addEventListener("toggle", () => {
        if (!popover.matches(":popover-open")) {
            invoker?.setAttribute("aria-expanded", "false");
            invoker = null;
        }
    });
    shell.append(popover);
    function bind(value: HTMLElement, key: string, trainingKey?: string): void {
        const target = ordinary.get(key);
        const task = trainingKey === undefined ? undefined : tasks.get(trainingKey);
        if (!target && !task) return;
        const label = target?.label ?? task!.label + " activity check";
        const button = createButton(value.textContent ?? "", "dd-contextual-roll-trigger", () => {
            if (popover.matches(":popover-open") && invoker === button) {
                popover.hidePopover();
                return;
            }
            invoker?.setAttribute("aria-expanded", "false");
            invoker = button;
            popover.replaceChildren(renderContextualCheck(target, task, resolveMode, resolveTaskCheck, fearRelevant));
            const close = createButton("Close", "dd-button dd-button--ghost", () => {
                popover.hidePopover();
                button.focus();
            });
            popover.append(close);
            if (!popover.matches(":popover-open")) popover.showPopover();
            button.setAttribute("aria-expanded", "true");
            const rect = button.getBoundingClientRect();
            const width = popover.offsetWidth;
            const height = popover.offsetHeight;
            popover.style.left = Math.max(8, Math.min(rect.left, window.innerWidth - width - 8)) + "px";
            popover.style.top = Math.max(8, rect.bottom + height + 8 <= window.innerHeight
                ? rect.bottom + 4 : Math.min(rect.top - height - 4, window.innerHeight - height - 8)) + "px";
            popover.querySelector<HTMLElement>('[data-check-roll-mode="automatic"]')?.focus();
        });
        button.setAttribute("data-contextual-roll", key);
        button.setAttribute("aria-label", "Roll " + label);
        button.setAttribute("aria-expanded", "false");
        button.setAttribute("aria-haspopup", "true");
        // A roll button inside a Skill summary must not toggle its details.
        button.addEventListener("click", event => { event.stopPropagation(); });
        value.replaceChildren(button);
    }
    for (const cell of shell.querySelectorAll<HTMLElement>("[data-ability-modifier]")) {
        const value = cell.querySelector<HTMLElement>(".dd-split-stat__secondary-value");
        if (value) bind(value, "ability:" + cell.dataset.abilityModifier);
    }
    for (const cell of shell.querySelectorAll<HTMLElement>("[data-ability-save][data-saving-throw-key]")) {
        const value = cell.querySelector<HTMLElement>(".dd-split-stat__secondary-value");
        if (value) bind(value, "save:" + cell.dataset.savingThrowKey);
    }
    for (const cell of shell.querySelectorAll<HTMLElement>(".dd-saving-throw [data-mechanic-key]")) {
        const value = cell.querySelector<HTMLElement>(".dd-mechanic-value__value");
        if (value) bind(value, "save:" + cell.dataset.mechanicKey);
    }
    const initiative = shell.querySelector<HTMLElement>(".dd-combat-band__initiative .dd-quick-mechanic .dd-stat__value");
    if (initiative) bind(initiative, "initiative");
    for (const row of shell.querySelectorAll<HTMLElement>("[data-skill-id], [data-competency-id]")) {
        const id = row.dataset.skillId ?? row.dataset.competencyId;
        if (!id) continue;
        const value = row.querySelector<HTMLElement>(".dd-skill-row__value, .dd-competency-row__state");
        if (value) bind(value, "training:" + id, id);
    }
}
