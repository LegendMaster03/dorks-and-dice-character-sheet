/**
 * Ordinary player checks use already-resolved native modifiers. Dice selection
 * is shared with the other Sheet workflows; this view never changes character
 * state or guesses an unresolved mechanic.
 */
import { formatD20Selection, rollD20, type D20RollMode } from "../../dice/roll-selection.js";
import { createButton, createElement } from "../../ui/components.js";
import { createFloatingCardClose, prepareFloatingCard, showFloatingCard, toggleFloatingCard } from "../../ui/floating-card.js";
import type { NativeMagicRollContribution } from "../../character-state-api.js";
import type { CharacterMechanicsView, CompetencyView, MechanicalScalar } from "../../ui/character-mechanics.js";

export interface OrdinaryCheckTarget {
    key: string;
    label: string;
    modifier: number;
    appliesTo: "ability-check" | "saving-throw";
    ability?: string;
    armorDisadvantage?: boolean;
    armorRollBlock?: string;
    encumbranceEnabled?: boolean;
    encumbranceDisadvantage?: boolean;
    encumbranceRollBlock?: string;
}
export type OrdinaryCheckMode = "normal" | "advantage" | "disadvantage";
export type ResolveMagicRoll = (target: OrdinaryCheckTarget) => Promise<NativeMagicRollContribution>;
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
    for (const skill of mechanics?.competencies?.entries ?? []) {
        // Competency levels are persistent advancement, not generic checks.
        // Their activity calculations belong to the applicable procedure.
        // Families and unresolved Skill modifiers are not roll targets.
        if (skill.key.startsWith("skill.") && !skill.isFamily && numeric(skill.effectiveValue)) {
            const children = skill.childCompetencyKeys ??
                mechanics?.competencies?.relationships?.find(value => value.parentKey === skill.key)?.componentKeys;
            const skills = children?.length ? children : [skill.key];
            const armor = mechanics?.armorRolls;
            const affected = armor ? skills.filter(key => armor.affectedSkills.includes(key)).length : 0;
            const armorRollBlock = !armor ? undefined :
                !armor.trainingResolved && (affected > 0 || armor.affectedSkills.length === 0)
                    ? "Armor training is unresolved. Determine the roll mode before rolling."
                    : affected > 0 && affected < skills.length
                        ? "Select the Skill used for this activity to resolve its armor roll mode."
                        : undefined;
            result.push({ key: "training:" + skill.key,
                label: skill.label +
                    (skill.formattedValue?.endsWith(" (baseline)") ? " (baseline)" : ""),
                modifier: skill.effectiveValue, appliesTo: "ability-check",
                ability: skill.governingAbility,
                ...(armorRollBlock ? { armorRollBlock } :
                    affected > 0 ? { armorDisadvantage: true } : {}) });
        }
    }
    const carrying = mechanics?.inventory?.carrying;
    if (!carrying?.encumbranceEnabled) return result;
    const resolved = ["unencumbered", "encumbered", "heavily-encumbered"].includes(carrying.encumbranceStatus ?? "");
    const affected = carrying.disadvantagedAbilityIds ?? [];
    return result.map(target => {
        const ability = target.ability?.startsWith("ability.") ? target.ability : "ability." + target.ability;
        return { ...target, encumbranceEnabled: true,
            ...(!resolved || affected.length > 0 && !target.ability
                ? { encumbranceRollBlock: "Resolve carried load or determine the applicable roll mode." }
                : affected.includes(ability) ? { encumbranceDisadvantage: true } : {}) };
    });
}

/** A Skill task ability is contextual, never a separately saved character statistic. */
export function taskCheckEntries(mechanics: CharacterMechanicsView | null): readonly CompetencyView[] {
    return mechanics?.competencies?.entries.filter(entry =>
        !entry.isFamily && !entry.childCompetencyKeys?.length &&
        !mechanics?.competencies?.relationships?.some(relation => relation.parentKey === entry.key) &&
        entry.key.startsWith("skill.")) ?? [];
}

export function renderContextualCheck(
    ordinary: OrdinaryCheckTarget | undefined,
    task: CompetencyView | undefined,
    resolveMode: ResolveOrdinaryCheckMode,
    resolveTaskCheck?: ResolveTaskCheck,
    fearRelevant = false,
    resolveMagic?: ResolveMagicRoll
): HTMLElement {
    const panel = createElement("section", "dd-contextual-check");
    panel.setAttribute("data-contextual-check", ordinary?.key ?? "training:" + task?.key);
    const name = ordinary?.label ?? task!.label;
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
    addMode("Emphasis", "emphasis");
    panel.append(createElement("p", "dd-contextual-check__hint",
        "Roll uses native conditions. Other modes are player-declared."));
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
            if (requestedMode === "automatic" && entry.armorRollBlock)
                throw new Error(entry.armorRollBlock);
            const selected = requestedMode === "automatic" ? await resolveMode(entry, visible) : requestedMode;
            if (selected !== "normal" && selected !== "advantage" && selected !== "disadvantage" && selected !== "emphasis")
                throw new Error("This roll mode is not supported for ordinary checks.");
            // All modes use the same live saved ongoing-effect projection.
            // Manual mode selection is not permission to omit active magic.
            const magic: NativeMagicRollContribution = resolveMagic ? await resolveMagic(entry) : { status: "resolved", addition: 0, rolls: [] };
            if (magic.status !== "resolved" || !numeric(magic.addition ?? undefined))
                throw new Error("Ongoing magic contributions are unresolved.");
            const addition = magic.addition!;
            const selection = rollD20(selected as D20RollMode);
            const total = selection.selected + entry.modifier + addition;
            if (!Number.isSafeInteger(total)) throw new Error("Check total is outside the supported range.");
            status.textContent = entry.label + ": " + formatD20Selection(selection)
                + " " + (entry.modifier >= 0 ? "+ " : "− ") + Math.abs(entry.modifier)
                + (magic.definitionId ? " " + (addition >= 0 ? "+ " : "− ") + Math.abs(addition)
                    + " (magic: " + magic.definitionId + (magic.rolls?.length ? "; dice " + magic.rolls.join(", ") : "") + ")" : "")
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
    fearRelevant: boolean,
    resolveMagic?: ResolveMagicRoll
): void {
    if (!mechanics || typeof shell.querySelectorAll !== "function") return;
    const ordinary = new Map(ordinaryCheckTargets(mechanics).map(target => [target.key, target]));
    const tasks = new Map((resolveTaskCheck ? taskCheckEntries(mechanics) : []).map(entry => [entry.key, entry]));
    const popover = createElement("div", "dd-contextual-check-popover");
    if (typeof popover.showPopover !== "function") return;
    prepareFloatingCard(popover, "Contextual roll");
    shell.append(popover);
    function bind(value: HTMLElement, key: string, trainingKey?: string): void {
        const target = ordinary.get(key);
        const task = trainingKey === undefined ? undefined : tasks.get(trainingKey);
        if (!target && !task) return;
        const label = target?.label ?? task!.label;
        const button = createButton(value.textContent ?? "", "dd-contextual-roll-trigger", () => {
            if (!toggleFloatingCard(popover, button)) return;
            popover.replaceChildren(renderContextualCheck(target, task, resolveMode, resolveTaskCheck, fearRelevant, resolveMagic),
                createFloatingCardClose(popover));
            showFloatingCard(popover, button);
            popover.querySelector<HTMLElement>('[data-check-roll-mode="automatic"]')?.focus();
        });
        button.setAttribute("data-contextual-roll", key);
        button.setAttribute("aria-label", "Roll " + label);
        button.setAttribute("aria-expanded", "false");
        button.setAttribute("aria-haspopup", "true");
        button.setAttribute("aria-controls", popover.id);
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
    for (const row of shell.querySelectorAll<HTMLElement>("[data-skill-id]")) {
        const id = row.dataset.skillId;
        if (!id?.startsWith("skill.")) continue;
        const value = row.querySelector<HTMLElement>(".dd-skill-row__value");
        if (value) bind(value, "training:" + id, id);
    }
}
